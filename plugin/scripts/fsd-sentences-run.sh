#!/usr/bin/env bash
# FSD sentences checked one by one through headless Claude Code (D802), a section's in one call (D806): for the lines of a
# document that nothing speaks of yet, grouped into calls by `stangent fsd sentences`,
#   stangent fsd sentence <doc> <line>... → stangent-sentence-checker (read-only search of a worktree of HEAD, capped)
#   → stangent fsd sentence-check <doc> <line>... (one retry with the errors, for the lines that failed) — --jobs calls at a time —
#   then stangent fsd sentences-merge <doc> → specs/fsd/<doc>/sentences.json. `stangent fsd rulings <doc>` reads it next.
# The logic lives in `stangent fsd sentence*`; this only runs the agent each step names and hands its result back.
#
# usage: fsd-sentences-run.sh [--max-cost USD|none] [--stop-at-usage PCT] [--estimate] [--jobs N] [--section S] [--line ID]... [--per-call N] [--trial] [--again] [--model M] [--effort E] <doc>...
# Several documents go one after the other, under one cap. --section and --line take one document.
# --line names a line (`stangent fsd sentences <doc>` lists them), also one code wouldn't ask; repeat for several.
# --per-call: how many sentences of one section go in a call at most (default fsd.sentencesPerCall, 10); 1 asks one at a time.
# --trial keeps the answers in .stangent/, beside what is already known of each line; it needs --line or --section, and a
# section's trial asks its lines with a finding too.
# --again asks again although the words, the section and the commit are unchanged.
# The checker runs as the FSD reviewer does (fsd-search.sh), under fsd.sentenceBudget. A conversation is kept under
# .stangent/fsd/<doc>/sentences/transcripts/ (sentences-trial/ for a trial).
# --max-cost (T.2): the hard stop, see cost-guard.sh. A call starts only if all of its own cap is left. What was checked before a
# stop is merged, and the same command goes on from there.
# Exit: 0 ok, 1 a line failed, has no answer ("partial") or was refused (the rest went on), 2 no cap chosen, 5 stopped on the cap or a limit, 125 anything else.
# env:   STANGENT (default: stangent), CLAUDE (default: claude), STANGENT_MAX_COST, STANGENT_STOP_AT_USAGE
# out:   one line per call: <status>\t<doc>\t<line>,<line>...; then <status>\t<doc>\tmerge
set -euo pipefail

source "$(dirname "$0")/cost-guard.sh"
source "$(dirname "$0")/ai-run.sh"
source "$(dirname "$0")/fsd-search.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }

MODEL="" EFFORT="" AGAIN="" TRIAL="" MAXCOST="" STOPUSAGE="" ESTIMATE="" SECTION="" PERCALL=""
JOBS=3
LINES_ASKED=()
DOCS=()
while [ $# -gt 0 ]; do
  case "$1" in --model|--effort|--max-cost|--stop-at-usage|--jobs|--section|--line|--per-call) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --max-cost) MAXCOST="$2"; shift 2 ;;
    --stop-at-usage) STOPUSAGE="$2"; shift 2 ;;
    --estimate) ESTIMATE=1; shift ;;
    --jobs) JOBS="$2"; shift 2 ;;
    --section) SECTION="$2"; shift 2 ;;
    --line) LINES_ASKED+=("$2"); shift 2 ;;
    --per-call) PERCALL="$2"; shift 2 ;;
    --trial) TRIAL=1; shift ;;
    --again) AGAIN=1; shift ;;
    --model) MODEL="$2"; shift 2 ;;
    --effort) EFFORT="$2"; shift 2 ;;
    -*) usage ;;
    *) DOCS+=("$1"); shift ;;
  esac
done
[ ${#DOCS[@]} -ge 1 ] || usage
case "$JOBS" in ''|0|*[!0-9]*) usage ;; esac
if [ ${#DOCS[@]} -gt 1 ] && { [ -n "$SECTION" ] || [ ${#LINES_ASKED[@]} -gt 0 ]; }; then usage; fi
if [ -n "$TRIAL" ] && [ ${#LINES_ASKED[@]} -eq 0 ] && [ -z "$SECTION" ]; then echo "--trial needs --line or --section: name what to try" >&2; exit 2; fi

export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}" MODEL EFFORT AGAIN TRIAL
export AGENT=stangent-sentence-checker

stop_if_no_envelope() {
  jq -e 'type == "object" and has("ok")' <<<"$1" >/dev/null 2>&1 && return 0
  printf 'error\t%s\t%s\tstangent gave no result\n' "$DOC" "$2"
  exit 255
}

# One call to the end: the checker, then `sentence-check`, again on a retry.
run_sentence() {
  # $2 is the call's lines, joined by commas: no id holds one.
  local line="$2" step usage action own why kept ids
  IFS=, read -r -a ids <<<"$2"
  export DOC="$1"
  step="$($STANGENT fsd sentence "$DOC" "${ids[@]}" ${TRIAL:+--trial} ${AGAIN:+--again} || true)"
  stop_if_no_envelope "$step" "$line"
  kept=".stangent/fsd/$DOC/sentences${TRIAL:+-trial}/transcripts/${ids[0]}$([ ${#ids[@]} -eq 1 ] || printf -- "+%s" $((${#ids[@]} - 1)))"
  usage="$(mktemp)"
  action="$(jq -r '.result.next.action // "none"' <<<"$step")"
  while [ "$action" != "none" ]; do
    own="$(jq -r '.result.next.limits.maxBudgetUsd // empty' <<<"$step")"
    if ! guard_before_call "$own"; then
      guard_stopped_line "$DOC" | sed "s/\$/\t$line/"
      rm -f "$usage" "$usage.raw" "$usage.err"
      exit 255
    fi
    fsd_search "$step" "$usage" "$line" "$kept"
    if ! guard_after_call "$usage.raw" "$usage" "$usage.err"; then
      guard_stopped_line "$DOC" | sed "s/\$/\t$line/"
      rm -f "$usage" "$usage.raw" "$usage.err"
      exit 255
    fi
    # Claude Code itself failed (an outage, no login): nothing is recorded and the next run asks again. A checker that hit
    # its own turn or dollar cap goes on to `sentence-check`.
    if ! jq -e '.type == "result" and ((.is_error | not) or ((.subtype // "") | test("max_turns|budget")))' "$usage" >/dev/null 2>&1; then
      why="$(jq -r '.result // .error // empty' "$usage" 2>/dev/null | head -c 200 | tr '\n' ' ')"
      printf 'error\t%s\t%s\t%s\n' "$DOC" "$line" "${why:-claude exited without a result}"
      rm -f "$usage" "$usage.raw" "$usage.err"
      exit 255
    fi
    stamp_usage "$usage" "$AGENT" agentic
    step="$($STANGENT fsd sentence-check "$DOC" "${ids[@]}" ${TRIAL:+--trial} --usage "$usage" || true)"
    stop_if_no_envelope "$step" "$line"
    action="$(jq -r '.result.next.action // "none"' <<<"$step")"
  done
  rm -f "$usage" "$usage.raw" "$usage.err"
  printf '%s\t%s\t%s\n' "$(jq -r '.result.status // .error.code' <<<"$step")" "$DOC" "$line"
  guard_mark_refused "$step" "$DOC $line"
  # Some of the call's lines have no answer: said, and the run doesn't end as if all were done. They are asked again next time.
  if [ "$(jq -r '.result.status // empty' <<<"$step")" = partial ]; then
    jq -r '.result.errors[]?' <<<"$step" | head -n 10 >&2
    guard_mark_refused '{"ok":false}' "$DOC $line: some sentences have no answer"
  fi
}
export -f run_sentence stop_if_no_envelope
export -f guard_before_call guard_after_call guard_stop guard_stopped_line guard_lock guard_unlock guard_mark_refused stamp_usage claude_version

# Worktrees an interrupted run left behind (their folders are gone): forget them.
git worktree prune 2>/dev/null || true

# What to ask, before any cost: the lines named, or every line nothing speaks of yet, as code groups them into calls.
NAMED=()
for l in ${LINES_ASKED[@]+"${LINES_ASKED[@]}"}; do NAMED+=(--line "$l"); done
WORK="$(mktemp)"
for d in "${DOCS[@]}"; do
  listed="$($STANGENT fsd sentences "$d" ${SECTION:+--section "$SECTION"} ${NAMED[@]+"${NAMED[@]}"} ${PERCALL:+--per-call "$PERCALL"} ${TRIAL:+--trial} ${AGAIN:+--again} || true)"
  if ! jq -e '.ok' <<<"$listed" >/dev/null 2>&1; then
    printf 'error\t%s\tsentences\t%s\n' "$d" "$(jq -r '.error.message // "no result"' <<<"$listed" 2>/dev/null | head -c 300)" >&2
    rm -f "$WORK"; exit 1
  fi
  jq -r --arg d "$d" '.result.calls[] | [$d, join(",")] | @tsv' <<<"$listed" >>"$WORK"
done
COUNT="$(wc -l <"$WORK" | tr -d ' ')"
printf 'to ask: %s sentence(s) in %s call(s)\n' "$(cut -f2 "$WORK" | tr ',' '\n' | grep -c . || true)" "$COUNT" >&2

guard_init "$MAXCOST" "$STOPUSAGE" "$JOBS" "$TYPED"
guard_estimate "fsd sentence-check" "$COUNT"
if [ -n "$ESTIMATE" ]; then rm -f "$WORK"; exit 0; fi
[ ! -f "$STANGENT_COST_DIR/stopped" ] || guard_finish 0
rc=0
if [ "$COUNT" -gt 0 ]; then
  # The model and effort (D161): none pinned for the checker is a stop, never a default.
  if ! ai_settings "$AGENT"; then
    printf 'error\t%s\tsettings\t%s\n' "${DOCS[0]}" "$AI_SETTINGS_ERROR"
    exit 125
  fi
  export AI_MODEL AI_EFFORT REVIEW_SETTINGS
  REVIEW_SETTINGS="$(guard_read_only_settings '{"autoMemoryEnabled":false}')"
  guard_app_before
  xargs -n 2 -P "$JOBS" bash -c 'run_sentence "$1" "$2"' _ <"$WORK" || rc=$?
  guard_app_after
fi
rm -f "$WORK"
# What was checked is kept, also when the cap stopped the rest. A trial is never merged.
if [ -z "$TRIAL" ]; then
  for d in "${DOCS[@]}"; do
    out="$($STANGENT fsd sentences-merge "$d" || true)"
    printf '%s\t%s\tmerge\n' "$(jq -r 'if .ok then "merged" else .error.code end' <<<"$out")" "$d"
    guard_mark_refused "$out" "$d merge"
  done
fi
guard_finish "$rc"
