#!/usr/bin/env bash
# Phase 7b layer 5 (D628, D629, D614 (4), D561, D647): a release's AI steps, through headless Claude Code.
#   advise   the adviser at a choice: --plan F (a saved plan's dependency findings), else the conflict the build stopped on
#   explain  each ticket of a built release, before → after (D561's explainer and check)
#   rewrite  the adapter rewrites the stopped ticket's change onto the target's code in a scratch copy; code checks it
# `stangent release <step>` prepares and hands out the step; the agent runs (read-only in a throwaway worktree, or editing
# only the rewrite's scratch copy); `stangent release ai-check` checks the answer and hands out the next, if any. One cap per
# release, kept on its ledger by stangent (--max-cost, else release.maxCost); this script's hard stop is what's left of it.
# Without a cap nothing runs and the output says so. The logic lives in `stangent release *`; this only runs the agents.
#
# usage: release-run.sh advise|explain|rewrite [--plan FILE] [--branch B] [--max-cost USD|none] [--stop-at-usage PCT] [--estimate] [--model M] [--effort E]
# Exit: 0 ok, 1 a step was refused, 5 stopped on the cap or a limit (what was checked is kept), 125 anything else.
# env:   STANGENT (default: stangent), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   stdout: the last `stangent release` result (JSON envelope); stderr: one line per step: <status>\trelease <step>\t<summary>
set -euo pipefail

source "$(dirname "$0")/cost-guard.sh"
source "$(dirname "$0")/ai-run.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }

[ $# -ge 1 ] || usage
WHAT="$1"; shift
case "$WHAT" in advise|explain|rewrite) ;; *) usage ;; esac
PLAN=""
BRANCH=""
MODEL=""
EFFORT=""
MAXCOST=""
STOPUSAGE=""
ESTIMATE=""
while [ $# -gt 0 ]; do
  case "$1" in --plan|--branch|--model|--effort|--max-cost|--stop-at-usage) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --plan) PLAN="$2"; shift 2 ;;
    --branch) BRANCH="$2"; shift 2 ;;
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    *) usage ;;
  esac
done
[ -z "$PLAN" ] || [ "$WHAT" = advise ] || { printf 'usage\trelease %s\t--plan is for advise\n' "$WHAT" >&2; usage; }
MAXCOST="${MAXCOST:-${STANGENT_MAX_COST:-}}"
export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT
AGENT=""

if ! git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  printf 'error\trelease %s\tnot a git repo\n' "$WHAT" >&2
  exit 125
fi

envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\trelease %s\tstangent gave no result\n' "$WHAT" >&2
  exit 125
}

args=(release "$WHAT")
[ -z "$PLAN" ] || args+=(--plan "$PLAN")
[ -z "$BRANCH" ] || args+=(--branch "$BRANCH")
[ -z "$MAXCOST" ] || args+=(--max-cost "$MAXCOST")
step="$($STANGENT "${args[@]}" || true)"
envelope "$step"
if jq -e '.ok == false' <<<"$step" >/dev/null 2>&1; then
  printf 'refused\trelease %s\t%s\n' "$WHAT" "$(jq -r '.error.message // .error.code' <<<"$step")" >&2
  printf '%s\n' "$step"
  exit 1
fi
action="$(jq -r '.result.next.action // "none"' <<<"$step")"
if [ "$action" != run ]; then
  printf '%s\trelease %s\t%s\n' "$(jq -r 'if .result.ai.ran then "done" else "free" end' <<<"$step")" "$WHAT" "$(jq -r '.result.summary // empty' <<<"$step")" >&2
  printf '%s\n' "$step"
  exit 0
fi

# The hard stop: what's left of the release's cap on its ledger (none: no total, each call still its own budget).
CAP="$(jq -r '.result.ai.leftUsd // "none" | tostring' <<<"$step")"
guard_init "$CAP" "$STOPUSAGE" 1 "$TYPED"
# At least one call: the explainer makes one a ticket, each step one more on a retry.
guard_estimate "release ai-check" 1
[ -z "$ESTIMATE" ] || exit 0
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
READ_SETTINGS="$(guard_read_only_settings '{"autoMemoryEnabled":false}')"

take_step() {
  local agent
  agent="$(jq -r '.result.next.agent' <<<"$step")"
  [ "$agent" != "$AGENT" ] || return 0
  AGENT="$agent"
  if ! ai_settings "$AGENT"; then
    printf 'error\trelease %s\tsettings\t%s\n' "$WHAT" "$AI_SETTINGS_ERROR" >&2
    exit 125
  fi
  export AI_MODEL AI_EFFORT
}

system_prompt() {
  case "$AGENT" in
    stangent-release-adapter) printf '%s' "You are one of stangent's AI steps: the stangent-release-adapter. Your prompt holds your instructions, the ticket's change, the left-out commits it was built on, the files you may change and your output schema, and on a retry the checks that failed. The scratch copy is your current folder. Return your answer as your structured output." ;;
    *) printf '%s' "You are one of stangent's AI steps: the $AGENT. Your prompt holds your instructions, the change or the choices with the commits involved, their lines numbered, and your output schema, and on a retry your previous attempt and what to fix. The repo is your current folder. Return the JSON as your structured output." ;;
  esac
}

# The prompt's files, each under its label: the input, and on a retry the previous answer and what to fix.
prompt_input() {
  local input="" label f
  while IFS=$'\t' read -r label f; do
    input+="# $label"$'\n\n'"$(cat "$f")"$'\n\n'
  done < <(jq -r '.result.next.prompt' <<<"$step" | grep -E ': \.stangent/' | grep -v '^Write' | sed -E 's/^(.*): (\.stangent\/.*)$/\1\t\2/')
  printf '%s' "$input"
}

# One call. The adviser and the explainer read a throwaway worktree of the step's commit (never the repo folder: no
# .stangent/, nothing untracked), read-only; the adapter edits only its scratch copy, with no git and no shell (D629 (4)).
call() {
  local usage="$1" out schema limits root dir tmp="" transcript input allowed=() denied=() settings
  out="$(jq -r '.result.next.output' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  input="$(prompt_input)"
  if [ "$AGENT" = stangent-release-adapter ]; then
    dir="$(jq -r '.cwd' <<<"$limits")"
    settings='{"autoMemoryEnabled":false}'
  else
    root="$(jq -r '.root' <<<"$limits")"
    tmp="$(cd "$(mktemp -d)" && pwd -P)"
    if ! git worktree add --detach -q "$tmp/repo" "$(jq -r '.result.next.commit' <<<"$step")" 2>"$tmp/error"; then
      printf 'error\trelease %s\tno worktree for the %s: %s\n' "$WHAT" "$AGENT" "$(head -c 300 "$tmp/error" | tr '\n' ' ')" >&2
      rm -rf "$tmp"; : >"$usage"; return 0
    fi
    dir="$tmp/repo/$(git rev-parse --show-prefix)"; dir="${dir%/}"
    limits="$(jq -c --arg root "$root" --arg wt "/$dir" 'walk(if type == "string" then (if startswith("Read(" + $root) then "Read(" + $wt + ltrimstr("Read(" + $root) else . end) else . end)' <<<"$limits")"
    settings="$READ_SETTINGS"
  fi
  while IFS= read -r f; do allowed+=("$f"); done < <(jq -r '.allowedTools[]' <<<"$limits")
  while IFS= read -r f; do denied+=("$f"); done < <(jq -r '.disallowedTools[]?' <<<"$limits")
  mkdir -p .stangent/releases/ai/transcripts
  transcript="$PWD/.stangent/releases/ai/transcripts/$(jq -r '.result.next.step' <<<"$step")-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  (
    [ -z "$tmp" ] || trap 'git worktree remove --force "'"$tmp"'/repo" >/dev/null 2>&1; rm -rf "'"$tmp"'"' EXIT INT TERM
    printf '%s' "$input" | (cd "$dir" && $CLAUDE -p --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" --allowedTools "${allowed[@]}" \
      ${denied[@]+--disallowedTools "${denied[@]}"} --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
      --setting-sources "" --settings "$settings" --strict-mcp-config --disable-slash-commands --no-session-persistence \
      --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
      --json-schema "$schema" --output-format stream-json --verbose \
      --append-system-prompt "$(system_prompt) $UNTRUSTED_RULE") \
      >"$transcript" 2>"$usage.err" || true
  )
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  result_with_rounds "$transcript" "$usage"
  if jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1; then
    jq -c '.structured_output // empty' "$usage" >"$out" || true
  fi
}

# A call the run stops after still cost money: on the ledger, unchecked, so a re-run doesn't see the whole cap left.
record_spent() {
  jq -e '.type == "result"' "$1" >/dev/null 2>&1 || return 0
  stamp_usage "$1" "$AGENT" agentic
  $STANGENT release ai-check --usage "$1" --record-only >/dev/null 2>&1 || true
}

usage_file="$(mktemp)"
# Stopped (Ctrl-C, a kill) after a call returned but before its check: its cost still goes on the ledger (fresh check).
trap 'record_spent "$usage_file"; rm -f "$usage_file" "$usage_file.raw" "$usage_file.err"; exit 130' INT TERM
guard_app_before
while [ "$action" = run ]; do
  take_step
  own="$(jq -r '.result.next.limits.maxBudgetUsd // empty' <<<"$step")"
  if ! guard_before_call "$own"; then guard_stopped_line "release $WHAT" >&2; break; fi
  : >"$usage_file"
  call "$usage_file"
  if ! guard_after_call "$usage_file.raw" "$usage_file" "$usage_file.err"; then record_spent "$usage_file"; guard_stopped_line "release $WHAT" >&2; break; fi
  if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage_file" >/dev/null 2>&1; then
    record_spent "$usage_file"
    why="$(jq -r '.result // .error // empty' "$usage_file" 2>/dev/null | head -c 200 | tr '\n' ' ')"
    printf 'error\trelease %s\t%s\n' "$WHAT" "${why:-claude exited without a result}" >&2
    rm -f "$usage_file" "$usage_file.raw" "$usage_file.err"
    guard_app_after
    exit 125
  fi
  stamp_usage "$usage_file" "$AGENT" agentic
  step="$($STANGENT release ai-check --usage "$usage_file" || true)"
  : >"$usage_file"   # counted: a stop from here on records nothing twice
  envelope "$step"
  printf '%s\trelease %s\t%s\n' "$(jq -r '.result.run // .error.code' <<<"$step")" "$WHAT" "$(jq -r '.result.summary // .error.message // empty' <<<"$step")" >&2
  if jq -e '.ok == false' <<<"$step" >/dev/null 2>&1; then printf '%s\n' "$step"; guard_app_after; exit 1; fi
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
done
guard_app_after
rm -f "$usage_file" "$usage_file.raw" "$usage_file.err"
printf '%s\n' "$step"
guard_finish 0
