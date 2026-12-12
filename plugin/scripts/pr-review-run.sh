#!/usr/bin/env bash
# Phase 6 (D542 (2), D557, D561, D574): the PR review with its AI steps, through headless Claude Code.
#   stangent pr review --base B --head H [--max-cost C] → the free review; with a cap (the flag, STANGENT_MAX_COST or
#   review.maxCost in stangent.yaml) it also prepares two AI steps on the change from the merge base, split by folder into
#   parts, under the one cap: first stangent-change-explainer (what the change does, before → after, checked by
#   `stangent pr explain-check`), then stangent-risk-reader, a blind second reading of the risks (`stangent pr read-check`),
#   then stangent-risk-prover on the risks the two disagree on (`stangent pr prove-check`, only when they do), then
#   stangent-skill-reviewer against the base's rule files (`stangent pr review-check`).
#   Each agent runs read-only (Read, Grep, Glob) in a throwaway git worktree of the head; one retry per part; the next part
#   while the cap lasts. Then stangent pr review again folds both in (and with --pr N --post posts it all, D555). The logic
#   lives in `stangent pr *`; this only runs the agents. Without a cap the review is the free one, saying neither ran.
#
# usage: pr-review-run.sh --base REF --head REF [--max-cost USD|none] [--pr N --post] [--format json|md] [--stop-at-usage PCT] [--estimate] [--model M] [--effort E]
# --max-cost (T.2): the hard stop, see cost-guard.sh; `stangent pr review` caps each reviewer call at what's left of it too.
# Exit: 0 ok, 1 the review or a check was refused, 5 stopped on the cap or a limit (the review still printed), 125 anything else.
# env:   STANGENT (default: stangent), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   stdout: the final `stangent pr review` output (JSON envelope, or Markdown with --format md);
#        stderr: one line per step: <status>\tpr review\t<summary>
set -euo pipefail

source "$(dirname "$0")/cost-guard.sh"
source "$(dirname "$0")/ai-run.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }

BASE=""
HEAD=""
PR=""
POST=""
FORMAT=json
MODEL=""
EFFORT=""
MAXCOST=""
STOPUSAGE=""
ESTIMATE=""
while [ $# -gt 0 ]; do
  case "$1" in --base|--head|--pr|--format|--model|--effort|--max-cost|--stop-at-usage) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --base) BASE="$2"; shift 2 ;;
    --head) HEAD="$2"; shift 2 ;;
    --pr) PR="$2"; shift 2 ;;
    --post) POST=1; shift ;;
    --format) FORMAT="$2"; shift 2 ;;
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    *) usage ;;
  esac
done
[ -n "$BASE" ] && [ -n "$HEAD" ] || usage
# Posting needs the PR's number, checked before anything is spent (bar 4's retry: `--pr ""` paid, then the final review refused).
if [ -n "$POST" ] || [ -n "$PR" ]; then
  [ -n "$POST" ] && [[ "$PR" =~ ^[1-9][0-9]*$ ]] || { printf 'usage\tpr review\t--post and --pr <number> go together\n' >&2; usage; }
fi
MAXCOST="${MAXCOST:-${STANGENT_MAX_COST:-}}"

export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT
AGENT=""
CHECK=""

stop_if_no_envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\tpr review\tstangent gave no result\n' >&2
  exit 125
}

# The final review: the same change again, so the kept findings fold in; posted only when asked.
final() {
  local args=(pr review --base "$BASE" --head "$HEAD")
  [ -z "$1" ] || args+=(--max-cost "$1")
  [ -z "$PR" ] || args+=(--pr "$PR")
  [ -z "$POST" ] || args+=(--post)
  [ "$FORMAT" = json ] || args+=(--format "$FORMAT")
  local code=0
  $STANGENT "${args[@]}" || code=$?
  return $code
}

# The reviewer searches a throwaway worktree of the PR's head, never the repo folder: no .stangent/ (tickets, runs, results),
# nothing untracked. Rules name the folder as //<absolute path> (D89): the worktree's, from here on. The conversation is kept.
review() {
  local step="$1" usage="$2" out schema input limits root prefix tmp dir transcript commit allowed=() denied=()
  out="$(jq -r '.result.next.output' <<<"$step")"
  schema="$($STANGENT spec schema "$(jq -r '.result.next.schema' <<<"$step")")"
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  commit="$(jq -r '.result.next.commit' <<<"$step")"
  root="$(jq -r '.root' <<<"$limits")"
  prefix="$(git rev-parse --show-prefix)"
  tmp="$(cd "$(mktemp -d)" && pwd -P)"
  if ! git worktree add --detach -q "$tmp/repo" "$commit" 2>"$tmp/error"; then
    printf 'error\tpr review\tno worktree for the reviewer: %s\n' "$(head -c 300 "$tmp/error" | tr '\n' ' ')" >&2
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
  mkdir -p .stangent/pr/transcripts
  transcript="$PWD/.stangent/pr/transcripts/${CHECK%-check}-$(date +%Y%m%d-%H%M%S)-part$(jq -r '.result.next.part' <<<"$step").jsonl"
  rm -f "$out"
  (
    trap 'git worktree remove --force "'"$tmp"'/repo" >/dev/null 2>&1; rm -rf "'"$tmp"'"' EXIT INT TERM
    printf '%s' "$input" | (cd "$dir" && $CLAUDE -p --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" --allowedTools "${allowed[@]}" \
      ${denied[@]+--disallowedTools "${denied[@]}"} --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
      --setting-sources "" --settings "$REVIEW_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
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

system_prompt() {
  case "$AGENT" in
    stangent-change-explainer|stangent-risk-reader) printf '%s' "You are one of stangent's AI steps: the $AGENT. Your prompt holds your instructions, what the code map knows about where the change runs and who calls it, the change with its lines numbered on both sides, and your output schema, and on a retry your previous attempt and what to fix. The repo is your current folder. Return the JSON as your structured output." ;;
    stangent-risk-prover) printf '%s' "You are one of stangent's AI steps: the stangent-risk-prover. Your prompt holds your instructions, the risks to check, what the code map knows about who calls the changed code, the change with its lines numbered on both sides, and your output schema, and on a retry your previous attempt and what to fix. The repo is your current folder. Return the JSON as your structured output." ;;
    *) printf '%s' "You are one of stangent's AI steps: the $AGENT. Your prompt holds your instructions, the repo's rule files, the change with its added lines numbered, and your output schema, and on a retry your previous attempt and what to fix. The repo is your current folder. Return the JSON as your structured output." ;;
  esac
}

# The step's agent and the command that checks its answer (the rules reviewer's is `pr review-check`); the agent's model and
# effort when it changes.
take_step() {
  local agent
  agent="$(jq -r '.result.next.agent' <<<"$step")"
  CHECK="$(jq -r '.result.next.check // "review-check"' <<<"$step")"
  [ "$agent" != "$AGENT" ] || return 0
  AGENT="$agent"
  if ! ai_settings "$AGENT"; then
    printf 'error\tpr review\tsettings\t%s\n' "$AI_SETTINGS_ERROR" >&2
    exit 125
  fi
  export AI_MODEL AI_EFFORT
}

# A call the run stops after still cost money: its cost goes on the run unchecked, so a re-run doesn't think it has the whole
# cap left (fresh check, D557).
record_spent() {
  jq -e '.type == "result"' "$1" >/dev/null 2>&1 || return 0
  stamp_usage "$1" "$AGENT" agentic
  $STANGENT pr "$CHECK" --usage "$1" --record-only >/dev/null 2>&1 || true
}

if ! git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  printf 'error\tpr review\tnot a git repo\n' >&2
  exit 125
fi

# The free review first; with a cap it also prepares the AI steps (or picks up ones under way for the same change).
args=(pr review --base "$BASE" --head "$HEAD")
[ -z "$MAXCOST" ] || args+=(--max-cost "$MAXCOST")
prepare() {
  step="$($STANGENT "${args[@]}" || true)"
  stop_if_no_envelope "$step"
  if jq -e '.ok == false' <<<"$step" >/dev/null 2>&1; then
    printf 'refused\tpr review\t%s\n' "$(jq -r '.error.message // .error.code' <<<"$step")" >&2
    printf '%s\n' "$step"
    exit 1
  fi
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
}
prepare
if [ "$action" != review ]; then
  printf 'free\tpr review\t%s\n' "$(jq -r '[.result.explain.why, .result.standards.why] | map(select(. != null)) | join("; ")' <<<"$step")" >&2
  [ -n "$ESTIMATE" ] && exit 0
  final "$MAXCOST"
  exit $?
fi

# The cap the CLI chose: the flag, or review.maxCost; one for both steps.
CAP="$(jq -r '(.result.explain.cap // .result.standards.cap) | tostring' <<<"$step")"
guard_init "$CAP" "$STOPUSAGE" 1 "$TYPED"
# The explainer's parts again for the second reader and at most again for the check (D574), then the rules check's.
guard_estimate "pr review-check" "$(jq -r '[(.result.explain.parts // 0), (.result.standards.parts // 0), 1] | (3 * .[0] + .[1]) as $n | if $n > 0 then $n else 1 end' <<<"$step")"
[ -z "$ESTIMATE" ] || exit 0
export REVIEW_SETTINGS
REVIEW_SETTINGS="$(guard_read_only_settings '{"autoMemoryEnabled":false}')"

usage="$(mktemp)"
stopped=""
guard_app_before
after=" "
while [ "$action" = review ]; do
  take_step
  own="$(jq -r '.result.next.limits.maxBudgetUsd // empty' <<<"$step")"
  if ! guard_before_call "$own"; then guard_stopped_line "pr review" >&2; stopped=1; break; fi
  review "$step" "$usage"
  if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then record_spent "$usage"; guard_stopped_line "pr review" >&2; stopped=1; break; fi
  if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
    record_spent "$usage"
    why="$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ')"
    printf 'error\tpr review\t%s\n' "${why:-claude exited without a result}" >&2
    rm -f "$usage" "$usage.raw" "$usage.err"
    guard_app_after
    exit 125
  fi
  stamp_usage "$usage" "$AGENT" agentic
  checked="$CHECK"
  step="$($STANGENT pr "$CHECK" --usage "$usage" || true)"
  stop_if_no_envelope "$step"
  printf '%s\tpr %s\t%s\n' "$(jq -r '.result.run // .error.code' <<<"$step")" "${CHECK%-check}" "$(jq -r '.result.summary // .error.message // empty' <<<"$step")" >&2
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
  # A step done (the explanation, the second reading, the check): the review hands out the next, when there is one. Once
  # per step: a step handed out again after its own check is an error.
  if [ "$action" != review ] && [ "$checked" != review-check ] && [[ "$after" != *" $checked "* ]]; then
    after+="$checked "
    prepare
    if [ "$action" = review ] && [[ "$after" == *" $(jq -r '.result.next.check // "review-check"' <<<"$step") "* ]]; then
      printf 'error\tpr review\tthe %s step is still under way after its check\n' "${checked%-check}" >&2
      rm -f "$usage" "$usage.raw" "$usage.err"
      guard_app_after
      exit 125
    fi
  fi
done
guard_app_after
rm -f "$usage" "$usage.raw" "$usage.err"
if [ -n "$stopped" ]; then
  # Stopped mid-run: the review as it stands (the check still under way says so); the same command resumes.
  final "$CAP" || true
  guard_finish 0
fi
code=0
final "$CAP" || code=$?
[ "$code" -eq 0 ] || exit 1
guard_finish 0
