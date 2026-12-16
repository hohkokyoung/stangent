#!/usr/bin/env bash
# D525: Phase 5 layer 7, gap tests for the paths no test proves, through headless Claude Code.
#   stangent tests fill --map <id> [--area N]… [--section ID]… [--max N] --max-cost <cap> → code picks per area the ❌ and 🟡 paths it can switch
#   off (🔒, main paths, own exits, shared last; --max per area, default 8), makes each area's branch stangent/tests-<area> in a
#   worktree under .stangent/tests-fill/<area>/ (a clean checkout needed); stangent-test-writer (in that worktree, editing only
#   the test targets' folders, running only their build and test commands, capped) writes one test per path, one call per
#   area → stangent tests fill-check (one listed path, a file a target runs, no existing test or file changed, no mock in an
#   integration file, passes three runs today, fails with its path switched off; one retry per area; then a failing test is
#   dropped with its file), kept tests committed on the area's branch with their verdicts in checked.json, then the next area.
#   Nothing is pushed: read each area's report in /stangent:tests and merge its branch in your own pull request.
#   The logic lives in `stangent tests fill*`; this only runs the agent.
#
# usage: tests-fill-run.sh [--max-cost USD|none] [--stop-at-usage PCT] [--estimate] [--model M] [--effort E] [--max N] [--replace] --map ID [--area N]... [--section ID]...
# --max-cost (T.2): the hard stop, see cost-guard.sh; `stangent tests fill` caps each writer call at what is left of it.
# Exit: 0 ok, 1 the run or its check was refused, 2 no cap chosen, 5 stopped on the cap or a limit, 125 anything else.
# env:   STANGENT (default: stangent), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   one line: <status>\ttests\tfill\t<summary>
set -euo pipefail

source "$(dirname "$0")/cost-guard.sh"
source "$(dirname "$0")/ai-run.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }

MODEL=""
EFFORT=""
MAXCOST=""
STOPUSAGE=""
ESTIMATE=""
MAP=""
EXTRA=()
while [ $# -gt 0 ]; do
  case "$1" in --model|--effort|--max-cost|--stop-at-usage|--map|--area|--section|--max) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    --map) MAP="$2"; shift 2 ;;
    --area) EXTRA+=(--area "$2"); shift 2 ;;
    --section) EXTRA+=(--section "$2"); shift 2 ;;
    --max) EXTRA+=(--max "$2"); shift 2 ;;
    --replace) EXTRA+=(--replace); shift ;;
    *) usage ;;
  esac
done
[ -n "$MAP" ] || usage
DOC=tests

export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT
AGENT=stangent-test-writer

stop_if_no_envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\t%s\tfill\tstangent gave no result\n' "$DOC"
  exit 125
}

write_area() {
  local step="$1" usage="$2" out schema input limits transcript cwd
  local allowed=() denied=()
  out="$PWD/$(jq -r '.result.next.output' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  cwd="$(jq -r '.cwd' <<<"$limits")"
  while IFS= read -r f; do allowed+=("$f"); done < <(jq -r '.allowedTools[]?' <<<"$limits")
  while IFS= read -r f; do denied+=("$f"); done < <(jq -r '.disallowedTools[]?' <<<"$limits")
  input=""
  while IFS=$'\t' read -r label f; do
    input+="# $label"$'\n\n'"$(cat "$f")"$'\n\n'
  done < <(jq -r '.result.next.prompt' <<<"$step" | grep -E ': \.stangent/' | grep -v '^Write' | sed -E 's/^(.*): (\.stangent\/.*)$/\1\t\2/')
  mkdir -p ".stangent/tests-fill/transcripts"
  transcript="$PWD/.stangent/tests-fill/transcripts/fill-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  # D525: it works in the area's worktree; no user or project settings, no MCP, no auto memory (as every stangent driver).
  agent_env "$limits" "$(dirname "$out")/agent-env.json"
  agent_prepare "$limits" '{"autoMemoryEnabled":false}'
  ( cd "$cwd" && printf '%s' "$input" | env ${AGENT_ENV[@]+"${AGENT_ENV[@]}"} CLAUDE_BASH_MAINTAIN_PROJECT_WORKING_DIR=1 $CLAUDE -p --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" \
    ${allowed[@]+--allowedTools "${allowed[@]}"} ${denied[@]+--disallowedTools "${denied[@]}"} \
    --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
    --setting-sources "" --settings "$AGENT_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
    --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
    --json-schema "$schema" --output-format stream-json --verbose \
    --append-system-prompt "$UNTRUSTED_RULE You are one of stangent's AI steps: the stangent-test-writer in gap mode. Your prompt holds your instructions, one area's paths no test proves yet, the test targets and commands you may use, and your output schema, and on a retry your previous attempt and what to fix. Your current folder is the area's worktree: write your tests there, never change the app's code or an existing test. Return the JSON as your structured output." \
    >"$transcript" 2>"$usage.err" ) || true
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  result_with_rounds "$transcript" "$usage"
  if jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1; then
    jq -c '.structured_output // empty' "$usage" >"$out" || true
  fi
}

guard_init "$MAXCOST" "$STOPUSAGE" 1 "$TYPED"
guard_estimate "tests fill-check" 1
[ -z "$ESTIMATE" ] || exit 0
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
if [ -z "$COST_CAP" ]; then
  guard_stop no_cap "the test writer writes gap tests for the paths no test proves, which costs money, and no cap was chosen. Pass --max-cost <dollars> (or STANGENT_MAX_COST), or --max-cost none."
  guard_finish 0
fi
if ! ai_settings "$AGENT"; then
  printf 'error\t%s\tsettings\t%s\n' "$DOC" "$AI_SETTINGS_ERROR"
  exit 125
fi
export AI_MODEL AI_EFFORT

step="$($STANGENT tests fill --map "$MAP" ${EXTRA[@]+"${EXTRA[@]}"} --max-cost "$COST_CAP" || true)"
stop_if_no_envelope "$step"
guard_mark_refused "$step" "tests fill"
usage="$(mktemp)"
action="$(jq -r '.result.next.action // "none"' <<<"$step" 2>/dev/null || echo none)"
guard_app_before
while [ "$action" = write ]; do
  own="$(jq -r '.result.next.limits.maxBudgetUsd // empty' <<<"$step")"
  if ! guard_before_call "$own"; then guard_stopped_line "$DOC" | sed 's/$/\tfill/'; break; fi
  write_area "$step" "$usage"
  if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then guard_stopped_line "$DOC" | sed 's/$/\tfill/'; break; fi
  if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
    why="$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ')"
    printf 'error\t%s\tfill\t%s\n' "$DOC" "${why:-claude exited without a result}"
    rm -f "$usage" "$usage.raw" "$usage.err"
    guard_app_after
    exit 125
  fi
  stamp_usage "$usage" "$AGENT" agentic
  step="$($STANGENT tests fill-check --usage "$usage" || true)"
  stop_if_no_envelope "$step"
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
done
guard_app_after
rm -f "$usage" "$usage.raw" "$usage.err"
printf '%s\t%s\tfill\t%s\n' "$(jq -r 'if .ok then "filled" else .error.code end' <<<"$step")" "$DOC" "$(jq -r '.result.summary // empty' <<<"$step")"
guard_mark_refused "$step" "tests fill-check"
guard_finish 0
