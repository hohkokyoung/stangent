#!/usr/bin/env bash
# D458's bug measurement: does "Where the value goes" make the fixer fix the second place? The three D345 bugs whose green
# fixes left part of the bug in a second place in every earlier run (D359, D435: SONB-15's second validator, SONB-23's
# cookie jar, SONB-24's Discord and Slack builders) run once more, as D435's side A ran them: in the skills clone
# (~/Projects/stangent-bench/<tickets>-skills), from the same "without" base (refs/bench/skills/A/<KEY>), --context files, the
# parent's graph. The one change: each bug's bundle is built again at that graph by this stangent, so it holds the value
# path, and the fixer gets it (D458 (2)). Side A is D435's own A run of each bug, copied in for the blind judge.
# Bar, set before the run (D460): B passes with at least 2 of the 3 clean and green, judged blind beside the copied A
# fixes; tokens are reported, not gated.
# Phases:
#   run    paid: each bug once, under --max-cost
#   score  free: fix_score.py --test value (and --judge-prep / --judge-apply, as the skills gate)
#
# usage: value_test.sh <bench clone> <tickets dir> <parent graphs dir> <phase>... [--test value|value-look] [--max-cost USD|none] [--only KEY,...] [--judge-prep] [--judge-apply <marks.json>]
# --test value-look (D461): the same run on a build with the second look after green, in value-test-look/; the same bar.
# --test value-look2 (D463): again, with the look's retry covering its re-check, in value-test-look2/; the same bar.
# --test value-look3 (D465): again, the look given the ticket's text and the tests' names, in value-test-look3/; the same bar.
# --test value-nine (D467): the same build on the other nine D345 bugs (--only them), in value-test-nine/; its bar: never
#        less green or less clean than A.
# env:   SKILLS_CLONE (default ~/Projects/stangent-bench/<tickets dir name>-skills), STANGENT, PLUGIN_DIR, BENCH_DOTNET
# out:   <tickets dir>/value-test/B/<KEY>/ agent-run.json, report.md, task-plan.json, checks/, fix.patch, value-path.json,
#        input.md (the fixer's input); value-test/A/<KEY>/ copied from skills-test/A/<KEY>/; run.log
set -euo pipefail

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }
[ $# -ge 4 ] || usage
CLONE="$(cd "$1" && pwd)"; TICKETS="$(cd "$2" && pwd)"; GRAPHS="$(cd "$3" && pwd)"; shift 3
PHASES=(); ONLY="SONB-15,SONB-23,SONB-24"; SCORE_ARGS=(); TEST=value
while [ $# -gt 0 ]; do
  case "$1" in
    --max-cost) [ $# -ge 2 ] || usage; export STANGENT_MAX_COST="$2"; shift 2 ;;
    --only) [ $# -ge 2 ] || usage; ONLY="$2"; shift 2 ;;
    --test) [ $# -ge 2 ] || usage; TEST="$2"; shift 2 ;;
    --judge-prep) SCORE_ARGS+=(--judge-prep); shift ;;
    --judge-apply) [ $# -ge 2 ] || usage; SCORE_ARGS+=(--judge-apply "$2"); shift 2 ;;
    -*) usage ;;
    *) PHASES+=("$1"); shift ;;
  esac
done
[ ${#PHASES[@]} -gt 0 ] || usage
HERE="$(cd "$(dirname "$0")/../.." && pwd)"
case "$TEST" in value) DIR=value-test ;; value-look) DIR=value-test-look ;; value-look2) DIR=value-test-look2 ;; value-look3) DIR=value-test-look3 ;; value-nine) DIR=value-test-nine ;; *) usage ;; esac
export STANGENT_COST_DIR="${STANGENT_COST_DIR:-$TICKETS/$DIR/.ledger}"
mkdir -p "$STANGENT_COST_DIR"
export STANGENT="${STANGENT:?set STANGENT to the build under test, e.g. dotnet ~/Projects/stangent-bench/stangent-bin-features-d847d3f/stangent.dll}"
export PLUGIN_DIR="${PLUGIN_DIR:-$HERE/plugin}"
BENCH_DOTNET="${BENCH_DOTNET:-$HOME/Projects/stangent-bench/dotnet}"
if [ -x "$BENCH_DOTNET/dotnet" ]; then export DOTNET_ROOT="$BENCH_DOTNET" PATH="$BENCH_DOTNET:$PATH"; fi
SC="${SKILLS_CLONE:-$HOME/Projects/stangent-bench/$(basename "$TICKETS")-skills}"
SDK="$HERE/benchmark/configs/$(basename "$TICKETS").global.json"
OUT="$TICKETS/$DIR"
mkdir -p "$OUT"
PINNED="$(jq -r .pinned "$TICKETS/selection.json")"
st() { $STANGENT "$@"; }
log() { printf '%s\t%s\n' "$(date -u +%H:%M:%S)" "$*" | tee -a "$OUT/run.log" >&2; }

# As skills_test.sh's `at`: a clean tree at the commit, the SDK pin copied in.
at() {
  git checkout -q -f "$1"
  git clean -fdq -- src frontend .claude
  rm -rf _tests _output
  if [ -z "$(git ls-files DESIGN.md)" ]; then rm -f DESIGN.md; fi
  if [ -f "$SDK" ]; then cp "$SDK" global.json; fi
}

bugs() {
  jq -r --slurpfile k "$TICKETS/jira-keys.json" '.issues | to_entries[] | "\(.key) \($k[0][.key] // "") \(.value.parent)"' "$TICKETS/answer-key.json" \
    | while read -r n key parent; do
        [ -n "$key" ] && [[ ",$ONLY," == *",$key,"* ]] || continue
        jq -e --arg key "$key" 'select(.key == $key and .qualifies)' "$TICKETS/fix-test/recheck.jsonl" >/dev/null 2>&1 || continue
        file="$(jq -r '[.attempts[] | select(.outcome == "reproduced")][-1].testFile' "$CLONE/.stangent/tickets/$key/bug-proof.json")"
        echo "$n $key $parent $file"
      done
}

put_test() { mkdir -p "$(dirname "$2")"; cp ".stangent/tickets/$1/prove/kept/$(basename "$2")" "$2"; }

# However the run ends: each bundle as it was, the clone on its pin.
restore() {
  local p
  for p in "$SC"/.stangent/tickets/*/bundle.json.pinned; do [ -f "$p" ] && mv "$p" "${p%.pinned}"; done
  for p in "$SC"/.stangent/tickets/*/bundle.md.pinned; do [ -f "$p" ] && mv "$p" "${p%.pinned}"; done
  (cd "$SC" && at "$PINNED") 2>/dev/null || true
}

phase_run() {
  [ -n "${STANGENT_MAX_COST:-}" ] || { log "run: this phase is paid: pass --max-cost <dollars> (or none)"; exit 2; }
  # As run.sh: the ledger outlives a stop, so the cap covers every resume; the stop itself and calls held by a killed run don't.
  rm -f "$STANGENT_COST_DIR/stopped"; rm -rf "$STANGENT_COST_DIR/held"
  cd "$SC" 2>/dev/null || { log "run: no skills clone $SC (skills_test.sh setup)"; exit 2; }
  trap restore EXIT
  local graph=".stangent/graph.sqlite" n key parent file
  bugs | while read -r n key parent file; do
    local base dest="$OUT/B/$key" t=".stangent/tickets/$key"
    # Side A: D435's run of this bug from the same base, copied once.
    if [ ! -f "$OUT/A/$key/agent-run.json" ] && [ -f "$TICKETS/skills-test/A/$key/agent-run.json" ]; then
      mkdir -p "$OUT/A/$key"; cp -R "$TICKETS/skills-test/A/$key/." "$OUT/A/$key/"
    fi
    if [ -f "$dest/agent-run.json" ]; then log "B $key: already recorded"; continue; fi
    base="$(git rev-parse -q --verify "refs/bench/skills/A/$key")" || { log "B $key: no base (skills_test.sh setup)"; exit 2; }
    [ -f "$GRAPHS/$n.sqlite" ] || { log "B $key: no parent graph $GRAPHS/$n.sqlite (parent_graphs.sh)"; exit 2; }
    at "$base"; put_test "$key" "$file"
    cp "$GRAPHS/$n.sqlite" "$graph"
    # The bundle again, at the parent's graph and code, by the build under test: it now holds the value path.
    cp "$t/bundle.json" "$t/bundle.json.pinned"; cp "$t/bundle.md" "$t/bundle.md.pinned"
    st ticket bundle "$key" </dev/null >/dev/null
    mkdir -p "$dest"
    jq '.valuePath' "$t/bundle.json" >"$dest/value-path.json"
    log "B $key (#$n) from ${base:0:10} on ${parent:0:10}, --context files, $(jq '.places | length' "$dest/value-path.json") place(s) on the value path"
    rc=0; "$HERE/plugin/scripts/fix-run.sh" --base "$base" --context files --replace "$key" </dev/null >>"$OUT/run.log" 2>&1 || rc=$?
    mv "$t/bundle.json.pinned" "$t/bundle.json"; mv "$t/bundle.md.pinned" "$t/bundle.md"
    if [ "$rc" -ne 0 ] && [ "$rc" -ne 1 ]; then log "stopped ($rc) at B $key: see run.log"; exit "$rc"; fi
    cp .stangent/fix/"$key"/{agent-run.json,report.md} "$dest/" 2>/dev/null || true
    cp .stangent/fix/"$key"/task-plan.json "$dest/" 2>/dev/null || true
    cp .stangent/fix/"$key"/work/input.md "$dest/input.md" 2>/dev/null || true
    cp -R .stangent/fix/"$key"/checks "$dest/" 2>/dev/null || true
    cp .stangent/fix/"$key"/look/input.md "$dest/look-input.md" 2>/dev/null || true
    git diff "$base" "stangent/fix-$key" -- . ":(exclude)$file" >"$dest/fix.patch" 2>/dev/null || true
    log "B $key: $(jq -r '.stop.reason' "$dest/agent-run.json" 2>/dev/null || echo 'no record')"
  done
}

for phase in "${PHASES[@]}"; do
  case "$phase" in
    run) phase_run ;;
    score) python3 -I "$HERE/benchmark/tickets/fix_score.py" "$SC" "$TICKETS" --test "$TEST" ${SCORE_ARGS[@]+"${SCORE_ARGS[@]}"} ;;
    *) usage ;;
  esac
done
