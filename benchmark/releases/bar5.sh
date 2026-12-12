#!/bin/bash
# Phase 7b bar 5 (D630, D647): the AI steps on bar 3's releases. Paid, asked first; nothing is pushed.
#   bar5.sh <out dir> [the whole run's cap, default 2]
# A local clone of bar 3's fork setup (~/Projects/stangent-bench/sonarr-7b: main, uat, dev with REL-1 to REL-5). Bar 3's tickets give
# the words but no choice, so two choices are planted on dev, each a real one code finds: REL-6 adds a string extension and
# REL-7 calls it (a dependency finding, "added", when REL-7 goes without REL-6), and REL-8 changes README.md's first line,
# which a hotfix on uat changed too (a conflict).
#   Release 1: REL-7, REL-9 (a small change of its own) → advice on the finding → REL-7 held back → built → the words.
#   Release 2: REL-8 → stops on the conflict with a hotfix on main and uat → advice (what each side does, a recommendation) →
#   the ticket's version taken →
#   built → the words. Each release's cap is half the run's.
# Then score.py reads the records: every kept sentence cites a changed line, every recommendation names an offered choice and
# cites a line of its commits, no release over its cap, the run under its cap.
set -euo pipefail
OUT="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
CAP="${2:-2}"
HERE="$(cd "$(dirname "$0")" && pwd)"
DRIVER="$HERE/../../plugin/scripts/release-run.sh"
export STANGENT="${STANGENT:-stangent}"
SRC=~/Projects/stangent-bench/sonarr-7b
B=~/Projects/stangent-bench/sonarr-7b-bar5
EACH="$(awk -v c="$CAP" 'BEGIN { printf "%.2f", c / 2 }')"
mkdir -p "$OUT"
st() { $STANGENT "$@"; }

rm -rf "$B"
# Bar 3's branches as pushed to the fork (main, uat, dev), read only: this run never pushes.
git clone -q --filter=blob:none "$(git -C "$SRC" remote get-url origin)" "$B"
cd "$B"
git remote set-url --push origin no-push
git config user.name "Bench"; git config user.email "bench@example.invalid"; git config commit.gpgsign false
git checkout -q -B main origin/main; git checkout -q -B uat origin/uat; git checkout -q -B dev origin/dev
# The agents' model, in the checkout only (D161: no default).
sed -i '' -e 's/^  model: *$/  model: claude-sonnet-5-5/' -e 's/^  effort: *$/  effort: medium/' stangent.yaml
git update-index --assume-unchanged stangent.yaml

# The planted choices.
F=src/NzbDrone.Common/Extensions/StringExtensions.cs
perl -0pi -e 's/(        public static string NullSafe\(this string target\)\n)/        public static string ShoutBar5(this string text)\n        {\n            return text.ToUpperInvariant() + "!";\n        }\n\n$1/' "$F"
git add "$F"; git commit -q -m "REL-6: bar 5, a louder greeting helper"
cat > src/NzbDrone.Common/Bar5Greeter.cs <<'CS'
using NzbDrone.Common.Extensions;

namespace NzbDrone.Common
{
    public static class Bar5Greeter
    {
        public static string Greet(string name)
        {
            return ("hello " + name).ShoutBar5();
        }
    }
}
CS
git add -A src; git commit -q -m "REL-7: bar 5, greet people loudly"
first="$(head -n 1 README.md)"
{ echo "$first (dev's wording, REL-8)"; tail -n +2 README.md; } > README.tmp && mv README.tmp README.md
git commit -q -am "REL-8: bar 5, reword the README's title"
cat > src/NzbDrone.Common/Bar5Farewell.cs <<'CS'
namespace NzbDrone.Common
{
    public static class Bar5Farewell
    {
        public static string Bye(string name)
        {
            return "goodbye " + name;
        }
    }
}
CS
git add -A src; git commit -q -m "REL-9: bar 5, say goodbye"
# The hotfix on prod and on uat: shared release branches are cut from main (release.prod), so the clash is there.
for t in main uat; do
  git checkout -q "$t"
  { echo "$first (hotfixed on $t)"; tail -n +2 README.md; } > README.tmp && mv README.tmp README.md
  git commit -q -am "Hotfix REL-31: bar 5, the README's title on $t"
done
git checkout -q dev

# Release 1: a dependency finding.
st release plan REL-7 REL-9 --source dev --to uat > "$OUT/plan1.json"
"$DRIVER" advise --plan "$OUT/plan1.json" --max-cost "$EACH" > "$OUT/advise1.json" 2> "$OUT/advise1.log" || true
st release build --plan "$OUT/plan1.json" --to uat --hold REL-7="bar 5: waits for REL-6" --max-cost "$EACH" --branch release/bar5-1 --date 2026-12-10 > "$OUT/build1.json" || true
"$DRIVER" explain --branch release/bar5-1 > "$OUT/explain1.json" 2> "$OUT/explain1.log" || true

# Release 2: a conflict.
st release build REL-8 --source dev --to uat --max-cost "$EACH" --branch release/bar5-2 --date 2026-12-10 > "$OUT/build2.json" || true
"$DRIVER" advise --branch release/bar5-2 > "$OUT/advise2.json" 2> "$OUT/advise2.log" || true
st release show --branch release/bar5-2 --format md > "$OUT/conflict2.md" || true
st release continue --take ticket --branch release/bar5-2 > "$OUT/continue2.json" || true
"$DRIVER" explain --branch release/bar5-2 > "$OUT/explain2.json" 2> "$OUT/explain2.log" || true

cp specs/releases/uat/*.json specs/releases/uat/*.md "$OUT/" 2>/dev/null || true
python3 "$HERE/score_bar5.py" "$B" "$OUT" "$CAP" | tee "$OUT/score.json"
