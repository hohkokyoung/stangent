#!/usr/bin/env bash
# D471's simulated answerer, run in a sealed checkout when the test writer asked questions (D453) instead of writing
# tests. The product posts the questions to the Jira ticket and a developer or PM answers in its comments; here the
# questions draft code wrote is "posted" into this run's own copy of the replayed ticket (never real Jira, never the
# committed fixture), a fresh Sonnet agent answers it as the developer would, and its reply goes in as the next comment.
# Then `stangent ticket pull` reads the answers back from that copy, as it would from Jira.
#
# The answerer sees the ticket, the questions with their proposals, and the developers' real commit: its message and its
# code change, with the key's test paths left out (setup.sh's own pathspec), so never the sealed test diff, the key's
# test names or the logs. It knows what was built: its answers are biased toward the key, and every result says so
# (summary.json `simulated: true`; score.py counts these features apart, D471 (4)).
#
# Code checks the answer: every question answered once by its number; each answer 1 to 400 characters; no code block;
# no whole line (25 characters or more) copied from the change. One retry with what code refused.
#
# usage: answerer.sh [--max-cost USD|none] <KEY>
# Exit: 0 answered, 1 refused (the answer twice, or the pull didn't read it as answered), 2 no cap chosen, 5 stopped.
# env:   STANGENT (default stangent), CLAUDE (default claude), PLUGIN_DIR, STANGENT_MAX_COST, STANGENT_COST_DIR,
#        ANSWERER_MODEL (claude-sonnet-5-5), ANSWERER_EFFORT (medium), ANSWERER_USD (0.3), FEATURES_MANIFEST
#        (default sealed/manifest.json beside this script: read for the commit and app only), SONARR_CLONE, KAVITA_CLONE
#        ANSWERER_PRIVATE (default ~/Projects/stangent-bench/features-answerer): where the commit's change, the input and the
#        transcripts go, outside this repo and every checkout, since the change is the feature's own fix and the fixers
#        work in this checkout
# out:   .stangent/tickets/<KEY>/answerer/ (answer.json, reply.md, summary.json, replay/: nothing of the commit's);
#        <ANSWERER_PRIVATE>/<KEY>/ (change.diff, input.md, transcripts); one line: <answered|refused|stopped>\t<KEY>\t<what>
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
MODEL="${ANSWERER_MODEL:-claude-sonnet-5-5}"
EFFORT="${ANSWERER_EFFORT:-medium}"
CAP_USD="${ANSWERER_USD:-0.3}"
MANIFEST="${FEATURES_MANIFEST:-$HERE/sealed/manifest.json}"
SONARR_CLONE="${SONARR_CLONE:-$HOME/Projects/stangent-bench/sonarr}"
KAVITA_CLONE="${KAVITA_CLONE:-$HOME/Projects/stangent-bench/kavita-history}"
WHO="Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key)"
POSTER="approver stand-in (benchmark/features, D471)"

TDIR=".stangent/tickets/$KEY"
REC="$TDIR/acceptance-tests.json"
OUT="$TDIR/answerer"
PRIV="${ANSWERER_PRIVATE:-$HOME/Projects/stangent-bench/features-answerer}/$KEY"
mkdir -p "$OUT" "$PRIV"
PRIV="$(cd "$PRIV" && pwd -P)"
line() { printf '%s\t%s\t%s\n' "$1" "$KEY" "$2"; }
case "$PRIV/" in "$(pwd -P)/"*|"$(cd "$HERE/../.." && pwd -P)/"*) line refused "ANSWERER_PRIVATE must be outside this checkout and this repo: the commit's change is the feature's fix"; exit 1 ;; esac
# A run killed during the pull left stangent.yaml pointing at the copy: put the saved one back before reading it.
[ ! -f "$OUT/stangent.yaml.saved" ] || mv "$OUT/stangent.yaml.saved" stangent.yaml
# Once only: an answer code refused twice isn't paid for again.
[ ! -f "$OUT/refused" ] || { line refused "the answerer's answer was refused before ($(cat "$OUT/refused")): not asked again"; exit 1; }

[ -f "$REC" ] && [ "$(jq -r .status "$REC")" = questions ] || { line refused "the test writer has no open questions on $KEY"; exit 1; }
DRAFT=""
for t in internal client; do [ -f "$TDIR/drafts/feature-$t.json" ] && DRAFT="$TDIR/drafts/feature-$t.json" && break; done
[ -n "$DRAFT" ] || { line refused "no questions draft (drafts/feature-*.json): the test writer's questions weren't written as a comment"; exit 1; }
REPLAY="$(sed -n "s/^  replay: '\(.*\)'\$/\1/p" stangent.yaml)"
[ -n "$REPLAY" ] && [ -f "$REPLAY/$KEY/raw/getJiraIssue.json" ] || { line refused "stangent.yaml has no replay folder holding $KEY"; exit 1; }

# The developers' commit, as the manifest names it, from the full-history clone; the key's test paths left out.
read -r COMMIT APP < <(jq -r --arg k "$KEY" 'to_entries[] | select(.value.key == $k) | "\(.value.commit) \(.value.app)"' "$MANIFEST" | head -n 1) || true
[ -n "${COMMIT:-}" ] || { line refused "$KEY isn't in $MANIFEST"; exit 1; }
case "$APP" in sonarr) CLONE="$SONARR_CLONE"; TESTS=':(exclude,glob)src/*Test*/**' ;; kavita) CLONE="$KAVITA_CLONE"; TESTS=':(exclude,glob)API.Tests/**' ;; *) line refused "unknown app $APP"; exit 1 ;; esac
change() { git -C "$CLONE" show --no-color --format='%B' "$COMMIT" -- . "$TESTS"; }
change >"$PRIV/change.diff" || { line refused "commit $COMMIT isn't in $CLONE"; exit 1; }

guard_init "$MAXCOST" "" 1 "$TYPED"

input() {
  cat "$HERE/prompts/answerer.md"
  printf '\n# The ticket: %s\n\n## Summary\n\n````text\n%s\n````\n\n## Description\n\n````text\n%s\n````\n\n' "$KEY" \
    "$(jq -r '.ticket.summary // ""' "$TDIR/ticket.json")" "$(jq -r '.description // ""' "$TDIR/ticket.json")"
  printf '# The questions\n\n'
  jq -r '.questions[] | "\(.n). \(.question)\n   - Proposed: \(.proposed)\n   - About: \"\(.quote)\""' "$REC"
  printf '\n# The developers'"'"' commit: its message, then its code change (test files left out)\n\n````diff\n'
  head -c 60000 "$PRIV/change.diff"
  [ "$(wc -c <"$PRIV/change.diff")" -le 60000 ] || printf '\n… (the change is cut here, at 60000 characters)\n'
  printf '````\n'
}

# Code's check: every question once, plain words, nothing copied from the change. Prints what's wrong, nothing when fine.
problems() {
  python3 -I - "$1" "$REC" "$PRIV/change.diff" <<'PY'
import json, sys
try:
    answer = json.load(open(sys.argv[1]))
except Exception:
    print("no structured answer came back, or it isn't the schema's JSON"); sys.exit(0)
if not isinstance(answer, dict) or not isinstance(answer.get("answers"), list) or not all(isinstance(a, dict) for a in answer["answers"]):
    print("the answer isn't the schema's JSON: an object with a list of answers, each with n and answer"); sys.exit(0)
want = sorted(q["n"] for q in json.load(open(sys.argv[2]))["questions"])
got = sorted(a.get("n") if isinstance(a.get("n"), int) else -1 for a in answer.get("answers", []))
if got != want:
    print(f"answer each question once by its number: {', '.join(map(str, want))}; you answered {', '.join(map(str, got)) or 'none'}")
lines = set()
for l in open(sys.argv[3], errors="replace").read().splitlines():
    if l[:1] in "+-" and not l.startswith(("+++", "---")):
        t = " ".join(l[1:].split())
        if len(t) >= 25: lines.add(t)
for a in answer.get("answers", []):
    words = " ".join(str(a.get("answer", "")).split())
    if not words: print(f"answer {a.get('n')}: it is empty")
    elif len(words) > 400: print(f"answer {a.get('n')}: {len(words)} characters; keep it to 400")
    if "```" in str(a.get("answer", "")): print(f"answer {a.get('n')}: no code block: say what should happen in plain words")
    copied = next((l for l in lines if l in words), None)
    if copied: print(f"answer {a.get('n')}: it copies a line of the change (\"{copied[:80]}\"): say what should happen, don't paste code")
PY
}

call() {   # <input file> <try n>
  local raw="$PRIV/transcript-$2.json" usage="$OUT/result-$2.json"
  if ! guard_before_call "$CAP_USD"; then guard_stopped_line "$KEY" | sed 's/$/\tanswerer/'; guard_finish 0; fi
  $CLAUDE -p --model "$MODEL" --effort "$EFFORT" --tools "" \
    --setting-sources "" --settings '{"autoMemoryEnabled":false}' --strict-mcp-config --disable-slash-commands --no-session-persistence \
    --max-turns 3 --max-budget-usd "$CAP_USD" --json-schema "$(cat "$HERE/prompts/answerer.schema.json")" --output-format json \
    <"$1" >"$raw" 2>"$PRIV/stderr-$2.txt" || true
  jq -c 'if type == "array" then (map(select(.type == "result")) | last) else . end' "$raw" >"$usage" 2>/dev/null || : >"$usage"
  if ! guard_after_call "$raw" "$usage" "$PRIV/stderr-$2.txt"; then guard_stopped_line "$KEY" | sed 's/$/\tanswerer/'; guard_finish 0; fi
  jq -c '.structured_output // empty' "$usage" >"$OUT/answer-$2.json" 2>/dev/null || : >"$OUT/answer-$2.json"
}

if [ ! -s "$OUT/answer.json" ]; then
  input >"$PRIV/input.md"
  call "$PRIV/input.md" 1
  wrong="$(problems "$OUT/answer-1.json")"
  if [ -n "$wrong" ]; then
    { cat "$PRIV/input.md"; printf '\n# Code refused your previous answer\n\n%s\n\nYour previous answer:\n\n```json\n%s\n```\n' "$wrong" "$(cat "$OUT/answer-1.json")"; } >"$PRIV/input-2.md"
    call "$PRIV/input-2.md" 2
    wrong="$(problems "$OUT/answer-2.json")"
    if [ -n "$wrong" ]; then head -n 1 <<<"$wrong" >"$OUT/refused"; line refused "the answerer's answer, twice: $(head -n 1 <<<"$wrong")"; guard_mark_refused '{"ok":false}' "$KEY answerer"; guard_finish 0; fi
    cp "$OUT/answer-2.json" "$OUT/answer.json"
  else
    cp "$OUT/answer-1.json" "$OUT/answer.json"
  fi
fi

# The reply as a person would write it in Jira: one `Answer N:` line per question (D471 (2)).
jq -r '.answers | sort_by(.n)[] | "Answer \(.n): \(.answer | gsub("\\s+"; " "))"' "$OUT/answer.json" >"$OUT/reply.md"

# "Posting" into this run's copy of the replayed ticket: the questions comment, then the reply after it.
rm -rf "$OUT/replay"; mkdir -p "$OUT/replay"
cp -R "$REPLAY/$KEY" "$OUT/replay/$KEY"
issue="$OUT/replay/$KEY/raw/getJiraIssue.json"
jq --rawfile q <(jq -r .text "$DRAFT") --rawfile a "$OUT/reply.md" --arg poster "$POSTER" --arg who "$WHO" '
  .content[0].text |= (fromjson
    | .data.fields.comment.comments += [
        {id: "bench-q1", author: {displayName: $poster}, created: "2026-01-01T00:00:00.000+0000", body: $q},
        {id: "bench-a1", author: {displayName: $who}, created: "2026-01-01T01:00:00.000+0000", body: $a}]
    | .data.fields.comment.total = (.data.fields.comment.comments | length)
    | .data.fields.comment.maxResults = (.data.fields.comment.comments | length)
    | tojson)' "$issue" >"$issue.new" && mv "$issue.new" "$issue"
jq --arg by "$POSTER" '.posted = {by: $by, at: "2026-01-01T00:00:00Z", commentId: "bench-q1"}' "$DRAFT" >"$DRAFT.new" && mv "$DRAFT.new" "$DRAFT"

# The pull reads the copy, then stangent.yaml points back at the committed fixtures.
cp stangent.yaml "$OUT/stangent.yaml.saved"
restore() { [ ! -f "$OUT/stangent.yaml.saved" ] || mv "$OUT/stangent.yaml.saved" stangent.yaml; }
trap 'restore; guard_cleanup' EXIT
sed "s|^  replay: '.*'\$|  replay: '$PWD/$OUT/replay'|" "$OUT/stangent.yaml.saved" >stangent.yaml
pulled="$($STANGENT ticket pull "$KEY" </dev/null || true)"
restore
printf '%s\n' "$pulled" >"$OUT/pull.json"
state="$(jq -r '.result.answers.state // "none"' <<<"$pulled" 2>/dev/null || echo none)"

cost="$(cat "$OUT"/result-*.json 2>/dev/null | jq -s '[.[] | .total_cost_usd // 0] | add // 0')"
jq -n --argjson n "$(jq '.answers | length' "$OUT/answer.json")" --arg state "$state" --argjson cost "${cost:-0}" \
  --arg model "$MODEL" --arg effort "$EFFORT" --arg commit "$COMMIT" \
  '{simulated: true, biased: "the answerer saw the developers'"'"' commit (message and code change, never their tests): biased toward the key (D471)",
    answers: $n, pulled: $state, commit: $commit, costUsd: $cost, model: $model, effort: $effort}' >"$OUT/summary.json"
if [ "$state" != answered ]; then
  line refused "the pull didn't read the simulated reply as answered ($state)"; guard_mark_refused '{"ok":false}' "$KEY answerer"; guard_finish 0
fi
line answered "$(jq '.answers | length' "$OUT/answer.json") answer(s), simulated (biased toward the key)"
guard_finish 0
