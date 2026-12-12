# The hard stop (T.2, D126), sourced by spec-run.sh and ticket-run.sh; benchmark/tickets/run.sh shares its ledger through
# STANGENT_COST_DIR and STANGENT_MAX_COST.
#
# What it can see: each call's `total_cost_usd` (Claude Code's own figure, dollars at API prices, also on a plan, where
# it's a measure and not a bill), any `rate_limit_event` a call streams (status, window, how much is used, when it
# resets; often only once a window nears its limit), and a failed call's message.
# What it can't see: the plan's usage card, or what's left before a call. So a plan limit is found when a call says so,
# or by --stop-at-usage once a call has reported a figure; it can't be foretold from nothing.
# Claude Code checks --max-budget-usd between turns, so one long answer can run past it. A stop is before the next call.
#
# Exit codes after guard_finish: 2 no cap chosen (nothing spent); 5 stopped (cap or usage limit, resume with the same
# command); 1 a step was refused and the batch went on (I.10); 125 the batch was stopped by anything else.

GUARD_LIMIT_WORDS='usage limit|limit reached|limit exceeded|hit your( [a-z-]+)* limit|reached your( [a-z-]+)* limit|out of( extra)? usage|rate.?limit|weekly limit|session limit|quota'

guard_init() {   # <--max-cost value, may be empty> <--stop-at-usage value, may be empty> <jobs> <command as typed>
  COST_CAP="${1:-${STANGENT_MAX_COST:-}}"
  STOP_AT_USAGE="${2:-${STANGENT_STOP_AT_USAGE:-}}"
  GUARD_JOBS="$3"
  GUARD_CMD="$4"
  if [ -n "$COST_CAP" ] && [ "$COST_CAP" != none ] && ! guard_is_amount "$COST_CAP"; then
    echo "--max-cost takes dollars above 0, or none" >&2; exit 2
  fi
  if [ -n "$STOP_AT_USAGE" ] && ! guard_is_amount "$STOP_AT_USAGE"; then
    echo "--stop-at-usage takes a percent above 0" >&2; exit 2
  fi
  GUARD_OWN=""
  if [ -z "${STANGENT_COST_DIR:-}" ]; then STANGENT_COST_DIR="$(mktemp -d)"; GUARD_OWN=1; fi
  mkdir -p "$STANGENT_COST_DIR/held"
  : >>"$STANGENT_COST_DIR/spent"
  GUARD_REFUSED="$(mktemp)"
  export COST_CAP STOP_AT_USAGE GUARD_JOBS GUARD_CMD STANGENT_COST_DIR GUARD_REFUSED GUARD_LIMIT_WORDS
  trap guard_cleanup EXIT
  run_log_start
}

guard_is_amount() { awk -v v="$1" 'BEGIN { exit !(v ~ /^[0-9]*\.?[0-9]+$/ && v + 0 > 0) }'; }

guard_cleanup() {
  local rc=$?
  run_log_end "$rc"
  rm -f "${GUARD_REFUSED:-}"
  if [ -n "${GUARD_OWN:-}" ]; then rm -rf "${STANGENT_COST_DIR:-}"; fi
}

# The ledger's lock (D700): every read and write of spent and held/ happens inside it, so parallel jobs always see a
# state some order of whole steps could give. mkdir is the one atomic step both macOS and Linux have; the holder
# writes its own token inside, and only that token's holder removes the lock, so no job can ever free another's.
# A holder that died with the lock (Ctrl+C, kill -9) would block every job after it, forever, in a cost folder its run
# shares with others (benchmark/tickets/run.sh). The token starts with the holder's process id: a waiter that finds it
# gone takes the lock over (D701). Only one waiter breaks it, under a second lock, and only after reading the dead token
# again there, so a live holder's lock is never taken. Left: a waiter killed inside that second lock, for the moment it
# takes to remove two entries, leaves it behind; and a dead holder whose process id has been reused looks alive.
guard_lock() {
  local l="$STANGENT_COST_DIR/lock" b="$STANGENT_COST_DIR/lock-breaker" owner
  GUARD_LOCK_TOKEN="${BASHPID:-$$}.$RANDOM.$RANDOM"
  until mkdir "$l" 2>/dev/null; do
    owner="$(cat "$l/owner" 2>/dev/null || true)"
    if [ -n "$owner" ] && ! kill -0 "${owner%%.*}" 2>/dev/null && mkdir "$b" 2>/dev/null; then
      if [ "$(cat "$l/owner" 2>/dev/null || true)" = "$owner" ]; then
        rm -f "$l/owner"
        rmdir "$l" 2>/dev/null || true
      fi
      rmdir "$b" 2>/dev/null || true
      continue
    fi
    sleep 0.05
  done
  printf '%s\n' "$GUARD_LOCK_TOKEN" >"$l/owner"
}
guard_unlock() {
  local l="$STANGENT_COST_DIR/lock"
  [ -n "${GUARD_LOCK_TOKEN:-}" ] && [ "$(cat "$l/owner" 2>/dev/null)" = "$GUARD_LOCK_TOKEN" ] || return 0
  rm -f "$l/owner"
  rmdir "$l" 2>/dev/null || true
  GUARD_LOCK_TOKEN=""
}

# The first reason stands: jobs still running stop at their next call with the same word.
guard_stop() { [ -f "$STANGENT_COST_DIR/stopped" ] || printf '%s\t%s\n' "$1" "$2" >"$STANGENT_COST_DIR/stopped"; }

guard_stopped_line() { printf 'stopped\t%s\t%s\n' "$1" "$(cut -f1 "$STANGENT_COST_DIR/stopped" 2>/dev/null)"; }

# An estimate from this repo's own earlier calls (`stangent cost estimate`); none yet means "unknown", said plainly.
guard_estimate() {   # <the check command that records these calls, e.g. "spec check"> <calls, at least>
  local out usd basis
  out="$($STANGENT cost estimate --step "$1" --calls "$2" 2>/dev/null || true)"
  usd="$(jq -r '.result.estimateUsd // empty' <<<"$out" 2>/dev/null || true)"
  basis="$(jq -r '.result.basis // empty' <<<"$out" 2>/dev/null || true)"
  if [ -n "$usd" ]; then printf 'estimate: at least %s AI calls, about $%s (%s)\n' "$2" "$usd" "$basis" >&2
  else printf 'estimate: at least %s AI calls, cost unknown (%s)\n' "$2" "${basis:-no estimate available}" >&2; fi
  case "$COST_CAP" in ''|none) ;; *)
    if [ -n "$usd" ] && awk -v a="$usd" -v b="$COST_CAP" 'BEGIN { exit !(a > b) }'; then
      guard_stop over_estimate "the estimate, \$$usd, is over --max-cost \$$COST_CAP; nothing was run. Raise the cap or run fewer."
    fi ;;
  esac
}

# Before every AI call. Sets CALL_BUDGET, what this call may spend; empty when there's no cap or the step has its own.
guard_before_call() {   # [the step's own cap, a multi-turn step's]
  local own="${1:-}" d="$STANGENT_COST_DIR" answer
  CALL_BUDGET=""; GUARD_HOLD=""
  [ ! -f "$d/stopped" ] || return 1
  if [ -z "$COST_CAP" ]; then
    guard_stop no_cap "this step costs money and no cap was chosen. Pass --max-cost <dollars> (or STANGENT_MAX_COST), or --max-cost none to run without one."
    return 1
  fi
  if [ -n "$STOP_AT_USAGE" ] && [ -f "$d/usage-seen" ]; then
    answer="$(jq -r --argjson stop "$STOP_AT_USAGE" 'select((.utilization // 0) * 100 >= $stop) | "\(.rateLimitType) window is \((.utilization * 100) | floor)% used"' "$d/usage-seen" 2>/dev/null | head -n 1)"
    if [ -n "$answer" ]; then guard_stop usage_limit "--stop-at-usage $STOP_AT_USAGE: the $answer"; return 1; fi
  fi
  [ "$COST_CAP" != none ] || return 0
  guard_lock
  # One read of the ledger (D700): each hold is counted and summed from the same line, so a hold is either in both or
  # in neither, never counted as a share taken while its money is left out (the 1/3 a CI run once promised).
  answer="$({ sed 's/^/held /' "$d"/held/* 2>/dev/null; sed 's/^/spent /' "$d/spent"; } | awk -v cap="$COST_CAP" -v own="$own" -v jobs="${GUARD_JOBS:-1}" '
    $1 == "held" && NF > 1 { heldsum += $2; heldn++ }
    $1 == "spent" && NF > 1 { spent += $2; calls++ }
    END {
      left = cap - spent - heldsum; slots = jobs - heldn; if (slots < 1) slots = 1
      may = left / slots; need = own != "" ? own : (calls ? spent / calls : 0)
      if (left <= 0 || may < need) printf("stop %.2f %.2f\n", (left < 0 ? 0 : left), need)
      else printf("go %.4f\n", (own != "" ? own : may))
    }')"
  case "$answer" in
    go*)
      # Written whole under a hidden name, then renamed: a reader never meets a hold that's there but still empty.
      GUARD_HOLD="$d/held/$$.$RANDOM"
      printf '%s\n' "${answer#go }" >"$d/held/.new.$$"
      mv -f "$d/held/.new.$$" "$GUARD_HOLD"
      [ -n "$own" ] || CALL_BUDGET="${answer#go }"
      guard_unlock ;;
    *)
      guard_unlock
      set -- $answer
      guard_stop cap_reached "--max-cost \$$COST_CAP: \$$2 is left and the next call could take \$$3"
      return 1 ;;
  esac
}

# After every AI call: its cost goes on the ledger, whatever it streamed about usage is kept and shown, and a call that
# failed on a limit stops the run. Words are only read from a failed call: a page may well be about rate limits.
guard_after_call() {   # <the call's whole output> <its result line> <its stderr>; returns 1 when the run must stop
  local raw="$1" usage="$2" err="$3" d="$STANGENT_COST_DIR" cost info text subtype
  cost="$(jq -r '.total_cost_usd // 0' "$usage" 2>/dev/null | tail -n 1)"
  # The cost goes on the ledger and the hold comes off in one locked step (D700). Unlocked, there was a moment when the
  # call's money was in neither, and a job reading then could be promised money already spent.
  guard_lock
  printf '%s\n' "${cost:-0}" >>"$d/spent"
  [ -z "${GUARD_HOLD:-}" ] || rm -f "$GUARD_HOLD"
  guard_unlock
  GUARD_HOLD=""
  info="$(jq -Rc 'fromjson? | select(type == "object" and .type == "rate_limit_event") | .rate_limit_info' "$raw" 2>/dev/null | tail -n 1 || true)"
  if [ -n "$info" ]; then
    printf '%s\n' "$info" >"$d/usage-seen"
    if [ "$(jq -r '.status' <<<"$info")" != allowed ]; then
      jq -r '"usage: \(.status), \(.rateLimitType // "?") window\(if .utilization then " \((.utilization * 100) | floor)% used" else "" end)\(if .resetsAt then ", resets \(.resetsAt | todate)" else "" end)"' <<<"$info" >&2 || true
    fi
    if [ "$(jq -r '.status' <<<"$info")" = rejected ]; then
      guard_stop usage_limit "Claude Code refused the call on its $(jq -r '.rateLimitType // "usage"' <<<"$info") limit$(jq -r 'if .resetsAt then ", which resets \(.resetsAt | todate)" else "" end' <<<"$info")"
      return 1
    fi
  fi
  jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1 && return 0
  subtype="$(jq -r '.subtype // ""' "$usage" 2>/dev/null || true)"
  if [[ "$subtype" == *budget* ]] && [ -n "${CALL_BUDGET:-}" ]; then
    guard_stop cap_reached "--max-cost \$$COST_CAP: a call used the \$$CALL_BUDGET left to it"
    return 1
  fi
  text="$(jq -r '(.result // .error // "") | tostring' "$usage" 2>/dev/null || true) $(head -c 2000 "$err" 2>/dev/null || true) $(grep -v '^{' "$raw" 2>/dev/null | head -c 2000 || true)"
  if grep -Eiq "$GUARD_LIMIT_WORDS" <<<"$text"; then
    guard_stop usage_limit "Claude Code said: $(tr '\n' ' ' <<<"$text" | sed -E 's/  +/ /g; s/^ //' | head -c 300)"
    return 1
  fi
  return 0
}

# A step stangent refused, or that ended failed: the batch goes on and the run exits nonzero at the end (I.10).
guard_mark_refused() { jq -e '.ok == false' <<<"$1" >/dev/null 2>&1 && printf '%s\n' "${2:-}" >>"$GUARD_REFUSED"; return 0; }

# T.5: did a run change the app's files? By git, before and after. Bug proof builds and runs the app, so it isn't checked.
guard_app_before() {
  GUARD_SNAPSHOT="$(mktemp)"
  $STANGENT run-check before --snapshot "$GUARD_SNAPSHOT" >/dev/null 2>&1 || { rm -f "$GUARD_SNAPSHOT"; GUARD_SNAPSHOT=""; }
}

guard_app_after() {
  local out
  [ -n "${GUARD_SNAPSHOT:-}" ] || { echo "note: the app's files weren't checked: no snapshot from before the run" >&2; return 0; }
  out="$($STANGENT run-check after --snapshot "$GUARD_SNAPSHOT" 2>/dev/null || true)"
  rm -f "$GUARD_SNAPSHOT"
  if jq -e '.ok == false' <<<"$out" >/dev/null 2>&1; then
    printf 'APP FILES CHANGED by this run: %s\n' "$(jq -r '[.result.changed[]?, (.result.commitMoved // empty | "commit \(.from) to \(.to)")] | join(", ")' <<<"$out")" >&2
    printf 'app files changed\n' >>"$GUARD_REFUSED"
  elif jq -e '.result.checked == false' <<<"$out" >/dev/null 2>&1; then
    printf "note: the app's files weren't checked: %s\n" "$(jq -r '.result.why // "no reason given"' <<<"$out")" >&2
  fi
}

# T.8: hooks for a step that has tools but must leave the app alone; settings for `--settings`. Never for bug proof (D75).
guard_read_only_settings() {   # [more settings as JSON]
  local more='{}'
  [ $# -eq 0 ] || more="$1"
  # AU.9 (D699): the hook notes each refusal in the run's cost folder, for the run log's end line.
  local refusals=""
  [ -z "${STANGENT_COST_DIR:-}" ] || refusals="STANGENT_REFUSALS=$(printf '%q' "$STANGENT_COST_DIR/refusals") "
  jq -cn --arg cmd "${refusals}STANGENT_READ_ONLY=1 '$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/read-only-hook.sh'" --argjson more "$more" \
    '$more + {hooks: {PreToolUse: [{matcher: "Write|Edit|MultiEdit|NotebookEdit|Bash", hooks: [{type: "command", command: $cmd}]}]}}'
}

# AU.3 (D698): the run log, .stangent/runs.jsonl. A "start" line when a run begins and an "end" line when it ends, joined
# by the run id: a run killed before its end has a start line only. Client data (the command names the tickets, PRs and
# documents it ran on), git-ignored like the rest of .stangent/; telemetry is unchanged. A run started inside another
# (STANGENT_RUN_ID already set) is part of it and logs nothing of its own. The id goes to every stangent command the run
# makes, through the environment.
RUN_LOG=".stangent/runs.jsonl"

guard_spent_sum() { awk '{ s += $1; n++ } END { printf "%d %.6f\n", n, s }' "$STANGENT_COST_DIR/spent" 2>/dev/null || echo "0 0"; }

run_log_start() {
  GUARD_RUN_OWN=""
  GUARD_RUN_LOGGED=""
  if [ -n "${STANGENT_RUN_ID:-}" ]; then export STANGENT_RUN_ID; return 0; fi
  STANGENT_RUN_ID="$(date -u +%Y%m%dT%H%M%SZ)-$(printf '%04x' $((RANDOM % 65536)))"
  export STANGENT_RUN_ID
  GUARD_RUN_OWN=1
  GUARD_RUN_SPENT0="$(guard_spent_sum)"
  # Checked first: a missing file's error comes from the `<` before any 2>/dev/null can hide it.
  GUARD_RUN_REFUSALS0=0
  [ ! -f "$STANGENT_COST_DIR/refusals" ] || GUARD_RUN_REFUSALS0="$(wc -l <"$STANGENT_COST_DIR/refusals" | tr -d ' ')"
  local who version
  who="$(git config user.name 2>/dev/null || true)"
  [ -n "$who" ] || who="${USER:-}"
  # Stangent's commit: STANGENT_VERSION when the caller sets it, else the commit of the checkout these scripts run from;
  # null from an installed plugin, which isn't a git checkout. Asking the CLI would be one more command in every run.
  version="${STANGENT_VERSION:-}"
  [ -n "$version" ] || version="$(git -C "$(dirname "${BASH_SOURCE[0]}")" rev-parse HEAD 2>/dev/null || true)"
  mkdir -p "$(dirname "$RUN_LOG")"
  jq -nc --arg id "$STANGENT_RUN_ID" --arg kind "$(basename "$0" .sh)" --arg cmd "${GUARD_CMD:-}" --arg who "$who" \
    --arg at "$(date -u +%Y-%m-%dT%H:%M:%SZ)" --arg cap "${COST_CAP:-}" --arg stangent "$version" \
    '{event: "start", run: $id, kind: ($kind | sub("-run$"; "")), command: $cmd,
      args: ($cmd | split(" ") | map(select(length > 0)) | .[1:]), who: $who, at: $at,
      cap: (if $cap == "" then null elif $cap == "none" then "none" else ($cap | tonumber) end),
      stangent: (if $stangent == "" then null else $stangent end)}' >>"$RUN_LOG" 2>/dev/null || true
}

# The end line: exit code, calls and spend on this run's part of the ledger, any stop with its reason, what was refused,
# and the version of each ticket the command named that has a pull (AU.1), as the run left it.
run_log_end() {   # <the run's exit code>
  [ -n "${GUARD_RUN_OWN:-}" ] && [ -z "${GUARD_RUN_LOGGED:-}" ] || return 0
  GUARD_RUN_LOGGED=1
  local rc="$1" now before code="" why="" refused="" versions="{}" w log hooks="[]"
  now="$(guard_spent_sum)"; before="${GUARD_RUN_SPENT0:-0 0}"
  if [ -f "$STANGENT_COST_DIR/stopped" ]; then code="$(cut -f1 "$STANGENT_COST_DIR/stopped")"; why="$(cut -f2- "$STANGENT_COST_DIR/stopped")"; fi
  [ ! -s "${GUARD_REFUSED:-}" ] || refused="$(sort -u "$GUARD_REFUSED")"
  # AU.9: the read-only hook's refusals during this run, one object each.
  [ ! -s "$STANGENT_COST_DIR/refusals" ] || hooks="$(tail -n "+$(( ${GUARD_RUN_REFUSALS0:-0} + 1 ))" "$STANGENT_COST_DIR/refusals" | jq -sc '.' 2>/dev/null || echo '[]')"
  for w in ${GUARD_CMD:-}; do
    log=".stangent/tickets/$w/pulls/log.jsonl"
    [[ "$w" != */* ]] && [ -s "$log" ] || continue
    versions="$(jq -c --arg k "$w" --arg v "$(tail -n 1 "$log" | jq -r '.version // empty')" '. + {($k): $v}' <<<"$versions")"
  done
  jq -nc --arg id "$STANGENT_RUN_ID" --arg at "$(date -u +%Y-%m-%dT%H:%M:%SZ)" --argjson rc "$rc" \
    --arg now "$now" --arg before "$before" --arg code "$code" --arg why "$why" --arg refused "$refused" --argjson versions "$versions" --argjson hooks "$hooks" \
    '($now | split(" ") | map(tonumber)) as $n | ($before | split(" ") | map(tonumber)) as $b
     | {event: "end", run: $id, at: $at, exit: $rc, calls: ($n[0] - $b[0]), spentUsd: ((($n[1] - $b[1]) * 1000000 | round) / 1000000),
        stop: (if $code == "" then null else {code: $code, why: $why} end),
        refused: ($refused | split("\n") | map(select(length > 0))), hookRefusals: $hooks, ticketVersions: $versions}' >>"$RUN_LOG" 2>/dev/null || true
}

# The run log's end line before exiting, in case a driver's own EXIT trap replaced guard_cleanup.
guard_exit() { run_log_end "$1"; exit "$1"; }

guard_finish() {   # <the batch's exit code>; exits with the run's
  local rc="$1" d="$STANGENT_COST_DIR" summary code why
  summary="$(awk -v cap="$COST_CAP" '{ s += $1; n++ } END { if (n) printf "spent: %d AI calls, $%.2f%s\n", n, s, (cap != "" && cap != "none") ? " of $" cap : "" }' "$d/spent")"
  [ -z "$summary" ] || printf '%s\n' "$summary" >&2
  if [ -f "$d/stopped" ]; then
    code="$(cut -f1 "$d/stopped")"; why="$(cut -f2- "$d/stopped")"
    printf 'STOPPED (%s): %s\n' "$code" "$why" >&2
    if [ "$code" = no_cap ]; then guard_exit 2; fi
    printf 'Whatever finished is kept and a step cut short records nothing. To resume, run the same command again:\n  %s\n' "$GUARD_CMD" >&2
    guard_exit 5
  fi
  # Not xargs's own code, which differs by system and can be 1: 1 here means only "refused, and the rest went on".
  [ "$rc" -eq 0 ] || guard_exit 125
  if [ -s "$GUARD_REFUSED" ]; then
    printf 'refused or failed: %s\n' "$(sort -u "$GUARD_REFUSED" | tr '\n' ' ')" >&2
    guard_exit 1
  fi
  guard_exit 0
}
