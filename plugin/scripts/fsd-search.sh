# Shared by fsd-review-run.sh and fsd-sentences-run.sh (D802): one call of an agent that reads the repo's source for the FSD.
#
# Needs $STANGENT, $CLAUDE, $DOC, $AI_MODEL, $AI_EFFORT, $REVIEW_SETTINGS and $UNTRUSTED_RULE (ai-run.sh), all exported.

# One call: the input file goes in on stdin (it may not read stangent's folder), it searches a throwaway git
# worktree of HEAD under stangent's limits with the repo folder swapped for the same folder in the worktree; it reads the
# FSD and writes its answer in a throwaway folder (D401), and the answer is copied where the step wants it.
fsd_search() {   # <step> <usage file> <label for its messages> <transcript path, up to the time>
  local step="$1" usage="$2" label="$3" kept="$4" out input limits transcript root prefix dir tmp="" io allowed=() denied=() f heading
  out="$(jq -r '.result.next.output' <<<"$step")"
  # The agent the step names: the reviewer, the lister after it in the same run (D404), or the sentence checker (D802).
  local agent
  agent="$(jq -r '.result.next.agent // "stangent-fsd-reviewer"' <<<"$step")"
  limits="$(jq -c '.result.next.limits' <<<"$step")"
  root="$(jq -r '.root' <<<"$limits")"
  dir="$PWD"
  if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
    prefix="$(git rev-parse --show-prefix)"
    tmp="$(cd "$(mktemp -d)" && pwd -P)"
    # At the commit the run was prepared on, which the checks hold its evidence to.
    if ! git worktree add --detach -q "$tmp/repo" "$(jq -r '.commit // "HEAD"' <<<"$limits")" 2>"$tmp/error"; then
      printf 'error\t%s\t%s\tno worktree for the reviewer: %s\n' "$DOC" "$label" "$(head -c 300 "$tmp/error" | tr '\n' ' ')" >&2
      rm -rf "$tmp"; : >"$usage"; return 0
    fi
    trap 'git worktree remove --force "'"$tmp"'/repo" >/dev/null 2>&1; rm -rf "'"$tmp"'"; trap - INT TERM' INT TERM
    dir="$tmp/repo/${prefix%/}"; dir="${dir%/}"
    if [ ! -d "$dir" ]; then
      printf 'error\t%s\t%s\tthe repo folder %s is not in what git tracks, so the reviewer has nothing to read\n' "$DOC" "$label" "${prefix:-.}" >&2
      git worktree remove --force "$tmp/repo" >/dev/null 2>&1; rm -rf "$tmp"; trap - INT TERM
      : >"$usage"; return 0
    fi
    # Rules name the folder as //<absolute path> (D89): the worktree's, from here on.
    limits="$(jq -c --arg root "$root" --arg wt "/$dir" 'walk(if type == "string" then (if startswith("Read(" + $root) then "Read(" + $wt + ltrimstr("Read(" + $root) else . end) else . end)' <<<"$limits")"
  fi
  while IFS= read -r f; do allowed+=("$f"); done < <(jq -r '.allowedTools[]' <<<"$limits")
  while IFS= read -r f; do denied+=("$f"); done < <(jq -r '.disallowedTools[]?' <<<"$limits")
  # D401: the FSD is a file the reviewer reads and its answer a file it writes, both in a throwaway folder outside the
  # repo it searches; it may read that folder and write only there.
  local fsdsrc
  fsdsrc="$(jq -r '.result.next.prompt' <<<"$step" | sed -n 's/^FSD: //p')"
  if [ -z "$fsdsrc" ] || [ ! -f "$fsdsrc" ]; then
    printf 'error\t%s\t%s\tno FSD file for the reviewer (%s); prepare the run again with --again\n' "$DOC" "$label" "${fsdsrc:-none named}" >&2
    [ -z "$tmp" ] || { git worktree remove --force "$tmp/repo" >/dev/null 2>&1; rm -rf "$tmp"; trap - INT TERM; }
    : >"$usage"; return 0
  fi
  io="$(cd "$(mktemp -d)" && pwd -P)"
  cp "$fsdsrc" "$io/fsd.md"
  # D403: code's checklist of screens and controls in scope, a file beside the FSD when the run has one.
  local listsrc
  listsrc="$(jq -r '.result.next.prompt' <<<"$step" | sed -n 's/^Checklist: //p')"
  if [ -n "$listsrc" ]; then
    if [ ! -f "$listsrc" ]; then
      printf 'error\t%s\t%s\tno checklist file for the reviewer (%s); prepare the run again with --again\n' "$DOC" "$label" "$listsrc" >&2
      [ -z "$tmp" ] || { git worktree remove --force "$tmp/repo" >/dev/null 2>&1; rm -rf "$tmp"; trap - INT TERM; }
      rm -rf "$io"; : >"$usage"; return 0
    fi
    cp "$listsrc" "$io/checklist.md"
  fi
  # It may read the folder and write only its answer.
  allowed+=("Read(/$io/**)" "Edit(/$io/output.json)")
  input=""
  while IFS=$'\t' read -r heading f; do
    # The input is the prompt itself; a retry's previous attempt and what to fix follow under their own headings.
    if [ "$heading" = "Input" ]; then input+="$(cat "$f")"$'\n\n'; else input+="# $heading"$'\n\n'"$(cat "$f")"$'\n\n'; fi
  done < <(jq -r '.result.next.prompt' <<<"$step" | grep -E ': \.stangent/' | grep -v '^Write' | grep -v '^FSD:' | grep -v '^Checklist:' | sed -E 's/^(.*): (\.stangent\/.*)$/\1\t\2/')
  input="${input//\{\{FSD_FILE\}\}/$io/fsd.md}"
  input="${input//\{\{OUTPUT_FILE\}\}/$io/output.json}"
  input="${input//\{\{CHECKLIST_FILE\}\}/$io/checklist.md}"
  mkdir -p "$(dirname "$kept")"
  transcript="$PWD/$kept-$(date +%Y%m%d-%H%M%S).jsonl"
  rm -f "$out"
  (
    # The worktree goes when this call ends; the answer folder stays for the copy below, and goes too on an interrupt.
    if [ -n "$tmp" ]; then trap 'git worktree remove --force "'"$tmp"'/repo" >/dev/null 2>&1; rm -rf "'"$tmp"'"' EXIT; fi
    trap '[ -z "'"$tmp"'" ] || { git worktree remove --force "'"$tmp"'/repo" >/dev/null 2>&1; rm -rf "'"$tmp"'"; }; rm -rf "'"$io"'"' INT TERM
    printf '%s' "$input" | (cd "$dir" && STANGENT_WRITE_DIR="$io" $CLAUDE -p --model "$AI_MODEL" --effort "$AI_EFFORT" --tools "$(jq -r '.tools' <<<"$limits")" --allowedTools "${allowed[@]}" \
      ${denied[@]+--disallowedTools "${denied[@]}"} --permission-mode "$(jq -r '.permissionMode' <<<"$limits")" \
      --setting-sources "" --settings "$REVIEW_SETTINGS" --strict-mcp-config --disable-slash-commands --no-session-persistence \
      --max-turns "$(jq -r '.maxTurns' <<<"$limits")" --max-budget-usd "$(jq -r '.maxBudgetUsd' <<<"$limits")" \
      --output-format stream-json --verbose \
      --append-system-prompt "$UNTRUSTED_RULE You are one of stangent's AI steps: the $agent. Your prompt holds your instructions, where the FSD (and for the lister, the checklist) is and where to write your answer, and on a retry your previous attempt and what to fix. The repo is your current folder. Write the JSON to the file your instructions name.") \
      >"$transcript" 2>"$usage.err" || true
  )
  cp "$transcript" "$usage.raw" 2>/dev/null || true
  [ -n "$tmp" ] && trap - INT TERM
  jq -c 'select(.type == "result")' "$transcript" 2>/dev/null | tail -n 1 >"$usage" || true
  # The answer is the file it wrote, also when it hit its own cap after writing it.
  [ -s "$io/output.json" ] && cp "$io/output.json" "$out"
  rm -rf "$io"
}

export -f fsd_search
