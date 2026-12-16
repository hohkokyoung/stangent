#!/usr/bin/env bash
# D522, D523 (3): Phase 5 layer 6b, an AI reads whether existing tests check the partly tested paths code can't switch off,
# through headless Claude Code.
#   stangent tests read --map <id> [--area N]… [--section ID]… --max-cost <cap> → code picks per area the paths whose switch-off verdict is
#   cant-switch-off or doesnt-compile (an exit, a change whose result is used) and read-only flows' main paths, with up to 5
#   test classes each that coverage saw run it; stangent-check-reader (Read, Grep and Glob inside the repo, never .stangent/
#   or .git/, under the read-only hook, 30 turns, capped) answers each pair checks (the assert line quoted) or doesnt, one
#   call per area → stangent tests read-check (the quote is an assert line in a test method of that class, and the class runs
#   the path; one retry per area; then a failing pair stays partly tested and is counted), then the next area.
#   The verdicts land in specs/tests/checked.json; then `stangent flows build` and `stangent tests map` show them, and you
#   commit them. The logic lives in `stangent tests read*`; this only runs the agent.
#
# usage: tests-read-run.sh [--max-cost USD|none] [--stop-at-usage PCT] [--estimate] [--model M] [--effort E] --map ID [--area N]... [--section ID]...
# --max-cost (T.2): the hard stop, see cost-guard.sh; `stangent tests read` caps each reader call at what is left of it.
# Exit: 0 ok, 1 the run or its check was refused, 2 no cap chosen, 5 stopped on the cap or a limit, 125 anything else.
# env:   STANGENT (default: stangent), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   one line: <status>\ttests\tread\t<summary>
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
AREAS=()
while [ $# -gt 0 ]; do
  case "$1" in --model|--effort|--max-cost|--stop-at-usage|--map|--area|--section) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    --map) MAP="$2"; shift 2 ;;
    --area) AREAS+=(--area "$2"); shift 2 ;;
    --section) AREAS+=(--section "$2"); shift 2 ;;
    *) usage ;;
  esac
done
[ -n "$MAP" ] || usage
DOC=tests

export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT
AGENT=stangent-check-reader

stop_if_no_envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\t%s\tread\tstangent gave no result\n' "$DOC"
  exit 125
}

read_area() {
  local step="$1" usage="$2" out schema input limits transcript
  local allowed=() denied=()
  out="$(jq -r '.result.next.output' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  while IFS= read -r f; do allowed+=("$f"); done < <(jq -r '.allowedTools[]?' <<<"$limits")
  while IFS= read -r f; do denied+=("$f"); done < <(jq -r '.disallowedTools[]?' <<<"$limits")
  input=""
  while IFS=$'\t' read -r label f; do
    input+="# $label"$'\n\n'"$(cat "$f")"$'\n\n'
  done < <(jq -r '.result.next.prompt' <<<"$step" | grep -E ': \.stangent/' | grep -v '^Write' | sed -E 's/^(.*): (\.stangent\/.*)$/\1\t\2/')
  mkdir -p ".stangent/tests/read-transcripts"
  transcript="$PWD/.stangent/tests/read-transcripts/read-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  # D523 (3): it reads the tests and code (Read, Grep, Glob inside the repo only); writes are refused by the read-only hook.
  printf '%s' "$input" | $CLAUDE -p --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" \
    ${allowed[@]+--allowedTools "${allowed[@]}"} ${denied[@]+--disallowedTools "${denied[@]}"} \
    --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
    --setting-sources "" --settings "$READ_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
    --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
    --json-schema "$schema" --output-format stream-json --verbose \
    --append-system-prompt "$UNTRUSTED_RULE You are one of stangent's AI steps: the stangent-check-reader. Your prompt holds your instructions, one area's paths with the test classes that run each, and your output schema, and on a retry your previous attempt and what to fix. The repo is your current folder: read its tests and code to answer each pair. Return the JSON as your structured output." \
    >"$transcript" 2>"$usage.err" || true
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  result_with_rounds "$transcript" "$usage"
  if jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1; then
    jq -c '.structured_output // empty' "$usage" >"$out" || true
  fi
}

guard_init "$MAXCOST" "$STOPUSAGE" 1 "$TYPED"
guard_estimate "tests read-check" 1
[ -z "$ESTIMATE" ] || exit 0
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
if [ -z "$COST_CAP" ]; then
  guard_stop no_cap "an AI reads whether existing tests check the partly tested paths code can't switch off, which costs money, and no cap was chosen. Pass --max-cost <dollars> (or STANGENT_MAX_COST), or --max-cost none."
  guard_finish 0
fi
if ! ai_settings "$AGENT"; then
  printf 'error\t%s\tsettings\t%s\n' "$DOC" "$AI_SETTINGS_ERROR"
  exit 125
fi
export AI_MODEL AI_EFFORT
export READ_SETTINGS
READ_SETTINGS="$(guard_read_only_settings '{"autoMemoryEnabled":false}')"

step="$($STANGENT tests read --map "$MAP" ${AREAS[@]+"${AREAS[@]}"} --max-cost "$COST_CAP" || true)"
stop_if_no_envelope "$step"
guard_mark_refused "$step" "tests read"
usage="$(mktemp)"
action="$(jq -r '.result.next.action // "none"' <<<"$step" 2>/dev/null || echo none)"
guard_app_before
while [ "$action" = read ]; do
  own="$(jq -r '.result.next.limits.maxBudgetUsd // empty' <<<"$step")"
  if ! guard_before_call "$own"; then guard_stopped_line "$DOC" | sed 's/$/\tread/'; break; fi
  read_area "$step" "$usage"
  if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then guard_stopped_line "$DOC" | sed 's/$/\tread/'; break; fi
  if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
    why="$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ')"
    printf 'error\t%s\tread\t%s\n' "$DOC" "${why:-claude exited without a result}"
    rm -f "$usage" "$usage.raw" "$usage.err"
    guard_app_after
    exit 125
  fi
  stamp_usage "$usage" "$AGENT" agentic
  step="$($STANGENT tests read-check --usage "$usage" || true)"
  stop_if_no_envelope "$step"
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
done
guard_app_after
rm -f "$usage" "$usage.raw" "$usage.err"
printf '%s\t%s\tread\t%s\n' "$(jq -r 'if .ok then "read" else .error.code end' <<<"$step")" "$DOC" "$(jq -r '.result.summary // empty' <<<"$step")"
guard_mark_refused "$step" "tests read-check"
guard_finish 0
