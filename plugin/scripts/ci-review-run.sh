#!/usr/bin/env bash
# Phase 7 (D579, D581, D584, D591, phases/7-cicd.md): the review job of a PR push, after its tests passed.
#   stangent ci prepare   builds the map of the base, rebuilds each FSD's truth map against its fresh flows, and reads the AI
#                         sections Stangent's own summary on the PR keeps (.stangent/pr/kept.json): a review of the same
#                         change (GitHub's Re-run, a re-review after a merge) spends nothing.
#   pr-review-run.sh      the Phase 6 review with its AI steps under the cap (--max-cost, else review.maxCost in stangent.yaml),
#                         posted to the PR.
# A passing fault (the network, GitHub or the AI service busy) is retried once; a real error never. One summary line on the
# run's page (GitHub's job summary; printed without one).
#
# usage: ci-review-run.sh --base REF --head SHA --pr N [--max-cost USD | --free]
# --free: the free review only, no AI and no Claude Code needed (CI with no Claude login). `none` (no total cap, D126) is
# refused: unattended CI runs AI only under a cap in dollars (D597).
# Exit: 0 the review posted (or stopped at the cap with what it had), 6 Stangent itself failed (never what the review found).
# env:  STANGENT (default: stangent), CLAUDE (default: claude), GITHUB_STEP_SUMMARY
set -uo pipefail

usage() { sed -n 's/^# usage: //p' "$0" >&2; exit 2; }
BASE=""; HEAD=""; PR=""; MAXCOST=""; FREE=""
while [ $# -gt 0 ]; do
  case "$1" in --base|--head|--pr|--max-cost) [ $# -ge 2 ] || usage ;; esac
  case "$1" in
    --free) FREE=1; shift ;;
    --base) BASE="$2"; shift 2 ;;
    --head) HEAD="$2"; shift 2 ;;
    --pr) PR="$2"; shift 2 ;;
    --max-cost) MAXCOST="$2"; shift 2 ;;
    *) usage ;;
  esac
done
[ -n "$BASE" ] && [ -n "$HEAD" ] && [[ "$PR" =~ ^[1-9][0-9]*$ ]] || usage
if [ "$MAXCOST" = none ]; then
  printf 'ci-review-run: --max-cost none is no total cap; CI runs AI only under a cap in dollars, or --free for none (D597)\n' >&2; exit 2
fi
[ -z "$FREE" ] || [ -z "$MAXCOST" ] || { printf 'ci-review-run: --free and --max-cost do not go together\n' >&2; exit 2; }
export STANGENT="${STANGENT:-stangent}"
HERE="$(cd "$(dirname "$0")" && pwd)"
SHORT="${HEAD:0:10}"

# The line on the run's page; in Actions also an annotation, which every viewer sees (D606). $2: notice (default) or error.
summary() {
  if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then printf '%s\n' "$1" >>"$GITHUB_STEP_SUMMARY"; else printf 'stangent: %s\n' "$1" >&2; fi
  if [ "${GITHUB_ACTIONS:-}" = true ]; then
    local m="${1//%/%25}"; m="${m//$'\r'/%0D}"; m="${m//$'\n'/%0A}"
    printf '::%s title=Stangent review::%s\n' "${2:-notice}" "$m"
  fi
}

# A fault that passes by itself, read from what a step printed (Transient in stangent's own code says the same).
transient() {
  grep -Eiq 'HTTP 5[0-9][0-9]|HTTP 429|rate.?limit|overloaded|\b529\b|timed out|took longer than|ECONNRESET|ETIMEDOUT|Connection reset|Could not resolve host|Temporary failure in name resolution|Service Unavailable|Bad Gateway|Gateway Time-?out' "$1"
}

fault() {
  summary "Review of \`$SHORT\`: Stangent failed ($1). The tests' result stands; this job never blocks a merge." error
  exit 6
}

err="$(mktemp)"; out="$(mktemp)"
trap 'rm -f "$err" "$out"' EXIT

# 1. Prepare: the map, the truth maps, the kept AI sections. Once more on a passing fault.
prep() { $STANGENT ci prepare --base "$BASE" --head "$HEAD" --pr "$PR" >"$out" 2>"$err"; }
if ! prep; then
  if transient "$err" || transient "$out"; then
    printf 'stangent: a passing fault preparing the review; trying once more\n' >&2
    sleep 15
    prep || fault "$(jq -r '.error.message // empty' "$out" 2>/dev/null | head -c 200)"
  else
    cat "$err" >&2
    fault "$(jq -r '.error.message // empty' "$out" 2>/dev/null | head -c 200)"
  fi
fi

# 2. The review, posted. 0 posted, 5 stopped at the cap or a limit (posted with what it had), 1 refused, 125 anything else.
# --free: `stangent pr review --free` alone, the CLI's part with no AI step (D60); else the driver with its AI steps.
args=(--base "$BASE" --head "$HEAD" --pr "$PR" --post)
[ -z "$MAXCOST" ] || args+=(--max-cost "$MAXCOST")
review() { if [ -n "$FREE" ]; then $STANGENT pr review "${args[@]}" --free; else "$HERE/pr-review-run.sh" "${args[@]}"; fi; }
code=0
review >"$out" 2>"$err" || code=$?
if [ "$code" -ne 0 ] && [ "$code" -ne 5 ] && { transient "$err" || transient "$out"; }; then
  printf 'stangent: a passing fault in the review (%s); trying once more\n' "$(grep -Eio 'HTTP 5[0-9][0-9]|HTTP 429|rate.?limit|overloaded|timed out' "$err" | head -1)" >&2
  sleep 30
  code=0
  review >"$out" 2>"$err" || code=$?
fi
cat "$err" >&2
cat "$out"
if [ "$code" -ne 0 ] && [ "$code" -ne 5 ]; then
  fault "$(jq -r '.error.message // empty' "$out" 2>/dev/null | head -c 200) (exit $code)"
fi

# 3. The summary line.
posted="$(jq -r '.result.github.summary // "not posted"' "$out" 2>/dev/null)"
url="$(jq -r '.result.github.url // empty' "$out" 2>/dev/null)"
if [ -n "$(jq -r '.result.kept // empty' "$out" 2>/dev/null)" ]; then
  spend="AI: \$0, its sections kept from the review of the same change"
else
  spend="$(jq -r --arg free "$FREE" '[.result.explain.costUsd, .result.secondRead.costUsd, .result.proof.costUsd, .result.standards.costUsd] | map(select(. != null)) | if length == 0 then (if $free != "" then "AI: not run (the free review: no Claude login)" else "AI: not run (no cost cap set)" end) else "AI: $" + ((add * 100 | round) / 100 | tostring) end' "$out" 2>/dev/null)"
fi
stopped=""; [ "$code" -eq 5 ] && stopped=" Stopped at the cost cap: the parts not reached say so in the review."
summary "Review of \`$SHORT\`: $posted${url:+ ($url)}; $spend.$stopped"
exit 0
