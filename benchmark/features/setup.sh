#!/usr/bin/env bash
# D426 (5)'s free setup (benchmark/features/plan.md, "Setup, per feature"): for each candidate in candidates.tsv, in order,
# until --target of them have passed the pre-checks (spares are taken only while fewer have):
#   seal      a sealed checkout: `git archive <commit>^` unpacked into <root>/<id>/ and committed there as one commit (the
#             feature's commit is in no history an agent can read), the benchmark's SDK pin as its global.json, the
#             app's stangent.yaml beside it (untracked); the key, the commit's diff of its test files, saved as
#             sealed/<id>.patch with its SHA-256 in sealed/manifest.json; the ticket, the GitHub issue's title and body
#             fetched once (tickets/<KEY>/github.json) as a replay fixture (tickets/<KEY>/raw/getJiraIssue.json, type
#             Story), or the commit's subject when there's no issue. Never the commit's body.
#   precheck  on throwaway copies (never the sealed checkout, which must hold no built key): the parent builds; the key
#             applied to the parent fails; the commit's own tests (the key) pass. A candidate failing one is dropped
#             and listed. Verdicts go to precheck.json, counts only.
# Resumes: a sealed candidate is checked against the manifest and not sealed again; a verdict is kept.
#
# usage: setup.sh [--target N] [--only ID,...]
# env:   FEATURES_ROOT (default ~/Projects/stangent-bench/features), FEATURES_LOGS (default ~/Projects/stangent-bench/features-logs: build
#        logs and test results, which name the key's tests: outside this repo and outside every checkout),
#        SONARR_CLONE, KAVITA_CLONE (full-history clones), GH (default gh), BENCH_DOTNET, SDK_PIN, KEYRUN_TIMEOUT
# out:   one line per candidate: <kept|dropped|skipped>\t<id>\t<why>; a summary on stderr
set -euo pipefail

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }
TARGET=10
ONLY=""
while [ $# -gt 0 ]; do
  case "$1" in
    --target) [ $# -ge 2 ] || usage; TARGET="$2"; shift 2 ;;
    --only) [ $# -ge 2 ] || usage; ONLY="$2"; shift 2 ;;
    *) usage ;;
  esac
done

HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
ROOT="${FEATURES_ROOT:-$HOME/Projects/stangent-bench/features}"
LOGS="${FEATURES_LOGS:-$HOME/Projects/stangent-bench/features-logs}"
SONARR_CLONE="${SONARR_CLONE:-$HOME/Projects/stangent-bench/sonarr}"
KAVITA_CLONE="${KAVITA_CLONE:-$HOME/Projects/stangent-bench/kavita-history}"
GH="${GH:-gh}"
SDK_PIN="${SDK_PIN:-$REPO/benchmark/configs/sonarr.global.json}"
SEALED="$HERE/sealed"
MANIFEST="$SEALED/manifest.json"
VERDICTS="$HERE/precheck.json"
BENCH_DOTNET="${BENCH_DOTNET:-$HOME/Projects/stangent-bench/dotnet}"
if [ -x "$BENCH_DOTNET/dotnet" ]; then export DOTNET_ROOT="$BENCH_DOTNET" PATH="$BENCH_DOTNET:$PATH"; fi
# Older candidates target net6.0, which this machine has no runtime for: their test hosts roll forward to the newest
# runtime installed. One that can't is dropped by the pre-check, like any other that won't run.
export DOTNET_ROLL_FORWARD=Major DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 MSBUILDDISABLENODEREUSE=1
KEYRUN=(python3 -I "$HERE/keyrun.py")

case "$ROOT" in "$REPO"|"$REPO"/*) echo "FEATURES_ROOT must be outside this repo" >&2; exit 2 ;; esac
case "$LOGS" in "$REPO"|"$REPO"/*|"$ROOT"|"$ROOT"/*) echo "FEATURES_LOGS must be outside this repo and FEATURES_ROOT" >&2; exit 2 ;; esac
mkdir -p "$ROOT" "$LOGS" "$SEALED"
[ -f "$MANIFEST" ] || echo '{}' >"$MANIFEST"
[ -f "$VERDICTS" ] || echo '{}' >"$VERDICTS"

log() { printf '%s\t%s\n' "$(date -u +%H:%M:%S)" "$*" >&2; }
clone_of() { case "$1" in sonarr) echo "$SONARR_CLONE" ;; kavita) echo "$KAVITA_CLONE" ;; *) return 1 ;; esac; }
gh_repo() { case "$1" in sonarr) echo Sonarr/Sonarr ;; kavita) echo Kareadita/Kavita ;; *) return 1 ;; esac; }
# The key: every file under a test project, by the app's layout.
# Sonarr's test-support projects too (NzbDrone.Test.Common, NzbDrone.Test.Dummy): a key relying on a helper the commit
# changed there would otherwise fail for any implementation.
test_paths() { case "$1" in sonarr) echo ':(glob)src/*Test*/**' ;; kavita) echo ':(glob)API.Tests/**' ;; esac; }
jset() { local f="$1"; shift; local t; t="$(mktemp)"; jq "$@" "$f" >"$t" && mv "$t" "$f"; }

# A git commit nobody's clock or name changes: the sealed checkout is the same whoever seals it.
sealed_git() {
  GIT_AUTHOR_NAME=stangent-bench GIT_AUTHOR_EMAIL=bench@stangent.invalid GIT_COMMITTER_NAME=stangent-bench \
    GIT_COMMITTER_EMAIL=bench@stangent.invalid GIT_AUTHOR_DATE=2000-01-01T00:00:00Z GIT_COMMITTER_DATE=2000-01-01T00:00:00Z \
    git "$@"
}

# The ticket as Atlassian's MCP would have returned it (the replay layout, docs/tickets.md): summary and description
# only, type Story, no comments.
write_ticket() {   # <key> <summary> <description file> <source note>
  local dir="$HERE/tickets/$1/raw"
  mkdir -p "$dir"
  jq -n --arg key "$1" --arg summary "$2" --rawfile body "$3" --arg note "$4" '
    {content: [{type: "text", text: ({data: {id: ($key | ltrimstr("FEAT-")), key: $key, appliedContentFormat: "markdown",
      fields: {issuetype: {name: "Story"}, status: {name: "To Do"}, summary: $summary, description: $body,
        labels: [], versions: [], issuelinks: [], attachment: [], comment: {comments: [], total: 0, maxResults: 0, startAt: 0},
        customFields: {}}}, benchmark: $note} | tojson)}]}' >"$dir/getJiraIssue.json"
}

seal() {   # <id> <app> <commit> <issue> <key>
  local id="$1" app="$2" commit="$3" issue="$4" key="$5" clone dest parent tree sha t body
  clone="$(clone_of "$app")"; dest="$ROOT/$id"
  git -C "$clone" cat-file -e "$commit^{commit}" 2>/dev/null || { echo "no commit $commit in $clone"; return 1; }
  parent="$(git -C "$clone" rev-parse "$commit^")"
  if [ "$(jq -r --arg id "$id" 'has($id)' "$MANIFEST")" = true ]; then
    # Already sealed: the checkout and the key must still be what the manifest says.
    tree="$(git -C "$dest" rev-parse 'HEAD^{tree}' 2>/dev/null || echo none)"
    [ "$tree" = "$(jq -r --arg id "$id" '.[$id].tree' "$MANIFEST")" ] || { echo "$dest isn't the sealed checkout the manifest names"; return 1; }
    [ "$(shasum -a 256 "$SEALED/$id.patch" | cut -d' ' -f1)" = "$(jq -r --arg id "$id" '.[$id].keySha256' "$MANIFEST")" ] \
      || { echo "sealed/$id.patch changed since it was sealed"; return 1; }
    return 0
  fi
  # Never over something already there: a leftover is the owner's to look at and remove (nothing is deleted here).
  [ ! -e "$dest" ] || { echo "$dest exists but isn't in the manifest: look at it and remove it by hand"; return 1; }
  # The ticket and the key first, so a failure there leaves no checkout behind and a second run tries again.
  body="$(mktemp)"
  if [ "$issue" != - ]; then
    t="$HERE/tickets/$key/github.json"
    if [ ! -f "$t" ]; then
      mkdir -p "$(dirname "$t")"
      $GH issue view "$issue" -R "$(gh_repo "$app")" --json number,title,body,url >"$t.part" || { rm -f "$t.part" "$body"; echo "gh couldn't fetch issue $issue"; return 1; }
      mv "$t.part" "$t"
    fi
    jq -r '.body // ""' "$t" >"$body"
    write_ticket "$key" "$(jq -r .title "$t")" "$body" "github issue $(gh_repo "$app")#$issue"
  else
    : >"$body"
    write_ticket "$key" "$(git -C "$clone" log -1 --format=%s "$commit" | sed -E 's/^New: *//')" "$body" "the commit's subject (no issue)"
  fi
  rm -f "$body"
  git -C "$clone" diff --binary "$parent" "$commit" -- "$(test_paths "$app")" >"$SEALED/$id.patch"
  [ -s "$SEALED/$id.patch" ] || { rm -f "$SEALED/$id.patch"; echo "the commit changes no test file"; return 1; }
  sha="$(shasum -a 256 "$SEALED/$id.patch" | cut -d' ' -f1)"

  mkdir -p "$dest"
  git -C "$clone" archive "$parent" | tar -x -C "$dest"
  cp "$SDK_PIN" "$dest/global.json"
  ( cd "$dest"
    git init -q
    printf '.stangent/\nstangent.yaml\n' >>.git/info/exclude
    git add -A -f
    sealed_git commit -q -m "$id: the code before the feature (benchmark/features/setup.sh)" )
  sed "s|{replay}|$HERE/tickets|" "$HERE/configs/$app.yaml" >"$dest/stangent.yaml"

  tree="$(git -C "$dest" rev-parse 'HEAD^{tree}')"
  jset "$MANIFEST" --arg id "$id" --arg app "$app" --arg commit "$commit" --arg parent "$parent" --arg issue "$issue" \
    --arg key "$key" --arg tree "$tree" --arg sealed "$(git -C "$dest" rev-parse HEAD)" --arg sha "$sha" \
    --argjson counts "$("${KEYRUN[@]}" count "$SEALED/$id.patch")" \
    '.[$id] = {app: $app, commit: $commit, parent: $parent, issue: $issue, key: $key, checkout: $id, tree: $tree,
               sealedCommit: $sealed, keySha256: $sha, keyCounts: $counts}'
  log "$id sealed: $dest, key $(jq -r --arg id "$id" '.[$id].keyCounts | "\(.files) files, \(.keyTestLines) added test lines"' "$MANIFEST")"
}

precheck() {   # <id> <app> <commit>
  local id="$1" app="$2" commit="$3" clone work out parent_dir commit_dir b k c why
  clone="$(clone_of "$app")"
  work="$LOGS/$id/work"; out="$LOGS/$id"
  # A copy left by a killed run may hold a built key: removed before and after (it's this script's own, never the owner's).
  rm -rf "$work"; mkdir -p "$work"
  parent_dir="$work/parent"; commit_dir="$work/commit"
  git clone -q "$ROOT/$id" "$parent_dir"
  # No remote, as in the sealed checkout: Sonarr's SourceLink refuses a file:// origin as a host.
  git -C "$parent_dir" remote remove origin
  cp "$ROOT/$id/global.json" "$parent_dir/global.json"
  mkdir -p "$commit_dir"
  git -C "$clone" archive "$commit" | tar -x -C "$commit_dir"
  cp "$SDK_PIN" "$commit_dir/global.json"
  log "$id: building the parent, then the key on it; the commit beside it"
  ( "${KEYRUN[@]}" build "$parent_dir" "$app" "$out/parent-build.json" --names-from "$SEALED/$id.patch" >/dev/null
    if [ "$(jq -r .result "$out/parent-build.json")" = built ]; then
      "${KEYRUN[@]}" run "$parent_dir" "$app" "$out/parent-key.json" --patch "$SEALED/$id.patch" >/dev/null
    fi ) &
  "${KEYRUN[@]}" run "$commit_dir" "$app" "$out/commit-key.json" --names-from "$SEALED/$id.patch" >/dev/null || true
  wait || true
  rm -rf "$work"
  b="$(jq -r '.result // "none"' "$out/parent-build.json" 2>/dev/null || echo none)"
  k="$(jq -r '.result // "none"' "$out/parent-key.json" 2>/dev/null || echo none)"
  c="$(jq -r '.result // "none"' "$out/commit-key.json" 2>/dev/null || echo none)"
  why=""
  if [ "$b" != built ]; then why="the parent doesn't build ($b)"
  elif [ "$k" != failed ] && [ "$k" != compile-error ]; then why="the key doesn't fail on the parent ($k)"
  elif [ "$c" != passed ]; then why="the key doesn't pass on the commit ($c)"; fi
  jset "$VERDICTS" --arg id "$id" --arg why "$why" \
    --argjson build "$(cat "$out/parent-build.json" 2>/dev/null || echo null)" \
    --argjson parentKey "$(cat "$out/parent-key.json" 2>/dev/null || echo null)" \
    --argjson commitKey "$(cat "$out/commit-key.json" 2>/dev/null || echo null)" \
    '.[$id] = {kept: ($why == ""), why: (if $why == "" then null else $why end), parentBuild: $build, keyOnParent: $parentKey, keyOnCommit: $commitKey}'
}

kept_count() { jq '[.[] | select(.kept)] | length' "$VERDICTS"; }

grep -v '^#' "$HERE/candidates.tsv" | while IFS=$'\t' read -r id app commit issue key role; do
  [ -n "$id" ] || continue
  if [ -n "$ONLY" ] && [[ ",$ONLY," != *",$id,"* ]]; then continue; fi
  if [ "$(jq -r --arg id "$id" 'has($id)' "$VERDICTS")" = true ]; then
    printf '%s\n' "$(jq -r --arg id "$id" '.[$id] | if .kept then "kept" else "dropped" end' "$VERDICTS")"$'\t'"$id"$'\t'"$(jq -r --arg id "$id" '.[$id].why // "already checked"' "$VERDICTS")"
    continue
  fi
  if [ -z "$ONLY" ] && [ "$(kept_count)" -ge "$TARGET" ]; then printf 'skipped\t%s\t%s already kept\n' "$id" "$TARGET"; continue; fi
  if ! why="$(seal "$id" "$app" "$commit" "$issue" "$key" 2>&1)"; then
    # Not recorded: the next run tries again (a refusal says what to do first).
    printf 'dropped\t%s\tnot sealed: %s\n' "$id" "$(tail -n 1 <<<"$why")"
    continue
  fi
  [ -z "$why" ] || printf '%s\n' "$why" >&2
  precheck "$id" "$app" "$commit"
  printf '%s\t%s\t%s\n' "$(jq -r --arg id "$id" '.[$id] | if .kept then "kept" else "dropped" end' "$VERDICTS")" "$id" "$(jq -r --arg id "$id" '.[$id].why // ""' "$VERDICTS")"
done

log "kept $(kept_count) of $(jq 'length' "$VERDICTS") checked (target $TARGET)"
jq -r 'to_entries[] | select(.value.kept | not) | "  dropped \(.key): \(.value.why)"' "$VERDICTS" >&2
