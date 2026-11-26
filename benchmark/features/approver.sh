#!/usr/bin/env bash
# D426 (5)'s approver stand-in (benchmark/features/plan.md, "The run" step 2), run in a sealed checkout. A fresh Sonnet
# agent gets the ticket and Stangent's acceptance tests (what `/stangent:feature` shows a developer, and the tests' code
# as written), never the key, and answers keep or change per test, plus anything the ticket asks for that no test shows.
# Code checks the answer (every test and guard answered once, D477; a change says what). Then:
#   all kept       stangent feature approve
#   questions      (D453, the ticket too thin to test) answerer.sh (D471): the questions "posted" into this run's copy
#                  of the ticket, a simulated developer who knows the real commit replies there, the pull reads it back;
#                  then the test writer again with no hint (the answers come from the ticket), then the walk below.
#                  Biased toward the key: the answerer's summary says so and score.py counts these features apart
#   any change     the test writer again with the changes as its hint (feature-run.sh --tests --hint, its own cap and
#                  retry), then stangent feature approve with no second look: one round of changes at most
# Benchmark only: the product's approval is a developer's (D18, D426 (1)); this answer counts toward no bar of its own.
#
# usage: approver.sh [--max-cost USD|none] <KEY>
# The stand-in's call: no tools, `--max-turns 3`, $APPROVER_USD (default 0.3); one retry when code refuses its answer.
# Exit: 0 approved, 1 refused (the stand-in's answer twice, the tests written again, or the approval), 2 no cap chosen,
#       5 stopped on the cap or a limit.
# env:   STANGENT (default stangent), CLAUDE (default claude), PLUGIN_DIR (default this repo's plugin), STANGENT_MAX_COST,
#        STANGENT_COST_DIR (a ledger shared with the caller), APPROVER_MODEL (claude-sonnet-5-5), APPROVER_EFFORT (medium)
# out:   .stangent/tickets/<KEY>/approver/ (input.md, answer.json, summary.json, transcripts, the writer's rerun output
#        tests-again.txt / tests-from-answers.txt and .err.txt); one line (a refused rewrite names why, D475):
#        <approved|refused|stopped>\t<KEY>\t<what>
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
PLUGIN_DIR="${PLUGIN_DIR:-$(cd "$HERE/../../plugin" && pwd)}"
source "$PLUGIN_DIR/scripts/cost-guard.sh"
TYPED="$(printf '%q ' "$0" "$@")"

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }
MAXCOST=""
KEY=""
while [ $# -gt 0 ]; do
  case "$1" in
    --max-cost) [ $# -ge 2 ] || usage; MAXCOST="$2"; shift 2 ;;
    -*) usage ;;
    *) [ -z "$KEY" ] || usage; KEY="$1"; shift ;;
  esac
done
[ -n "$KEY" ] || usage
export STANGENT="${STANGENT:-stangent}" CLAUDE="${CLAUDE:-claude}"
MODEL="${APPROVER_MODEL:-claude-sonnet-5-5}"
EFFORT="${APPROVER_EFFORT:-medium}"
CAP_USD="${APPROVER_USD:-0.3}"
WHO="approver stand-in (benchmark/features, D426 (5))"

TDIR=".stangent/tickets/$KEY"
REC="$TDIR/acceptance-tests.json"
OUT="$TDIR/approver"
mkdir -p "$OUT"
line() { printf '%s\t%s\t%s\n' "$1" "$KEY" "$2"; }

[ -f "$REC" ] || { line refused "no acceptance tests: run feature-run.sh --tests first"; exit 1; }
if [ "$(jq -r .status "$REC")" = approved ]; then line approved "already approved"; exit 0; fi
case "$(jq -r .status "$REC")" in written|questions) ;; *) line refused "the acceptance tests aren't written and checked ($(jq -r .status "$REC"))"; exit 1 ;; esac

guard_init "$MAXCOST" "" 1 "$TYPED"
# The test writer's second run, if any, shares this cap and ledger.
[ -z "$COST_CAP" ] || export STANGENT_MAX_COST="$COST_CAP"

# The test writer again (feature-run.sh --tests): its output kept in $OUT/<name>.txt and .err.txt (D475: only its last
# line was kept, so a refused rewrite's reason was lost); prints its status. why_failed: the reason code recorded when
# that run's step failed (.stangent/tickets/state-history.jsonl, the lines this run added), or nothing.
HIST=".stangent/tickets/state-history.jsonl"
# Before each write_again, in this shell (write_again runs in a command substitution): where this run's lines start.
mark_history() { HIST_LINES="$( [ -f "$HIST" ] && wc -l <"$HIST" | tr -d ' ' || echo 0)"; }
write_again() {   # <name> [feature-run.sh args...]
  local name="$1"; shift
  "$PLUGIN_DIR/scripts/feature-run.sh" --tests "$@" "$KEY" 2> >(tee "$OUT/$name.err.txt" >&2) | tee "$OUT/$name.txt" | tail -n 1 | cut -f1
}
why_failed() {
  [ -f "$HIST" ] || return 0
  tail -n +"$((HIST_LINES + 1))" "$HIST" | jq -r --arg id "$KEY/tests" 'select(.id == $id and .to == "failed") | .reason' 2>/dev/null | tail -n 1
}
because() { local r; r="$(why_failed)"; [ -z "$r" ] || printf ': %s' "$r"; }

# D453, D471: questions instead of tests (the ticket too thin to test). The product posts them to the ticket and a person
# answers there; here answerer.sh posts them into this run's copy of the ticket and a simulated developer who knows the
# developers' commit replies (biased toward the key); the pull reads the replies back, and the tests are written once
# from them, with no hint. Then the walk below.
if [ "$(jq -r .status "$REC")" = questions ]; then
  # Once only: the writer answered with questions again after the simulated answers, and a rerun would pay again.
  if [ -f "$OUT/answers.md" ]; then line refused "the test writer asked again after the simulated answers"; guard_mark_refused '{"ok":false}' "$KEY approver"; guard_finish 0; fi
  answered="$("$HERE/answerer.sh" "$KEY" | tail -n 1)" || true
  if [ -f "$STANGENT_COST_DIR/stopped" ]; then guard_stopped_line "$KEY" | sed 's/$/\tanswers/'; guard_finish 0; fi
  if [ "$(cut -f1 <<<"$answered")" != answered ]; then
    line refused "the simulated answers: $(cut -f3- <<<"$answered")"; guard_mark_refused '{"ok":false}' "$KEY approver"; guard_finish 0
  fi
  { printf 'Simulated answers (D471: the answerer knew the developers'"'"' commit, biased toward the key), posted as a reply on the ticket:\n\n'
    cat "$TDIR/answerer/reply.md"; } >"$OUT/answers.md"
  mark_history; status="$(write_again tests-from-answers)" || true
  if [ -f "$STANGENT_COST_DIR/stopped" ]; then guard_stopped_line "$KEY" | sed 's/$/\tanswers/'; guard_finish 0; fi
  if [ "$status" != recorded ] || [ "$(jq -r .status "$REC")" != written ]; then
    line refused "the tests written from the simulated answers: $status ($(jq -r .status "$REC"))$(because)"; guard_mark_refused '{"ok":false}' "$KEY approver"; guard_finish 0
  fi
fi

# The input: the instructions, the ticket, the tests as `/stangent:feature` shows them, and their code as written.
input() {
  cat "$HERE/prompts/approver.md"
  printf '\n# The ticket: %s\n\n## Summary\n\n````text\n%s\n````\n\n## Description\n\n````text\n%s\n````\n\n' "$KEY" \
    "$(jq -r '.ticket.summary // ""' "$TDIR/ticket.json")" "$(jq -r '.description // ""' "$TDIR/ticket.json")"
  # D471: the ticket's comments, the questions and their answers among them, as a developer reads the ticket.
  if [ "$(jq '.comments // [] | length' "$TDIR/ticket.json")" -gt 0 ]; then
    printf '## Comments\n\n'
    jq -r '.comments[] | "### \(.author // "someone") (comment \(.id))\n\n````text\n\(.text // "")\n````\n"' "$TDIR/ticket.json"
  fi
  printf '# The acceptance tests\n\n'
  $STANGENT feature show "$KEY" --format md
  printf '\n# Their code, as the test writer wrote it\n\n````diff\n'
  jq -r '[.tests[].testFile, (.guards // [])[].testFile] | unique[]' "$REC" | while IFS= read -r f; do
    if git ls-files --error-unmatch -- "$f" >/dev/null 2>&1; then git diff HEAD -- "$f"
    else git diff --no-index -- /dev/null "$f" || true; fi
  done
  printf '````\n'
}

# Code's check of the answer: every test once, each change says what. Prints what's wrong, nothing when it's fine.
problems() {
  [ -s "$1" ] || { echo "no structured answer came back"; return 0; }
  jq -r --slurpfile rec "$REC" '
    ([$rec[0].tests[].n, ($rec[0].guards // [])[].n] | sort) as $want
    | ([.tests[]?.n] | sort) as $got
    | (if $got != $want then "answer each test once by its number: \($want | map(tostring) | join(", ")); you answered \($got | map(tostring) | join(", "))" else empty end),
      (.tests[]? | select(.verdict == "change" and ((.change // "") | gsub("\\s"; "") | length) == 0) | "test \(.n): a change must say what should change")
  ' "$1" 2>/dev/null || echo "the answer isn't the schema's JSON"
}

call() {   # <input file> <try n>
  local raw="$OUT/transcript-$2.json" usage="$OUT/result-$2.json"
  if ! guard_before_call "$CAP_USD"; then guard_stopped_line "$KEY" | sed 's/$/\tapprover/'; guard_finish 0; fi
  $CLAUDE -p --model "$MODEL" --effort "$EFFORT" --tools "" \
    --setting-sources "" --settings '{"autoMemoryEnabled":false}' --strict-mcp-config --disable-slash-commands --no-session-persistence \
    --max-turns 3 --max-budget-usd "$CAP_USD" --json-schema "$(cat "$HERE/prompts/approver.schema.json")" --output-format json \
    <"$1" >"$raw" 2>"$OUT/stderr-$2.txt" || true
  jq -c 'if type == "array" then (map(select(.type == "result")) | last) else . end' "$raw" >"$usage" 2>/dev/null || : >"$usage"
  if ! guard_after_call "$raw" "$usage" "$OUT/stderr-$2.txt"; then guard_stopped_line "$KEY" | sed 's/$/\tapprover/'; guard_finish 0; fi
  # D456: a change written under `why` with `change` left empty (D450's re-run: S5, S6, S7, twice each) is taken from `why`.
  jq -c '.structured_output // empty | if type == "object" then .tests |= ((. // []) | map(if .verdict == "change" and ((.change // "") | gsub("\\s"; "") | length) == 0 then .change = .why else . end)) else . end' \
    "$usage" >"$OUT/answer-$2.json" 2>/dev/null || : >"$OUT/answer-$2.json"
}

if [ ! -s "$OUT/answer.json" ]; then
  input >"$OUT/input.md"
  call "$OUT/input.md" 1
  wrong="$(problems "$OUT/answer-1.json")"
  if [ -n "$wrong" ]; then
    # The one retry (D60): what code refused goes with the input, since the stand-in reads only its prompt.
    { cat "$OUT/input.md"; printf '\n# Code refused your previous answer\n\n%s\n\nYour previous answer:\n\n```json\n%s\n```\n' "$wrong" "$(cat "$OUT/answer-1.json")"; } >"$OUT/input-2.md"
    call "$OUT/input-2.md" 2
    wrong="$(problems "$OUT/answer-2.json")"
    if [ -n "$wrong" ]; then line refused "the stand-in's answer, twice: $(head -n 1 <<<"$wrong")"; guard_mark_refused '{"ok":false}' "$KEY approver"; guard_finish 0; fi
    cp "$OUT/answer-2.json" "$OUT/answer.json"
  else
    cp "$OUT/answer-1.json" "$OUT/answer.json"
  fi
fi

kept="$(jq '[.tests[] | select(.verdict == "keep")] | length' "$OUT/answer.json")"
changed="$(jq '[.tests[] | select(.verdict == "change")] | length' "$OUT/answer.json")"
missing="$(jq '.missing | length' "$OUT/answer.json")"
cost="$(cat "$OUT"/result-*.json 2>/dev/null | jq -s '[.[] | .total_cost_usd // 0] | add // 0')"
rewritten=false
if [ $((changed + missing)) -gt 0 ] && [ ! -f "$OUT/rewritten" ]; then
  hint="$(jq -r --slurpfile rec "$REC" '
    ($rec[0].tests + ($rec[0].guards // []) | map({key: (.n | tostring), value: .testName}) | from_entries) as $names
    | "The developer asked for these changes to the acceptance tests:",
      (.tests[] | select(.verdict == "change") | "- Test \(.n) (`\($names[.n | tostring])`): \(.change)"),
      (.missing[] | "- No test shows this yet: \(.)")' "$OUT/answer.json")"
  printf '%s\n' "$hint" >"$OUT/hint.md"
  mark_history; status="$(write_again tests-again --hint "$hint")" || true
  if [ -f "$STANGENT_COST_DIR/stopped" ]; then guard_stopped_line "$KEY" | sed 's/$/\ttests again/'; guard_finish 0; fi
  echo "$status" >"$OUT/rewritten"
  if [ "$status" != recorded ]; then line refused "the tests written again with the stand-in's changes: $status$(because)"; guard_mark_refused '{"ok":false}' "$KEY approver"; guard_finish 0; fi
  rewritten=true
elif [ -f "$OUT/rewritten" ]; then
  rewritten=true
fi

# No second look: the approval is code's, under the stand-in's name, once its one round of changes is in.
out="$(GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0=user.name GIT_CONFIG_VALUE_0="$WHO" $STANGENT feature approve "$KEY" || true)"
jq -n --argjson kept "$kept" --argjson changed "$changed" --argjson missing "$missing" --argjson rewritten "$rewritten" \
  --argjson cost "${cost:-0}" --arg model "$MODEL" --arg effort "$EFFORT" \
  '{kept: $kept, changed: $changed, missing: $missing, rewritten: $rewritten, costUsd: $cost, model: $model, effort: $effort}' >"$OUT/summary.json"
if ! jq -e '.ok == true' <<<"$out" >/dev/null 2>&1; then
  line refused "stangent feature approve: $(jq -r '.error.message // "no result"' <<<"$out" 2>/dev/null || echo 'no result')"
  guard_mark_refused '{"ok":false}' "$KEY approve"
  guard_finish 0
fi
line approved "$kept kept, $changed changed, $missing missing$([ "$rewritten" = true ] && echo ', written again once' || true)"
guard_finish 0
