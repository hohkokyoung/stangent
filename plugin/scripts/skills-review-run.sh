#!/usr/bin/env bash
# D442, D443: a change checked against the repo's own committed rules, through headless Claude Code.
#   stangent skills review --diff <file> --max-cost <cap> → code gathers the rule files (standing files, every skill's
#   SKILL.md, DESIGN.md) and the change, its added lines numbered; stangent-skill-reviewer (Read, Grep, Glob only, in a
#   throwaway git worktree of HEAD: no .stangent/, nothing untracked, so the change must be committed) reports each added
#   line that breaks a rule → stangent skills review-check (one retry; then the findings whose rule quote and line check
#   out go to .stangent/skills/review/findings.json). The logic lives in `stangent skills review*`; this only runs the agent.
#
# usage: skills-review-run.sh --diff FILE [--max-cost USD|none] [--stop-at-usage PCT] [--estimate] [--model M] [--effort E]
# --max-cost (T.2): the hard stop, see cost-guard.sh; `stangent skills review` caps the reviewer's calls at it too.
# Exit: 0 ok, 1 the review or its check was refused, 2 no cap chosen, 5 stopped on the cap or a limit, 125 anything else.
# env:   STANGENT (default: stangent), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   one line: <status>\treview\t<summary>
set -euo pipefail

source "$(dirname "$0")/cost-guard.sh"
source "$(dirname "$0")/ai-run.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }

DIFF=""
MODEL=""
EFFORT=""
MAXCOST=""
STOPUSAGE=""
ESTIMATE=""
while [ $# -gt 0 ]; do
  case "$1" in --diff|--model|--effort|--max-cost|--stop-at-usage) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --diff) DIFF="$2"; shift 2 ;;
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    *) usage ;;
  esac
done
[ -n "$DIFF" ] || usage
if [ ! -f "$DIFF" ]; then printf 'error\treview\tno diff at %s\n' "$DIFF"; exit 125; fi

export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT
AGENT=stangent-skill-reviewer

stop_if_no_envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\treview\tstangent gave no result\n'
  exit 125
}

# The reviewer searches a throwaway worktree of HEAD, never the repo folder: no .stangent/ (tickets, runs, results), nothing
# untracked. Rules name the folder as //<absolute path> (D89): the worktree's, from here on. The conversation is kept.
review() {
  local step="$1" usage="$2" out schema input limits root prefix tmp dir transcript allowed=() denied=()
  out="$(jq -r '.result.next.output' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  root="$(jq -r '.root' <<<"$limits")"
  prefix="$(git rev-parse --show-prefix)"
  tmp="$(cd "$(mktemp -d)" && pwd -P)"
  if ! git worktree add --detach -q "$tmp/repo" HEAD 2>"$tmp/error"; then
    printf 'error\treview\tno worktree for the reviewer: %s\n' "$(head -c 300 "$tmp/error" | tr '\n' ' ')" >&2
    rm -rf "$tmp"; : >"$usage"; return 0
  fi
  dir="$tmp/repo/${prefix%/}"; dir="${dir%/}"
  limits="$(jq -c --arg root "$root" --arg wt "/$dir" 'walk(if type == "string" then (if startswith("Read(" + $root) then "Read(" + $wt + ltrimstr("Read(" + $root) else . end) else . end)' <<<"$limits")"
  while IFS= read -r f; do allowed+=("$f"); done < <(jq -r '.allowedTools[]' <<<"$limits")
  while IFS= read -r f; do denied+=("$f"); done < <(jq -r '.disallowedTools[]?' <<<"$limits")
  input=""
  while IFS=$'\t' read -r label f; do
    input+="# $label"$'\n\n'"$(cat "$f")"$'\n\n'
  done < <(jq -r '.result.next.prompt' <<<"$step" | grep -E ': \.stangent/' | grep -v '^Write' | sed -E 's/^(.*): (\.stangent\/.*)$/\1\t\2/')
  mkdir -p .stangent/skills/transcripts
  transcript="$PWD/.stangent/skills/transcripts/review-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  (
    trap 'git worktree remove --force "'"$tmp"'/repo" >/dev/null 2>&1; rm -rf "'"$tmp"'"' EXIT INT TERM
    printf '%s' "$input" | (cd "$dir" && $CLAUDE -p --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" --allowedTools "${allowed[@]}" \
      ${denied[@]+--disallowedTools "${denied[@]}"} --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
      --setting-sources "" --settings "$REVIEW_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
      --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
      --json-schema "$schema" --output-format stream-json --verbose \
      --append-system-prompt "$UNTRUSTED_RULE You are one of stangent's AI steps: the stangent-skill-reviewer. Your prompt holds your instructions, the repo's rule files, the change with its added lines numbered, and your output schema, and on a retry your previous attempt and what to fix. The repo is your current folder. Return the JSON as your structured output.") \
      >"$transcript" 2>"$usage.err" || true
  )
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  result_with_rounds "$transcript" "$usage"
  if jq -e '.type == "result" and (.is_error | not)' "$usage" >/dev/null 2>&1; then
    jq -c '.structured_output // empty' "$usage" >"$out" || true
  fi
}

guard_init "$MAXCOST" "$STOPUSAGE" 1 "$TYPED"
guard_estimate "skills review-check" 1
[ -z "$ESTIMATE" ] || exit 0
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
if [ -z "$COST_CAP" ]; then
  guard_stop no_cap "an AI checks the change against the repo's rules, which costs money, and no cap was chosen. Pass --max-cost <dollars> (or STANGENT_MAX_COST), or --max-cost none."
  guard_finish 0
fi
if ! git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  printf 'error\treview\tnot a git repo: the reviewer reads a worktree of HEAD, where the change must be committed\n'
  exit 125
fi
if ! ai_settings "$AGENT"; then
  printf 'error\treview\tsettings\t%s\n' "$AI_SETTINGS_ERROR"
  exit 125
fi
export AI_MODEL AI_EFFORT REVIEW_SETTINGS
REVIEW_SETTINGS="$(guard_read_only_settings '{"autoMemoryEnabled":false}')"

step="$($STANGENT skills review --diff "$DIFF" --max-cost "$COST_CAP" || true)"
stop_if_no_envelope "$step"
guard_mark_refused "$step" "skills review"
usage="$(mktemp)"
action="$(jq -r '.result.next.action // "none"' <<<"$step" 2>/dev/null || echo none)"
guard_app_before
while [ "$action" = review ]; do
  own="$(jq -r '.result.next.limits.maxBudgetUsd // empty' <<<"$step")"
  if ! guard_before_call "$own"; then guard_stopped_line review; break; fi
  review "$step" "$usage"
  if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then guard_stopped_line review; break; fi
  if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
    why="$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ')"
    printf 'error\treview\t%s\n' "${why:-claude exited without a result}"
    rm -f "$usage" "$usage.raw" "$usage.err"
    guard_app_after
    exit 125
  fi
  stamp_usage "$usage" "$AGENT" agentic
  step="$($STANGENT skills review-check --usage "$usage" || true)"
  stop_if_no_envelope "$step"
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
done
guard_app_after
rm -f "$usage" "$usage.raw" "$usage.err"
printf '%s\treview\t%s\n' "$(jq -r 'if .ok then .result.run // "reviewed" else .error.code end' <<<"$step")" "$(jq -r '.result.summary // empty' <<<"$step")"
guard_mark_refused "$step" "skills review-check"
guard_finish 0
