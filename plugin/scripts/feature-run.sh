#!/usr/bin/env bash
# Runs a feature's AI steps through headless Claude Code (D426):
#   --tests: stangent feature tests → stangent-test-writer (multi-turn, writes the acceptance tests in the checkout, under
#            limits) → stangent feature tests-check (→ one retry). Stops there: a developer reads the tests and approves
#            them in their own Claude Code session (/stangent:feature), never this script.
#   --fsd:   stangent feature fsd → stangent-feature-fsd-writer (read-only) → stangent feature fsd-check (→ one retry),
#            which writes the FSD change on the feature's branch for the PM to approve in the pull request.
# Building the feature, slice by slice, is `fix-run.sh --feature <KEY>`, once the tests are approved and sliced.
#
# usage: feature-run.sh (--tests|--fsd) [--max-cost USD|none] [--stop-at-usage PCT] [--estimate] [--model M] [--effort E] [--hint TEXT] <KEY>...
# Caps: the test writer 30 turns and $1 (stangent.yaml fix.testBudget), the FSD writer 10 turns and $1; --max-cost is the
# run's hard stop (cost-guard.sh). Sonnet 5.5 at medium effort unless --model/--effort say otherwise.
# Exit: 0 ok, 1 something refused or failed (the rest went on), 2 no cap chosen, 5 stopped on the cap or a limit.
# env:   STANGENT (default: stangent), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   one line per ticket: <status>\t<key>\t<tests|fsd>
set -euo pipefail

source "$(dirname "$0")/cost-guard.sh"
source "$(dirname "$0")/ai-run.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }

MODE=""
MODEL=""
EFFORT=""
HINT=""
MAXCOST=""
STOPUSAGE=""
ESTIMATE=""
KEYS=()
while [ $# -gt 0 ]; do
  case "$1" in --model|--effort|--hint|--max-cost|--stop-at-usage) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --tests) MODE=tests; shift ;;
    --fsd) MODE=fsd; shift ;;
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    --hint) HINT="$2"; shift 2 ;;
    -*) usage ;;
    *) KEYS+=("$1"); shift ;;
  esac
done
[ -n "$MODE" ] && [ ${#KEYS[@]} -gt 0 ] || usage
MODEL="${MODEL:-claude-sonnet-5-5}"
EFFORT="${EFFORT:-medium}"
export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT

# One call of the step's agent, its input on stdin, its answer as structured output written where the step wants it.
step_call() {
  local step="$1" usage="$2" key="$3" limits out input schema agent transcript tools allowed=()
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  out="$(jq -r '.result.next.output' <<<"$step")"
  agent="$(jq -r '.result.next.agent' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  input="$(cat "$(dirname "$out")/input.md")"
  # The one retry (D60): what code refused and the previous answer go with the input, since the agent reads only stdin.
  if [ "$(jq -r '.result.status // ""' <<<"$step")" = retry ] && [ -f "$(dirname "$out")/feedback.md" ]; then
    input="$input"$'\n\n'"$(cat "$(dirname "$out")/feedback.md")"$'\n\n## Your previous answer\n\n```json\n'"$(cat "$(dirname "$out")/previous-output.json" 2>/dev/null)"$'\n```\n'
  fi
  while IFS= read -r t; do allowed+=("$t"); done < <(jq -r '.allowedTools[]' <<<"$limits")
  tools="Read,Grep,Glob"
  [ "$agent" = stangent-test-writer ] && tools="Read,Grep,Glob,Edit,Write,Bash"
  transcript="$(dirname "$out")/transcript-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  # No user or project settings, no MCP, no auto memory (as every stangent driver); each command starts back in the repo.
  agent_env "$limits" "$(dirname "$out")/agent-env.json"
  agent_prepare "$limits" '{"autoMemoryEnabled":false}'
  printf '%s' "$input" | env ${AGENT_ENV[@]+"${AGENT_ENV[@]}"} CLAUDE_BASH_MAINTAIN_PROJECT_WORKING_DIR=1 $CLAUDE -p \
    --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$tools" --allowedTools "${allowed[@]}" \
    --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
    --setting-sources "" --settings "$AGENT_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
    --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
    --json-schema "$schema" --output-format stream-json --verbose \
    --append-system-prompt "$UNTRUSTED_RULE You are one of stangent's AI steps: the $agent. Your prompt holds your instructions, your inputs, your limits and your output schema, and on a retry what code refused. Return your answer as your structured output." \
    >"$transcript" 2>"$usage.err" || true
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  result_with_rounds "$transcript" "$usage"
  if jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1; then
    jq -c '.structured_output // empty' "$usage" >"$out" || true
  fi
}

stop_if_no_envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\t%s\t%s\tstangent gave no result\n' "$2" "$3"
  exit 255
}

run_feature() {
  local key="$1" step usage action agent check
  if [ "$MODE" = tests ]; then step="$($STANGENT feature tests "$key" ${HINT:+--hint "$HINT"} || true)"; check="tests-check"
  else step="$($STANGENT feature fsd "$key" || true)"; check="fsd-check"; fi
  stop_if_no_envelope "$step" "$key" "$MODE"
  usage="$(mktemp)"
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
  while [ "$action" != none ] && [ "$action" != null ]; do
    agent="$(jq -r '.result.next.agent' <<<"$step")"
    if { [ -z "${AI_ALL_CHECKED:-}" ] && ! ai_settings_all; } || ! ai_settings "$agent"; then
      printf 'error\t%s\t%s\t%s\n' "$key" "$MODE" "$AI_SETTINGS_ERROR"; rm -f "$usage"; exit 255
    fi
    AI_ALL_CHECKED=1
    if ! guard_before_call "$(jq -r '.result.next.limits.maxBudgetUsd' <<<"$step")"; then
      guard_stopped_line "$key" | sed "s/\$/\t$MODE/"; rm -f "$usage" "$usage.raw" "$usage.err"; exit 255
    fi
    step_call "$step" "$usage" "$key"
    if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then
      guard_stopped_line "$key" | sed "s/\$/\t$MODE/"; rm -f "$usage" "$usage.raw" "$usage.err"; exit 255
    fi
    if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
      printf 'error\t%s\t%s\t%s\n' "$key" "$MODE" "$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ' || true)"
      rm -f "$usage" "$usage.raw" "$usage.err"; exit 255
    fi
    stamp_usage "$usage" "$agent" "$([ "$MODE" = tests ] && echo agentic || echo batch)"
    step="$($STANGENT feature "$check" "$key" --usage "$usage" || true)"
    stop_if_no_envelope "$step" "$key" "$MODE"
    action="$(jq -r '.result.next.action // "none"' <<<"$step")"
  done
  rm -f "$usage" "$usage.raw" "$usage.err"
  printf '%s\t%s\t%s\n' "$(jq -r '.result.status // .error.code' <<<"$step")" "$key" "$MODE"
  jq -r '.result.warning // empty | "note: '"$key"': " + .' <<<"$step" >&2 || true
  guard_mark_refused "$step" "$key $MODE"
}

guard_init "$MAXCOST" "$STOPUSAGE" 1 "$TYPED"
guard_estimate "feature $([ "$MODE" = tests ] && echo tests-check || echo fsd-check)" "${#KEYS[@]}"
[ -z "$ESTIMATE" ] || exit 0
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
rc=0
for key in "${KEYS[@]}"; do run_feature "$key" || rc=$?; done
guard_finish "$rc"
