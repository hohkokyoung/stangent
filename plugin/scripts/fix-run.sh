#!/usr/bin/env bash
# Runs Phase 4's fix loop for bugs through headless Claude Code (D343–D350):
#   stangent fix start → fix prepare → stangent-fixer (multi-turn, in the ticket's worktree, under limits) → fix check
#   → once every code check passed, the fixer's second look at the value path (its own short call) → fix look (D461)
#   → when the repo has committed rule files, stangent-skill-reviewer (read-only, in the same worktree) → fix standards
#   (D442, D446) → (one retry for the fixer on any failed check) → fix report
# The logic lives in `stangent fix`; this only runs the agent each step names and hands its result back. Each ticket
# needs a reproduced bug proof first (`ticket-run.sh --prove`); without one `fix start` refuses and the report says
# "no failing test" (D346). Every fix is on its own branch, stangent/fix-<KEY>, in .stangent/fix/<KEY>/worktree:
# nothing is ever pushed and no pull request is opened (D347).
#
# usage: fix-run.sh [--jobs N] [--max-cost USD|none] [--stop-at-usage PCT] [--estimate] [--model M] [--effort E] [--context files|ticket|bundle] [--base REF] [--replace] [--feature] <KEY>...
# --context (D345, D357): what the fixer gets: files (the ticket, the code, the failing test and the finder's files, the
# default), ticket (without the files) or bundle (the whole ticket bundle). --base: the commit the branch starts from (default HEAD). --replace: start again,
# removing the ticket's earlier fix worktree and branch.
# --feature (D426): a feature whose acceptance tests a developer approved and `stangent feature slices` grouped: branch
# stangent/feature-<KEY>, the tests committed first, then one fixer per slice in order, each through checks 1–5; a slice
# that passes is committed and the next prepared; one that fails after its retry stops the feature.
# A ticket made from a known edge case, or the case's own key (EDGECASE-48213077; D794, D796): its bug proof is run first, by ticket-run.sh, under this run's one --max-cost; a case the proof can't reproduce stops there, with no fix tried.
# --model, --effort (D348, D351): Sonnet 5.5 at medium effort unless given; they win over stangent.yaml, as on every driver.
# They set the fixer only: the standards check's reviewer always runs as D445 measured it, Sonnet 5.5 at medium effort.
# Caps (D348): each fixer call 30 turns and $1 and never more than what's left of the ticket's $3, the proof's cost
# included (stangent.yaml `fix:`); each reviewer call 20 turns and $0.30, inside the same $3 (D446); --max-cost is the run's
# hard stop (cost-guard.sh). A call starts only if all its cap is left.
# Exit: 0 ok, 1 something refused or failed (the rest went on), 2 no cap chosen, 5 stopped on the cap or a limit, 125 the batch stopped on anything else.
# env:   STANGENT (default: stangent), PLUGIN_DIR (default: this plugin), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   one line per ticket and step: <status>\t<key>\t<step>; the last per ticket is <why it stopped>\t<key>\tfix
set -euo pipefail

source "$(dirname "$0")/cost-guard.sh"
source "$(dirname "$0")/ai-run.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }

JOBS=1
MODEL=""
EFFORT=""
CONTEXT=files
BASE=""
REPLACE=""
FEATURE=""
MAXCOST=""
STOPUSAGE=""
ESTIMATE=""
KEYS=()
while [ $# -gt 0 ]; do
  case "$1" in --jobs|--model|--effort|--context|--base|--max-cost|--stop-at-usage) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --jobs) JOBS="$2"; shift 2 ;;
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    --context) CONTEXT="$2"; shift 2 ;;
    --base) BASE="$2"; shift 2 ;;
    --replace) REPLACE=1; shift ;;
    --feature) FEATURE=1; shift ;;
    -*) usage ;;
    *) KEYS+=("$1"); shift ;;
  esac
done
[ ${#KEYS[@]} -gt 0 ] || usage
case "$JOBS" in ''|0|*[!0-9]*) usage ;; esac
case "$CONTEXT" in files|ticket|bundle) ;; *) usage ;; esac
# D348: the fixer runs on Sonnet 5.5 at medium effort; a flag changes it for one run (D351).
MODEL="${MODEL:-claude-sonnet-5-5}"
EFFORT="${EFFORT:-medium}"
# The reviewer as D443–D445 measured it, whatever the fixer runs on.
REVIEW_MODEL=claude-sonnet-5-5
REVIEW_EFFORT=medium

export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT CONTEXT BASE REPLACE FEATURE REVIEW_MODEL REVIEW_EFFORT
export PLUGIN_DIR="${PLUGIN_DIR:-$(cd "$(dirname "$0")/.." && pwd)}"

# The fixer: the plugin's agent, started in the ticket's worktree with its input on stdin (it may not read stangent's
# folder), allowed only the tools and commands `stangent fix` named, with its caps; its plan comes back as structured
# output and is written where the step wants it. The whole conversation is kept beside the run.
fixer_call() {
  local step="$1" usage="$2" key="$3" limits cwd input schema out transcript allowed=() denied=()
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  cwd="$(jq -r '.cwd' <<<"$limits")"
  out="$(jq -r '.result.next.output' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  input="$(cat "$(jq -r '.result.next.input' <<<"$step")")"
  while IFS= read -r t; do allowed+=("$t"); done < <(jq -r '.allowedTools[]' <<<"$limits")
  while IFS= read -r t; do denied+=("$t"); done < <(jq -r '.disallowedTools[]?' <<<"$limits")
  local kind=fix
  [ -z "${FEATURE:-}" ] || kind=feature
  mkdir -p ".stangent/$kind/$key/transcripts"
  transcript="$PWD/.stangent/$kind/$key/transcripts/fixer-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  # No user or project settings (their allow rules would widen the fixer's), no MCP, no auto memory. Each command starts
  # back in the worktree (D89). Not `--agent stangent:stangent-fixer`: an agent's `tools:` list drops the StructuredOutput
  # tool `--json-schema` needs, and the plugin's read-only hook fires on its name (D354). Called as the file finder is;
  # the instructions are in the input.
  agent_env "$limits" ".stangent/$kind/$key/agent-env.json"
  agent_prepare "$limits" '{"autoMemoryEnabled":false}'
  printf '%s' "$input" | (cd "$cwd" && env ${AGENT_ENV[@]+"${AGENT_ENV[@]}"} CLAUDE_BASH_MAINTAIN_PROJECT_WORKING_DIR=1 $CLAUDE -p \
    --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" --allowedTools "${allowed[@]}" \
    ${denied[@]+--disallowedTools "${denied[@]}"} --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
    --setting-sources "" --settings "$AGENT_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
    --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
    --json-schema "$schema" --output-format stream-json --verbose \
    --append-system-prompt "$UNTRUSTED_RULE You are one of stangent's AI steps: the stangent-fixer. Your prompt holds your instructions, the bug, the failing test, your limits and your output schema, and on a retry the checks that failed. The worktree is your current folder. Return your plan as your structured output.") \
    >"$transcript" 2>"$usage.err" || true
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  result_with_rounds "$transcript" "$usage"
  if jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1; then
    jq -c '.structured_output // empty' "$usage" >"$out" || true
  fi
}

# The standards check's reviewer (D442, D446): read-only (Read, Grep, Glob, and the read-only hook) in the ticket's worktree,
# where the fixer's edits are, with its input on stdin; its findings come back as structured output.
reviewer_call() {
  local step="$1" usage="$2" key="$3" limits cwd input schema out transcript allowed=() denied=()
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  cwd="$(jq -r '.cwd' <<<"$limits")"
  out="$(jq -r '.result.next.output' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  input="$(cat "$(jq -r '.result.next.input' <<<"$step")")"
  while IFS= read -r t; do allowed+=("$t"); done < <(jq -r '.allowedTools[]' <<<"$limits")
  while IFS= read -r t; do denied+=("$t"); done < <(jq -r '.disallowedTools[]?' <<<"$limits")
  local kind=fix
  [ -z "${FEATURE:-}" ] || kind=feature
  mkdir -p ".stangent/$kind/$key/transcripts"
  transcript="$PWD/.stangent/$kind/$key/transcripts/reviewer-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  printf '%s' "$input" | (cd "$cwd" && $CLAUDE -p --model "$REVIEW_MODEL" --effort "$REVIEW_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" --allowedTools "${allowed[@]}" \
    ${denied[@]+--disallowedTools "${denied[@]}"} --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
    --setting-sources "" --settings "$REVIEW_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
    --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
    --json-schema "$schema" --output-format stream-json --verbose \
    --append-system-prompt "$UNTRUSTED_RULE You are one of stangent's AI steps: the stangent-skill-reviewer. Your prompt holds your instructions, the repo's rule files, the change with its added lines numbered, and your output schema, and on a retry your previous attempt and what to fix. The repo, with the change in it, is your current folder. Return the JSON as your structured output.") \
    >"$transcript" 2>"$usage.err" || true
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  result_with_rounds "$transcript" "$usage"
  if jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1; then
    jq -c '.structured_output // empty' "$usage" >"$out" || true
  fi
}

# stangent crashed: no envelope, so no next step to read. Without this the loop below would call Claude on nothing, forever.
stop_if_no_envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\t%s\t%s\tstangent gave no result\n' "$2" "$3"
  if [ -n "${4:-}" ]; then rm -f "$4"; fi
  exit 255
}

# One ticket to the end: start, prepare, the fixer and its check (again on the one retry), the report.
run_fix() {
  local key="$1" out step usage action reason
  out="$($STANGENT fix start "$key" ${BASE:+--base "$BASE"} ${REPLACE:+--replace} ${FEATURE:+--feature} || true)"
  stop_if_no_envelope "$out" "$key" start ""
  printf '%s\t%s\tstart\n' "$(jq -r 'if .ok then "started" else .error.code end' <<<"$out")" "$key"
  if ! jq -e '.ok' <<<"$out" >/dev/null 2>&1; then
    printf 'error\t%s\tstart\t%s\n' "$key" "$(jq -r '.error.message // "no result"' <<<"$out" | head -c 300)" >&2
    # No failing test (D346): recorded, so the report says why the ticket goes back with no fix tried.
    if [ "$(jq -r '.error.code // ""' <<<"$out")" = no_failing_test ]; then $STANGENT fix report "$key" >/dev/null || true; fi
    guard_mark_refused "$out" "$key start"
    return 0
  fi
  jq -r '.result.warnings[]? | "note: '"$key"': " + .' <<<"$out" >&2 || true
  step="$($STANGENT fix prepare "$key" --context "$CONTEXT" || true)"
  stop_if_no_envelope "$step" "$key" prepare ""
  usage="$(mktemp)"
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
  while [ "$action" = run ] || [ "$action" = prepare ] || [ "$action" = review ] || [ "$action" = look ]; do
    # A feature's slice passed (D426): the next slice is prepared, then its fixer runs.
    if [ "$action" = prepare ]; then
      step="$($STANGENT fix prepare "$key" --context "$CONTEXT" || true)"
      stop_if_no_envelope "$step" "$key" prepare "$usage"
      printf '%s\t%s\tslice %s\n' "$(jq -r '.result.status // .error.code' <<<"$step")" "$key" "$(jq -r '.result.slice // ""' <<<"$step")"
      action="$(jq -r '.result.next.action // "none"' <<<"$step")"
      continue
    fi
    # Every code check passed (D461): the fixer's second look at the value path's places its change didn't touch, its own
    # short call, then code checks the answers and any new edits (put back if a check fails; the green fix stands).
    if [ "$action" = look ]; then
      if ! guard_before_call "$(jq -r '.result.next.limits.maxBudgetUsd' <<<"$step")"; then
        guard_stopped_line "$key" | sed 's/$/\tlook/'
        rm -f "$usage" "$usage.raw" "$usage.err"
        exit 255
      fi
      fixer_call "$step" "$usage" "$key"
      if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then
        guard_stopped_line "$key" | sed 's/$/\tlook/'
        rm -f "$usage" "$usage.raw" "$usage.err"
        exit 255
      fi
      # Claude Code itself failed: the fix is green, so `fix look` records the look as not checked and the run goes on.
      if ! jq -e '.type == "result"' "$usage" >/dev/null 2>&1; then
        jq -cn '{type: "result", is_error: true, subtype: "error_during_execution", total_cost_usd: 0, num_turns: 0, result: "claude exited without a result"}' >"$usage"
      fi
      stamp_usage "$usage" stangent-fixer agentic
      step="$($STANGENT fix look "$key" --usage "$usage" || true)"
      stop_if_no_envelope "$step" "$key" look "$usage"
      printf '%s\t%s\tlook\n' "$(jq -r '.result.status // .error.code' <<<"$step")" "$key"
      action="$(jq -r '.result.next.action // "none"' <<<"$step")"
      continue
    fi
    # Every code check passed (D442, D446): the reviewer checks the change against the repo's rules, then code checks it.
    if [ "$action" = review ]; then
      if ! guard_before_call "$(jq -r '.result.next.limits.maxBudgetUsd' <<<"$step")"; then
        guard_stopped_line "$key" | sed 's/$/\tstandards/'
        rm -f "$usage" "$usage.raw" "$usage.err"
        exit 255
      fi
      reviewer_call "$step" "$usage" "$key"
      if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then
        guard_stopped_line "$key" | sed 's/$/\tstandards/'
        rm -f "$usage" "$usage.raw" "$usage.err"
        exit 255
      fi
      # Claude Code itself failed: the fix is green, so `fix standards` records the review as not checked (never passed)
      # and the ticket ends as it would; the batch goes on (a real outage stops it at the next fixer call).
      if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
        why="$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ' || true)"
        printf 'error\t%s\tstandards\t%s\n' "$key" "${why:-claude exited without a result}" >&2
        if ! jq -e '.type == "result"' "$usage" >/dev/null 2>&1; then
          jq -cn --arg why "${why:-claude exited without a result}" '{type: "result", is_error: true, subtype: "error_during_execution", total_cost_usd: 0, num_turns: 0, result: $why}' >"$usage"
        fi
      fi
      AI_MODEL="$REVIEW_MODEL" AI_EFFORT="$REVIEW_EFFORT" stamp_usage "$usage" stangent-skill-reviewer agentic
      step="$($STANGENT fix standards "$key" --usage "$usage" || true)"
      stop_if_no_envelope "$step" "$key" standards "$usage"
      printf '%s\t%s\tstandards\n' "$(jq -r '.result.status // .error.code' <<<"$step")" "$key"
      action="$(jq -r '.result.next.action // "none"' <<<"$step")"
      continue
    fi
    if { [ -z "${AI_ALL_CHECKED:-}" ] && ! ai_settings_all; } || ! ai_settings stangent-fixer; then
      printf 'error\t%s\tfix\t%s\n' "$key" "$AI_SETTINGS_ERROR"
      rm -f "$usage"
      exit 255
    fi
    AI_ALL_CHECKED=1
    # The hard stop (T.2): the call may spend all of its own cap, so it starts only if that much is left.
    if ! guard_before_call "$(jq -r '.result.next.limits.maxBudgetUsd' <<<"$step")"; then
      guard_stopped_line "$key" | sed 's/$/\tfix/'
      rm -f "$usage" "$usage.raw" "$usage.err"
      exit 255
    fi
    fixer_call "$step" "$usage" "$key"
    if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then
      guard_stopped_line "$key" | sed 's/$/\tfix/'
      rm -f "$usage" "$usage.raw" "$usage.err"
      exit 255
    fi
    # Claude Code itself failed (an outage, no login): not the fixer's doing, so nothing is recorded; `--replace` starts
    # again. Only a call that hit its own turn or dollar cap goes on to `check`, which stops the ticket there (D348).
    if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
      printf 'error\t%s\tfix\t%s\n' "$key" "$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ' || true)"
      rm -f "$usage" "$usage.raw" "$usage.err"
      exit 255
    fi
    stamp_usage "$usage" stangent-fixer agentic
    step="$($STANGENT fix check "$key" --usage "$usage" || true)"
    stop_if_no_envelope "$step" "$key" check "$usage"
    printf '%s\t%s\tcheck\n' "$(jq -r '.result.status // .error.code' <<<"$step")" "$key"
    action="$(jq -r '.result.next.action // "none"' <<<"$step")"
  done
  rm -f "$usage" "$usage.raw" "$usage.err"
  out="$($STANGENT fix report "$key" || true)"
  reason="$(jq -r '.result.stop.reason // .error.code // "error"' <<<"$out")"
  printf '%s\t%s\tfix\n' "$reason" "$key"
  [ "$reason" = fixed ] || guard_mark_refused '{"ok":false}' "$key $reason"
}
export -f run_fix fixer_call reviewer_call stop_if_no_envelope
export -f guard_before_call guard_after_call guard_stop guard_stopped_line guard_lock guard_unlock guard_mark_refused

guard_init "$MAXCOST" "$STOPUSAGE" "$JOBS" "$TYPED"
# The reviewer's settings, made here where the hook's path is known: no auto memory, every write refused.
REVIEW_SETTINGS="$(guard_read_only_settings '{"autoMemoryEnabled":false}')"
export REVIEW_SETTINGS
# At least one fixer call a ticket; a retry adds one.
guard_estimate "fix check" "${#KEYS[@]}"
[ -z "$ESTIMATE" ] || exit 0
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
# Known edge cases (D794, D796): the ticket made from one is what is fixed, or the case itself where the project has no tracker.
# Pulled with its cited code as starting points, then proven, one at a time, before the checkout is compared (a proof writes its
# test there). The same cost folder and run id, so one cap and one run. A project's ordinary tickets pass through untouched.
RUN_KEYS=()
for key in "${KEYS[@]}"; do
  out="$($STANGENT ticket edge-case "$key" 2>/dev/null || true)"
  if ! jq -e '.ok' <<<"$out" >/dev/null 2>&1; then
    printf 'error\t%s\tstart\t%s\n' "$key" "$(jq -r '.error.message // "no result"' <<<"$out" 2>/dev/null | head -c 300)" >&2
    guard_mark_refused '{"ok":false}' "$key start"
    continue
  fi
  fixkey="$(jq -r '.result.fixKey // empty' <<<"$out")"
  if [ -n "$fixkey" ]; then
    if [ -n "$FEATURE" ]; then echo "--feature doesn't go with a known edge case ($key): it is a bug" >&2; exit 2; fi
    key="$fixkey"
    (unset MODEL EFFORT; "$(dirname "$0")/ticket-run.sh" ${MAXCOST:+--max-cost "$MAXCOST"} ${STOPUSAGE:+--stop-at-usage "$STOPUSAGE"} --no-find --prove "$key") || guard_mark_refused '{"ok":false}' "$key prove"
  fi
  RUN_KEYS+=("$key")
done
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
[ ${#RUN_KEYS[@]} -gt 0 ] || guard_finish 0
# The fix works in its own worktree: the developer's checkout must come out as it went in (T.5).
guard_app_before
rc=0
printf '%s\0' "${RUN_KEYS[@]}" | xargs -0 -n 1 -P "$JOBS" bash -c 'run_fix "$1"' _ || rc=$?
guard_app_after
guard_finish "$rc"
