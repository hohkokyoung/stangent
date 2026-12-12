#!/usr/bin/env bash
# D434: D424 step 3, the skills gate. Do Stangent's agents fix bugs better with the target repo's skills than without them?
# D345's bugs run through the fix loop twice, each side from its own base commit on the developer's parent:
#   side A  without: the parent with AGENTS.md, CLAUDE.md, .claude/CLAUDE.md, .claude/skills and DESIGN.md taken out
#   side B  with:    the same, then the repo's full set added as at the clone's pin (its AGENTS.md, the stack packs that
#                    fit, ui-design, and DESIGN.md from `stangent design init`)
# The fixer reads only committed files at its base (D430), so the set is committed. Not in the bench clone, which other
# benchmarks use: in a shared clone beside it (git clone --shared: it borrows the bench clone's objects and writes its own),
# holding only what the fix loop needs. Stangent's code is unchanged (D381: no switch). Both sides use --context files
# (D357's default). Both bases carry the same message, author and date, so a `git log` doesn't tell the fixer its side.
# Phases (each resumes):
#   setup  free, no AI: the shared clone, stangent's state for the bugs, the set (fetches the allow-listed packs at their
#          pinned commits, D432/D433), and the two bases per bug under refs/bench/skills/<A|B>/<KEY>; writes bases.tsv
#   run    paid: both sides per bug, always under --max-cost
#   score  free: fix_score.py --test skills; --judge-prep writes the green fixes shuffled under ids for a blind judge,
#          --judge-apply maps its marks back (fix_score.py's usage)
#
# usage: skills_test.sh <bench clone> <tickets dir> <parent graphs dir> <phase>... [--set packs|learned] [--max-cost USD|none] [--only KEY,...] [--sides A,B] [--packs ID,...] [--learn-at COMMIT] [--test skills|skills-fe] [--set-from CLONE]
# --test skills-fe (D440): the browser-proven bugs (--only them), results in skills-test-fe/, clone <name>-skills-fe, its own bar
#        in fix_score.py. Check 4 starts the app, so setup copies the bench clone's fix.localFiles and its .git/info/exclude.
# --set-from: take the set ref (refs/bench/skills/set) from another skills clone instead of making it (D440 reuses D435's).
# D439, --set learned: the same gate with side B holding only skills learned from the repo's own code (D424 (4)), not the
# packs; A is "none" as before. Its own refs (refs/bench/skills-learned/...) and folder (<tickets dir>/skills-test-learned/).
#   learn  paid: `stangent skills learn` once, at the oldest bug's parent (or --learn-at), in a worktree of the shared clone
#          holding only the parent's graph and stangent.yaml: no tickets, proofs or results. Refused if any developer fix is
#          in that commit's history. Every rule code-checked; all that pass are kept (no hand-picking, D439 (3)), committed
#          on the learn commit as the set; the skills and the learn record are copied to <out>/learned/.
#   setup  as above, but B's base adds only the set's .claude/skills.
#   score  fix_score.py --test skills-learned: a B fix counts toward the gain only if that run read a learned skill.
#
# --only: default the bugs D345 ran (<tickets dir>/fix-test/A/*/agent-run.json); they must qualify in fix-test/recheck.jsonl.
# --packs: the allow-listed packs in the set (default: the ones `stangent skills packs` says fit, plus ui-design).
# env:   SKILLS_CLONE (default ~/Projects/stangent-bench/<tickets dir name>-skills), STANGENT (default the d434 build),
#        PLUGIN_DIR, BENCH_DOTNET, as fix_test.sh
# out:   <tickets dir>/skills-test/<A|B>/<KEY>/ agent-run.json, report.md, task-plan.json, checks/, fix.patch, skills-read.json
#        (the skill files the fixer read, from its transcripts); set.json, bases.tsv, run.log
set -euo pipefail

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }
[ $# -ge 4 ] || usage
CLONE="$(cd "$1" && pwd)"; TICKETS="$(cd "$2" && pwd)"; GRAPHS="$(cd "$3" && pwd)"; shift 3
PHASES=(); ONLY=""; SIDES="A,B"; PACKS=""; SCORE_ARGS=(); TEST=skills; SET_FROM=""; SET=packs; LEARN_AT=""; LEARN_COST=""
while [ $# -gt 0 ]; do
  case "$1" in
    --max-cost) [ $# -ge 2 ] || usage; export STANGENT_MAX_COST="$2"; LEARN_COST="$2"; shift 2 ;;
    --only) [ $# -ge 2 ] || usage; ONLY="$2"; shift 2 ;;
    --sides) [ $# -ge 2 ] || usage; SIDES="$2"; shift 2 ;;
    --packs) [ $# -ge 2 ] || usage; PACKS="$2"; shift 2 ;;
    --test) [ $# -ge 2 ] || usage; TEST="$2"; shift 2 ;;
    --set-from) [ $# -ge 2 ] || usage; SET_FROM="$(cd "$2" && pwd)"; shift 2 ;;
    --set) [ $# -ge 2 ] || usage; SET="$2"; shift 2 ;;
    --learn-at) [ $# -ge 2 ] || usage; LEARN_AT="$2"; shift 2 ;;
    --judge-prep) SCORE_ARGS+=(--judge-prep); shift ;;
    --judge-apply) [ $# -ge 2 ] || usage; SCORE_ARGS+=(--judge-apply "$2"); shift 2 ;;
    -*) usage ;;
    *) PHASES+=("$1"); shift ;;
  esac
done
[ ${#PHASES[@]} -gt 0 ] || usage
case "$SET" in packs|learned) ;; *) usage ;; esac
HERE="$(cd "$(dirname "$0")/../.." && pwd)"
export STANGENT_COST_DIR="${STANGENT_COST_DIR:-$(mktemp -d)}"
export STANGENT="${STANGENT:-dotnet $HOME/Projects/stangent-bench/stangent-bin-d434/stangent.dll}"
export PLUGIN_DIR="${PLUGIN_DIR:-$HERE/plugin}"
BENCH_DOTNET="${BENCH_DOTNET:-$HOME/Projects/stangent-bench/dotnet}"
if [ -x "$BENCH_DOTNET/dotnet" ]; then export DOTNET_ROOT="$BENCH_DOTNET" PATH="$BENCH_DOTNET:$PATH"; fi
case "$TEST" in skills) SUFFIX="" ;; skills-fe) SUFFIX="-fe" ;; *) usage ;; esac
SC="${SKILLS_CLONE:-$HOME/Projects/stangent-bench/$(basename "$TICKETS")-skills$SUFFIX}"
SDK="$HERE/benchmark/configs/$(basename "$TICKETS").global.json"
# D439: the learned set has its own folder and refs, so D434's packs run stays as it was; D440's skills-fe is packs only.
if [ "$SET" = learned ]; then [ "$TEST" = skills ] || usage; OUT="$TICKETS/skills-test-learned"; NS=refs/bench/skills-learned; TEST=skills-learned
else OUT="$TICKETS/skills-test$SUFFIX"; NS=refs/bench/skills; fi
mkdir -p "$OUT"
PINNED="$(jq -r .pinned "$TICKETS/selection.json")"
st() { $STANGENT "$@"; }
log() { printf '%s\t%s\n' "$(date -u +%H:%M:%S)" "$*" | tee -a "$OUT/run.log" >&2; }
# What each side's base takes out of the parent; the with side then adds the set's copies.
OWN=(AGENTS.md CLAUDE.md .claude/CLAUDE.md .claude/skills DESIGN.md)
SET_REF=$NS/set
# What B's base takes from the set: the packs set holds the repo's own files too; the learned set only skills.
if [ "$SET" = learned ]; then SET_PATHS=(.claude/skills); else SET_PATHS=("${OWN[@]}"); fi
# One message, author and date for every bench commit: nothing in `git log` tells the sides apart.
bench_git() { GIT_AUTHOR_NAME=bench GIT_AUTHOR_EMAIL=bench@localhost GIT_COMMITTER_NAME=bench GIT_COMMITTER_EMAIL=bench@localhost \
  GIT_AUTHOR_DATE="2026-01-01T00:00:00Z" GIT_COMMITTER_DATE="2026-01-01T00:00:00Z" git "$@"; }

# As fix_test.sh's `at`: a commit with the SDK pin and a clean tree (Sonarr's shared build folders go too).
at() {
  git checkout -q -f "$1"
  git clean -fdq -- src frontend .claude
  rm -rf _tests _output
  if [ -z "$(git ls-files DESIGN.md)" ]; then rm -f DESIGN.md; fi
  if [ -f "$SDK" ]; then cp "$SDK" global.json; fi
}

# The bugs: "number key parent file" for each that D345 ran (or --only) and the recheck says qualifies.
bugs() {
  local keys="$ONLY"
  if [ -z "$keys" ]; then
    keys="$(for d in "$TICKETS"/fix-test/A/*/agent-run.json; do basename "$(dirname "$d")"; done | paste -sd, -)"
  fi
  jq -r --slurpfile k "$TICKETS/jira-keys.json" '.issues | to_entries[] | "\(.key) \($k[0][.key] // "") \(.value.parent)"' "$TICKETS/answer-key.json" \
    | while read -r n key parent; do
        [ -n "$key" ] && [[ ",$keys," == *",$key,"* ]] || continue
        jq -e --arg key "$key" 'select(.key == $key and .qualifies)' "$TICKETS/fix-test/recheck.jsonl" >/dev/null 2>&1 || continue
        proof="$CLONE/.stangent/tickets/$key/bug-proof.json"
        file="$(jq -r '[.attempts[] | select(.outcome == "reproduced")][-1].testFile' "$proof")"
        echo "$n $key $parent $file"
      done
}

put_test() { mkdir -p "$(dirname "$2")"; cp ".stangent/tickets/$1/prove/kept/$(basename "$2")" "$2"; }

# A side's base on <parent>: the repo's own instruction files out, and for B the set's copies in. Written through a
# scratch index, so the checkout is never touched.
make_base() {
  local side="$1" parent="$2" key="$3" idx tree commit
  idx="$(mktemp)"; rm -f "$idx"
  GIT_INDEX_FILE="$idx" git read-tree "$parent"
  GIT_INDEX_FILE="$idx" git rm -q -r --cached --ignore-unmatch -- "${OWN[@]}" >/dev/null
  if [ "$side" = B ]; then git ls-tree -r "$SET_REF" -- "${SET_PATHS[@]}" | GIT_INDEX_FILE="$idx" git update-index --index-info; fi
  tree="$(GIT_INDEX_FILE="$idx" git write-tree)"; rm -f "$idx"
  commit="$(bench_git commit-tree "$tree" -p "$parent" -m "bench base")"
  git update-ref "$NS/$side/$key" "$commit"
  echo "$commit"
}

phase_setup() {
  [ -s "$TICKETS/fix-test/recheck.jsonl" ] || { log "setup: no fix-test/recheck.jsonl; run fix_test.sh's recheck phase first (free)"; exit 2; }
  if [ ! -d "$SC/.git" ]; then
    log "setup: shared clone $SC"
    git clone -q --shared --no-checkout "$CLONE" "$SC"
  fi
  cd "$SC"
  git cat-file -e "$PINNED^{commit}" 2>/dev/null || { log "setup: the pin $PINNED isn't in $SC"; exit 2; }
  at "$PINNED"
  # Stangent's settings and local files, as the bench clone has them; its state but the fix runs, the tickets (only the
  # bugs' are copied) and the graph (each run copies the parent's).
  cp "$CLONE/stangent.yaml" stangent.yaml
  # fix.localFiles (D356, D428): the fix loop copies them from this checkout into each worktree; for a browser proof they
  # are the app's scripts and the Playwright setup with its node_modules. Files and folders, as stangent.yaml lists them.
  local f
  awk '/^ *localFiles:/{on=1; next} on && /^ *- /{sub(/^ *- */, ""); gsub(/["\047]/, ""); print; next} on{exit}' stangent.yaml \
    | while read -r f; do
        if [ -d "$CLONE/$f" ]; then mkdir -p "$f"; rsync -a --delete "$CLONE/$f/" "$f/"
        elif [ -f "$CLONE/$f" ]; then mkdir -p "$(dirname "$f")"; cp "$CLONE/$f" "$f"
        else log "setup: fix.localFiles lists $f, not in $CLONE"; fi
      done
  for f in .stangent-app/build.sh .stangent-app/start.sh .stangent-app/seed.sql; do
    [ -f "$CLONE/$f" ] && [ ! -f "$f" ] && { mkdir -p "$(dirname "$f")"; cp "$CLONE/$f" "$f"; }
  done
  mkdir -p .stangent/tickets
  rsync -a --exclude /fix --exclude /tickets --exclude /graph.sqlite --exclude /skills --exclude /design "$CLONE/.stangent/" .stangent/
  local n key parent file
  bugs | while read -r n key parent file; do rsync -a "$CLONE/.stangent/tickets/$key/" ".stangent/tickets/$key/"; done
  grep -qx '.stangent/' .git/info/exclude 2>/dev/null || printf '.stangent/\nstangent.yaml\n.stangent-app/\n' >>.git/info/exclude
  # The bench clone's own ignores too (Sonarr's: e2e/, the generated Playwright config, specs/), or the copied files make
  # the base look dirty to fix start.
  grep -v '^#' "$CLONE/.git/info/exclude" 2>/dev/null | while read -r f; do
    [ -z "$f" ] || grep -qxF -- "$f" .git/info/exclude || printf '%s\n' "$f" >>.git/info/exclude
  done

  # The set, made once at the pin by stangent's own commands and committed on a ref only this clone has. The learned set
  # comes from the learn phase.
  if [ -n "$SET_FROM" ] && ! git rev-parse -q --verify "$SET_REF" >/dev/null; then
    git fetch -q "$SET_FROM" "+$SET_REF:$SET_REF"
    log "setup: the set from $SET_FROM: $(git rev-parse --short "$SET_REF")"
    jq -n --arg pin "$PINNED" --arg from "$SET_FROM" --arg commit "$(git rev-parse "$SET_REF")" \
      --argjson files "$(git ls-tree -r --name-only "$SET_REF" -- "${OWN[@]}" | jq -R . | jq -s 'length')" \
      --argjson packs "$(git ls-tree -d --name-only "$SET_REF" .claude/skills/ | sed 's|.*/||' | jq -R . | jq -s .)" \
      '{pin: $pin, packs: $packs, setCommit: $commit, files: $files, from: $from}' >"$OUT/set.json"
  fi
  if [ "$SET" = learned ] && ! git rev-parse -q --verify "$SET_REF" >/dev/null; then
    log "setup: no learned set ($SET_REF); run the learn phase first (paid)"; exit 2
  fi
  if ! git rev-parse -q --verify "$SET_REF" >/dev/null; then
    local packs="$PACKS"
    if [ -z "$packs" ]; then
      packs="$(st skills packs </dev/null | jq -r '[.result.packs[]? | select(.fits == true) | .add | sub("^stangent skills add "; "")] + ["ui-design"] | unique | join(",")')"
    fi
    [ -n "$packs" ] || { log "setup: no packs fit and none given (--packs)"; exit 2; }
    log "setup: the set at ${PINNED:0:10}: AGENTS.md, packs $packs, DESIGN.md (design init)"
    for p in ${packs//,/ }; do st skills add "$p" </dev/null >"$OUT/skills-add-$p.json"; done
    st design init </dev/null >"$OUT/design-init.json"
    st skills check </dev/null >"$OUT/skills-check.json" || true
    local add=()
    for p in "${OWN[@]}"; do [ -e "$p" ] && add+=("$p"); done
    git add -f -- "${add[@]}"
    bench_git commit -q -m "bench base"
    git update-ref "$SET_REF" HEAD
    at "$PINNED"
    jq -n --arg pin "$PINNED" --arg packs "$packs" --arg commit "$(git rev-parse "$SET_REF")" \
      --argjson files "$(git ls-tree -r --name-only "$SET_REF" -- "${OWN[@]}" | jq -R . | jq -s 'length')" \
      '{pin: $pin, packs: ($packs | split(",")), setCommit: $commit, files: $files}' >"$OUT/set.json"
  fi

  : >"$OUT/bases.tsv"
  bugs | while read -r n key parent file; do
    a="$(make_base A "$parent" "$key")"; b="$(make_base B "$parent" "$key")"
    # The two bases differ only by the set: nothing else may sneak in.
    other="$(git diff --name-only "$a" "$b" | grep -Ev '^(AGENTS\.md|CLAUDE\.md|DESIGN\.md|\.claude/)' || true)"
    [ -z "$other" ] || { log "setup: $key's bases differ outside the set: $other"; exit 2; }
    printf '%s\t%s\t%s\t%s\n' "$key" "$parent" "$a" "$b" >>"$OUT/bases.tsv"
    log "setup: $key A ${a:0:10} (own files out: $(git diff --name-only "$parent" "$a" | wc -l | tr -d ' ')) B ${b:0:10} (set files: $(git diff --name-only "$a" "$b" | wc -l | tr -d ' '))"
  done
  log "setup: $(wc -l <"$OUT/bases.tsv" | tr -d ' ') bugs, two bases each"
}

# The skill files (under .claude/skills/, or DESIGN.md, AGENTS.md, CLAUDE.md) the fixer opened with Read in this run's
# transcripts: the ones not in <before>. A JSON list of paths relative to the worktree.
skills_read() {
  local key="$1" before="$2" t files=()
  while IFS= read -r t; do
    [ -n "$t" ] || continue
    grep -qxF "$t" <<<"$before" && continue
    files+=(".stangent/fix/$key/transcripts/$t")
  done < <(ls ".stangent/fix/$key/transcripts" 2>/dev/null | sort)
  [ ${#files[@]} -gt 0 ] || { echo '[]'; return 0; }
  cat "${files[@]}" | jq -R 'fromjson? | select(.type == "assistant") | .message.content[]? | select(.type == "tool_use" and .name == "Read") | .input.file_path // empty' 2>/dev/null \
    | jq -s '[.[] | select(test("/\\.claude/skills/|/(DESIGN|AGENTS|CLAUDE)\\.md$")) | sub("^.*?/(?<p>\\.claude/skills/.*|DESIGN\\.md|AGENTS\\.md|CLAUDE\\.md)$"; "\(.p)")] | unique'
}

# D439: learn once, at the oldest bug's parent (or --learn-at), from the code alone, and commit what passes as the set.
phase_learn() {
  [ "$SET" = learned ] || { log "learn: only with --set learned"; exit 2; }
  cd "$SC" 2>/dev/null || { log "learn: no shared clone $SC; run setup once with the packs set, or clone it (git clone --shared)"; exit 2; }
  if git rev-parse -q --verify "$SET_REF" >/dev/null; then log "learn: the set is there already ($SET_REF)"; return 0; fi
  [ -n "$LEARN_COST" ] || { log "learn: paid; pass --max-cost <usd>"; exit 2; }
  local n key parent file at="$LEARN_AT" an=""
  if [ -z "$at" ]; then
    # The oldest parent by commit time: nothing a developer fixed later can be in its history.
    while read -r n key parent file; do
      printf '%s %s %s\n' "$(git log -1 --format=%ct "$parent")" "$parent" "$n"
    done < <(bugs) | sort -n | head -1 >"$OUT/.oldest"
    read -r _ at an <"$OUT/.oldest"; rm -f "$OUT/.oldest"
  fi
  at="$(git rev-parse "$at^{commit}")"
  if [ -z "$an" ]; then
    an="$(jq -r --arg p "$at" '.issues | to_entries[] | select(.value.parent == $p) | .key' "$TICKETS/answer-key.json" | head -1)"
  fi
  # The leak guard (D439 (2)): no developer fix of any bug may be in the learn commit's history.
  local leaks
  leaks="$(jq -r '.issues[].fixCommit' "$TICKETS/answer-key.json" | while read -r f; do git merge-base --is-ancestor "$f" "$at" 2>/dev/null && echo "$f"; done || true)"
  [ -z "$leaks" ] || { log "learn: refused, these developer fixes are in ${at:0:10}'s history: $leaks"; exit 2; }
  [ -n "$an" ] && [ -f "$GRAPHS/$an.sqlite" ] || { log "learn: no graph for ${at:0:10} in $GRAPHS (parent_graphs.sh)"; exit 2; }
  local wt; wt="$(mktemp -d)/learn"
  git worktree add --detach -q "$wt" "$at"
  mkdir -p "$wt/.stangent"
  cp "$GRAPHS/$an.sqlite" "$wt/.stangent/graph.sqlite"
  cp stangent.yaml "$wt/stangent.yaml"
  grep -qx '.stangent/' "$(git rev-parse --git-common-dir)/info/exclude" 2>/dev/null || printf '.stangent/\nstangent.yaml\n' >>"$(git rev-parse --git-common-dir)/info/exclude"
  log "learn: at ${at:0:10} (#$an), --max-cost $LEARN_COST, Sonnet 5.5 medium"
  rc=0; (cd "$wt" && "$HERE/plugin/scripts/skills-learn-run.sh" --max-cost "$LEARN_COST" --model claude-sonnet-5-5 --effort medium) >>"$OUT/run.log" 2>&1 || rc=$?
  mkdir -p "$OUT/learned"
  cp "$wt/.stangent/skills/learn/learned.json" "$OUT/learned/" 2>/dev/null || true
  cp "$wt/.stangent/skills/learn/input.md" "$OUT/learned/" 2>/dev/null || true
  cp "$wt/.stangent/skills/learn/feedback.md" "$OUT/learned/" 2>/dev/null || true
  if [ "$rc" -ne 0 ] || [ -z "$(cd "$wt" && git status --porcelain -- .claude/skills)" ]; then
    log "learn: no skills written (exit $rc): see run.log and $OUT/learned/"; git worktree remove --force "$wt"; exit 1
  fi
  rsync -a "$wt/.claude/skills/" "$OUT/learned/skills/"
  (cd "$wt" && git add -f -- .claude/skills && bench_git commit -q -m "bench base")
  git update-ref "$SET_REF" "$(cd "$wt" && git rev-parse HEAD)"
  jq -n --arg at "$at" --arg commit "$(git rev-parse "$SET_REF")" --argjson files "$(git ls-tree -r --name-only "$SET_REF" -- .claude/skills | jq -R . | jq -s .)" \
    '{set: "learned", learnedAt: $at, setCommit: $commit, files: $files}' >"$OUT/set.json"
  git worktree remove --force "$wt"
  log "learn: $(jq -r '.files | length' "$OUT/set.json") skill files on $SET_REF"
}

restore() { [ -n "${SAVED_GRAPH:-}" ] && rm -f "$SAVED_GRAPH"; (cd "$SC" && at "$PINNED") 2>/dev/null || true; }

phase_run() {
  [ -s "$OUT/bases.tsv" ] || { log "run: no bases.tsv; run the setup phase first (free)"; exit 2; }
  cd "$SC"
  SAVED_GRAPH=""
  trap restore EXIT
  local graph=".stangent/graph.sqlite" n key parent file
  bugs | while read -r n key parent file; do
    for side in ${SIDES//,/ }; do
      case "$side" in A|B) ;; *) log "unknown side $side"; exit 2 ;; esac
      local base dest
      base="$(git rev-parse -q --verify "$NS/$side/$key")" || { log "$side $key: no base (setup)"; exit 2; }
      dest="$OUT/$side/$key"
      if [ -f "$dest/agent-run.json" ]; then log "$side $key: already recorded"; continue; fi
      [ -f "$GRAPHS/$n.sqlite" ] || { log "$side $key: no parent graph $GRAPHS/$n.sqlite (parent_graphs.sh)"; exit 2; }
      at "$base"; put_test "$key" "$file"
      cp "$GRAPHS/$n.sqlite" "$graph"
      # The transcripts already there are earlier runs': only this run's are read for the skills it opened.
      mkdir -p ".stangent/fix/$key/transcripts"
      before="$(ls ".stangent/fix/$key/transcripts" 2>/dev/null | sort)"
      log "$side $key (#$n) from ${base:0:10} on ${parent:0:10}, --context files"
      rc=0; "$HERE/plugin/scripts/fix-run.sh" --base "$base" --context files --replace "$key" </dev/null >>"$OUT/run.log" 2>&1 || rc=$?
      # 0 fixed, 1 not fixed: a result. Anything else: stop and keep what's recorded; the same command resumes.
      if [ "$rc" -ne 0 ] && [ "$rc" -ne 1 ]; then log "stopped ($rc) at $side $key: see run.log"; exit "$rc"; fi
      mkdir -p "$dest"
      cp .stangent/fix/"$key"/{agent-run.json,report.md} "$dest/" 2>/dev/null || true
      cp .stangent/fix/"$key"/task-plan.json "$dest/" 2>/dev/null || true
      cp -R .stangent/fix/"$key"/checks "$dest/" 2>/dev/null || true
      # Against the side's own base: the set never shows in the fix, so the judge can't see the side.
      git diff "$base" "stangent/fix-$key" -- . ":(exclude)$file" >"$dest/fix.patch" 2>/dev/null || true
      skills_read "$key" "$before" >"$dest/skills-read.json"
      log "$side $key: $(jq -r '.stop.reason' "$dest/agent-run.json" 2>/dev/null || echo 'no record')"
    done
  done
}

for phase in "${PHASES[@]}"; do
  case "$phase" in
    learn) phase_learn ;;
    setup) phase_setup ;;
    run) phase_run ;;
    score) python3 -I "$HERE/benchmark/tickets/fix_score.py" "$SC" "$TICKETS" --test "$TEST" ${SCORE_ARGS[@]+"${SCORE_ARGS[@]}"} ;;
    *) usage ;;
  esac
done
