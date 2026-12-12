#!/usr/bin/env bash
# D426 (5)'s run (benchmark/features/plan.md, "The run, per feature"), for every candidate setup.sh kept, in its sealed
# checkout (~/Projects/stangent-bench/features/<id>/). Phases (each resumes: a step already recorded is skipped):
#   prepare  free: the key and manifest committed and unchanged since sealing (refused otherwise), the graph built, the
#            ticket pulled from its replay fixture.
#   run      paid: ticket-run.sh (the starting points, the file finder, the bundle) → feature-run.sh --tests (the test
#            writer, $1 and 30 turns, one retry) → approver.sh (the stand-in, one round of changes at most, then
#            `feature approve`; questions go to answerer.sh first, D471, whose features score.py counts apart) → `feature slices` → arm A → arm B, from the same approved tests:
#              A  fix-run.sh --feature as built: the slices, each slice $3, each call $1 and 30 turns, one retry
#              B  every approved test in one slice, each call $2 and 60 turns, one retry, the slice's cap $4. A switch
#                 of this benchmark only (D381: the product has none): this script writes the one-slice slices.json
#                 and the doubled caps into the checkout's untracked stangent.yaml, and puts both back after.
#            Each arm's branch is kept as bench/<A|B>-<KEY>; the record, report and checks go to <out>/<id>/<arm>/.
#   score    free: score.py <out> (the key run on each arm's branch, then the frozen bars).
# One cap covers the whole run: every child script shares this run's ledger (STANGENT_COST_DIR) and --max-cost.
#
# usage: run.sh <out> <phase>... [--max-cost USD|none] [--only ID,...] [--arms A,B]
# env:   STANGENT (default: the build prepare makes, ~/Projects/stangent-bench/stangent-bin-features), PLUGIN_DIR, CLAUDE,
#        FEATURES_ROOT (default ~/Projects/stangent-bench/features), BENCH_DOTNET
# out:   <out>/<id>/ tests.json, approver/, answerer/ (D471, when the writer asked), slices.json, A/ and B/ (agent-run.json, report.md, checks/), run.log
set -euo pipefail

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }
[ $# -ge 2 ] || usage
OUT="$1"; shift
PHASES=(); ONLY=""; ARMS="A,B"; MAXCOST=""
while [ $# -gt 0 ]; do
  case "$1" in
    --max-cost) [ $# -ge 2 ] || usage; MAXCOST="$2"; shift 2 ;;
    --only) [ $# -ge 2 ] || usage; ONLY="$2"; shift 2 ;;
    --arms) [ $# -ge 2 ] || usage; ARMS="$2"; shift 2 ;;
    -*) usage ;;
    *) PHASES+=("$1"); shift ;;
  esac
done
[ ${#PHASES[@]} -gt 0 ] || usage
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
mkdir -p "$OUT"; OUT="$(cd "$OUT" && pwd)"
ROOT="${FEATURES_ROOT:-$HOME/Projects/stangent-bench/features}"
BIN="$HOME/Projects/stangent-bench/stangent-bin-features"
export STANGENT="${STANGENT:-dotnet $BIN/stangent.dll}"
export PLUGIN_DIR="${PLUGIN_DIR:-$REPO/plugin}"
BENCH_DOTNET="${BENCH_DOTNET:-$HOME/Projects/stangent-bench/dotnet}"
if [ -x "$BENCH_DOTNET/dotnet" ]; then export DOTNET_ROOT="$BENCH_DOTNET" PATH="$BENCH_DOTNET:$PATH"; fi
# As setup.sh: net6.0 candidates' test hosts roll forward to the newest runtime here (the pre-checks ran the same way).
export DOTNET_ROLL_FORWARD=Major DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export STANGENT_COST_DIR="${STANGENT_COST_DIR:-$OUT/.ledger}"
mkdir -p "$STANGENT_COST_DIR"
[ -z "$MAXCOST" ] || export STANGENT_MAX_COST="$MAXCOST"
st() { $STANGENT "$@"; }
log() { printf '%s\t%s\n' "$(date -u +%H:%M:%S)" "$*" | tee -a "$OUT/run.log" >&2; }

# The candidates setup.sh kept: "id app key".
kept() {
  jq -r --slurpfile m "$HERE/sealed/manifest.json" 'to_entries[] | select(.value.kept) | "\(.key) \($m[0][.key].app) \($m[0][.key].key)"' "$HERE/precheck.json" \
    | while read -r id app key; do
        if [ -n "$ONLY" ] && [[ ",$ONLY," != *",$id,"* ]]; then continue; fi
        echo "$id $app $key"
      done
}

# The key is sealed before anything runs (D421's rule): committed, unchanged, and still the manifest's.
sealed_ok() {
  local id="$1" rel="benchmark/features/sealed"
  git -C "$REPO" ls-files --error-unmatch -- "$rel/manifest.json" "$rel/$id.patch" >/dev/null 2>&1 \
    || { log "$id: the key and manifest aren't committed: commit benchmark/features/sealed/ before the run"; return 1; }
  git -C "$REPO" diff --quiet HEAD -- "$rel" || { log "$id: benchmark/features/sealed/ changed since its commit"; return 1; }
  [ "$(shasum -a 256 "$HERE/sealed/$id.patch" | cut -d' ' -f1)" = "$(jq -r --arg id "$id" '.[$id].keySha256' "$HERE/sealed/manifest.json")" ] \
    || { log "$id: sealed/$id.patch isn't the manifest's"; return 1; }
  [ "$(git -C "$ROOT/$id" rev-parse 'HEAD^{tree}')" = "$(jq -r --arg id "$id" '.[$id].tree' "$HERE/sealed/manifest.json")" ] \
    || { log "$id: $ROOT/$id isn't the sealed checkout"; return 1; }
}

phase_prepare() {
  if [ "$STANGENT" = "dotnet $BIN/stangent.dll" ] && [ ! -f "$BIN/stangent.dll" ]; then
    log "building stangent into $BIN from $(git -C "$REPO" rev-parse --short HEAD)"
    (cd "$REPO" && dotnet build src/Stangent.Cli -nologo -v q) >>"$OUT/run.log" 2>&1
    cp -R "$REPO/src/Stangent.Cli/bin/Debug/net10.0" "$BIN"
    git -C "$REPO" rev-parse HEAD >"$BIN/BUILT_FROM"
  fi
  while read -r id app key; do
    sealed_ok "$id" || exit 2
    ( cd "$ROOT/$id"
      [ -f .stangent/graph.sqlite ] || { log "$id: building the graph"; st graph build </dev/null >>"$OUT/run.log" 2>&1; }
      st ticket pull "$key" </dev/null >/dev/null )
    log "$id ($key): prepared"
  done < <(kept)
}

# The arm's results out of the checkout, and its branch kept under its own name before the next arm replaces it. Only
# what this arm made: a start refused before it replaced the last arm's run leaves that arm's record and branch in place,
# and they must not be scored as this arm's (no record: the arm counts as not run, and the next run tries it again).
keep_arm() {   # <id> <key> <arm> <the branch's commit before the arm, or empty>
  local dest="$OUT/$1/$3" fdir=".stangent/feature/$2" now
  mkdir -p "$dest"
  now="$(git rev-parse -q --verify "refs/heads/stangent/feature-$2" 2>/dev/null || true)"
  if [ ! -f "$fdir/agent-run.json" ] || [ -z "$now" ] || [ "$now" = "$4" ]; then
    log "$1 $3: no new run (the start was refused, or nothing was recorded): not recorded"
    echo "no new run: the record or the branch is the last arm's" >"$dest/not-recorded.txt"
    return 0
  fi
  rm -f "$dest/not-recorded.txt"
  cp "$fdir/report.md" "$dest/" 2>/dev/null || true
  cp -R "$fdir/checks" "$dest/" 2>/dev/null || true
  cp ".stangent/tickets/$2/slices.json" "$dest/slices.json" 2>/dev/null || true
  git branch -f "bench/$3-$2" "$now"
  git rev-parse HEAD >"$dest/base"
  cp "$fdir/agent-run.json" "$dest/"   # last: its presence marks the arm recorded
}

# Arm B's switch: one slice holding every approved test, in the slices' order; the same testsHash, so `fix start
# --feature` takes it as built from the approved tests. Its level is the highest of theirs (a browser test keeps check
# 4's browser specs), its criterion every slice's.
one_slice() {   # <slices.json> → stdout
  jq '.slices as $s
    | .slices = [{n: 1, level: (["unit", "integration", "browser"] as $r | [$s[].level] | max_by(. as $l | $r | index($l))),
                  target: $s[0].target, criterion: ([$s[].criterion] | unique | join("; ")),
                  tests: [$s[].tests[]], files: (if any($s[]; .files == null) then null else ([$s[].files[]] | unique) end)}]
    | .waves = [[1]]' "$1"
}

ARM_B_YAML_SAVED=""
restore_b() {
  [ -z "$ARM_B_YAML_SAVED" ] || { mv "$ARM_B_YAML_SAVED" "$ARM_B_DIR/stangent.yaml"; ARM_B_YAML_SAVED=""; }
  [ -z "${ARM_B_SLICES_SAVED:-}" ] || { mv "$ARM_B_SLICES_SAVED" "$ARM_B_DIR/.stangent/tickets/$ARM_B_KEY/slices.json"; ARM_B_SLICES_SAVED=""; }
}

run_arm() {   # <id> <key> <arm>; returns fix-run.sh's code
  local id="$1" key="$2" arm="$3" rc=0 before
  # The last arm's record moved aside, so only a run this arm starts can leave one.
  [ ! -f ".stangent/feature/$key/agent-run.json" ] || mv ".stangent/feature/$key/agent-run.json" ".stangent/feature/$key/agent-run.json.last-arm"
  before="$(git rev-parse -q --verify "refs/heads/stangent/feature-$key" 2>/dev/null || true)"
  if [ "$arm" = B ]; then
    ARM_B_DIR="$PWD"; ARM_B_KEY="$key"
    ARM_B_SLICES_SAVED="$(mktemp)"; cp ".stangent/tickets/$key/slices.json" "$ARM_B_SLICES_SAVED"
    one_slice "$ARM_B_SLICES_SAVED" >".stangent/tickets/$key/slices.json"
    ARM_B_YAML_SAVED="$(mktemp)"; cp stangent.yaml "$ARM_B_YAML_SAVED"
    sed -E -e 's/^  callBudget: \{ usd: 1, turns: 30 \}$/  callBudget: { usd: 2, turns: 60 }/' -e 's/^  ticketUsd: 3$/  ticketUsd: 4/' "$ARM_B_YAML_SAVED" >stangent.yaml
    grep -q 'callBudget: { usd: 2, turns: 60 }' stangent.yaml && grep -q 'ticketUsd: 4' stangent.yaml \
      || { restore_b; log "$id B: stangent.yaml has no default caps to double"; return 2; }
  fi
  "$PLUGIN_DIR/scripts/fix-run.sh" --feature --replace "$key" </dev/null >>"$OUT/run.log" 2>&1 || rc=$?
  keep_arm "$id" "$key" "$arm" "$before"
  [ "$arm" != B ] || restore_b
  return "$rc"
}

# One paid step's exit: 0 and 1 are results (the next step decides what follows); 5 the cap or a limit and 2 no cap stop
# the run; anything else (125: Claude Code itself failed) stops it too, and the same command resumes.
stop_on() { [ "$1" -eq 0 ] || [ "$1" -eq 1 ] || { log "stopped ($1) at $2: see run.log"; exit "$1"; }; }

phase_run() {
  [ -n "${STANGENT_MAX_COST:-}" ] || { log "run: this phase is paid: pass --max-cost <dollars> (or none)"; exit 2; }
  # The ledger outlives a stop, so the cap covers every resume; the stop itself and calls held by a killed run don't.
  rm -f "$STANGENT_COST_DIR/stopped"; rm -rf "$STANGENT_COST_DIR/held"
  trap restore_b EXIT
  while read -r id app key; do
    sealed_ok "$id" || exit 2
    local dir="$OUT/$id" rc
    mkdir -p "$dir"
    cd "$ROOT/$id"
    # A run killed hard (no trap) during arm B left its switch in: put it back before anything else runs here.
    if grep -q '^  callBudget: { usd: 2, turns: 60 }$' stangent.yaml; then
      sed -i.b -E -e 's/^  callBudget: \{ usd: 2, turns: 60 \}$/  callBudget: { usd: 1, turns: 30 }/' -e 's/^  ticketUsd: 4$/  ticketUsd: 3/' stangent.yaml && rm -f stangent.yaml.b
      log "$id: arm B's caps were still in stangent.yaml (a killed run): put back"
    fi
    if [ -f "$dir/slices.json" ] && ! cmp -s "$dir/slices.json" ".stangent/tickets/$key/slices.json"; then
      cp "$dir/slices.json" ".stangent/tickets/$key/slices.json"; log "$id: arm B's one slice was still in place (a killed run): put back"
    fi
    # 1. The starting points (the file finder) and the bundle.
    if [ ! -f "$dir/bundle.done" ]; then
      rc=0; "$PLUGIN_DIR/scripts/ticket-run.sh" --no-pull "$key" </dev/null >>"$OUT/run.log" 2>&1 || rc=$?
      stop_on "$rc" "$id bundle"
      [ -f ".stangent/tickets/$key/bundle.json" ] || { log "$id: no bundle; skipped"; continue; }
      touch "$dir/bundle.done"
    fi
    # 2. The test writer.
    if [ ! -f "$dir/tests.json" ]; then
      rc=0; "$PLUGIN_DIR/scripts/feature-run.sh" --tests "$key" </dev/null >>"$OUT/run.log" 2>&1 || rc=$?
      stop_on "$rc" "$id tests"
      cp ".stangent/tickets/$key/acceptance-tests.json" "$dir/tests.json" 2>/dev/null || echo '{"status":"none"}' >"$dir/tests.json"
    fi
    if [ "$(jq -r .status "$dir/tests.json")" = none ] || [ "$(jq -r .status ".stangent/tickets/$key/acceptance-tests.json" 2>/dev/null || echo none)" = refused ]; then
      log "$id: the test writer's tests were refused by code: no arm runs"; continue
    fi
    # 3. The approver stand-in, then the approval.
    if [ "$(jq -r .status ".stangent/tickets/$key/acceptance-tests.json")" != approved ]; then
      rc=0; "$HERE/approver.sh" "$key" </dev/null >>"$OUT/run.log" 2>&1 || rc=$?
      stop_on "$rc" "$id approver"
      rm -rf "$dir/approver"; cp -R ".stangent/tickets/$key/approver" "$dir/approver" 2>/dev/null || true
      # D471: the simulated answers, when the writer asked; score.py counts these features apart (biased toward the key).
      rm -rf "$dir/answerer"; cp -R ".stangent/tickets/$key/answerer" "$dir/answerer" 2>/dev/null || true
      rm -rf "$dir/answerer/replay"
      cp ".stangent/tickets/$key/acceptance-tests.json" "$dir/tests.json"
      [ "$rc" -eq 0 ] || { log "$id: not approved: no arm runs"; continue; }
    fi
    # 4. The slices, once: both arms build from these approved tests.
    if [ ! -f "$dir/slices.json" ]; then
      st feature slices "$key" </dev/null >/dev/null || { log "$id: feature slices failed"; continue; }
      cp ".stangent/tickets/$key/slices.json" "$dir/slices.json"
    fi
    # 5. The arms.
    for arm in ${ARMS//,/ }; do
      case "$arm" in A|B) ;; *) log "unknown arm $arm"; exit 2 ;; esac
      if [ -f "$dir/$arm/agent-run.json" ]; then log "$id $arm: already recorded"; continue; fi
      log "$id ($key) arm $arm"
      rc=0; run_arm "$id" "$key" "$arm" || rc=$?
      stop_on "$rc" "$id arm $arm"
      log "$id $arm: $(jq -r '.stop.reason' "$dir/$arm/agent-run.json" 2>/dev/null || echo 'no record')"
    done
  done < <(kept)
}

for phase in "${PHASES[@]}"; do
  case "$phase" in
    prepare) phase_prepare ;;
    run) phase_run ;;
    score) python3 -I "$HERE/score.py" "$OUT" ;;
    *) usage ;;
  esac
done
