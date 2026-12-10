#!/bin/bash
# Phase 7b bar 3 (g), the live tracker post on YouTrack (D639, D642): bar 3's fork setup (2026-12-09-release-bar3/setup.sh)
# with the tickets keyed to the owner's YouTrack DEMO project. DEMO-21..23 are throwaway tickets made for this run.
set -euo pipefail
B=~/stangent-bench/sonarr-7b-yt
rm -rf "$B"
git clone -q --filter=blob:none --branch develop https://github.com/hohkokyoung/Sonarr "$B"
cd "$B"
git config user.name "Hoh Kok Young"; git config user.email "$(git -C ~/stangent-bench/sonarr-fork config user.email)"
git config commit.gpgsign false
git rm -q .github/workflows/stangent.yml
mkdir -p .github/workflows
cat > .github/workflows/deploy.yml <<'YML'
# Phase 7b bar 3: a stand-in deploy. It runs after a push to uat or main, and fails when bar3/deploy-fail is in the tree.
name: deploy
on:
  push:
    branches: [uat, main]
jobs:
  deploy:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - run: if [ -f bar3/deploy-fail ]; then echo "stand-in deploy failed on purpose"; exit 1; fi; echo "stand-in deploy passed"
YML
python3 - <<'PY'
import re
s = open("stangent.yaml").read()
s = s.replace("adapters:\n  tickets: \n", "adapters:\n  tickets: youtrack\n", 1)
s = s.replace("tickets:\n  site: \n", "tickets:\n  site: kokyoung.youtrack.cloud\n", 1)
s = s.replace("  projects: []\n", "  projects: [DEMO]\n", 1)
s = re.sub(r"(?m)^ci:\n  testCommand:.*$", 'ci:\n  testCommand: "true"', s)
# uat's status is one DEMO's State field doesn't have, so it is listed as unreachable; main's is Done.
s += "release:\n  branches: shared\n  prod: main\n  deployChecks: [deploy]\n  jira:\n    status:\n      uat: In UAT\n      main: Done\n"
open("stangent.yaml", "w").write(s)
PY
printf '{\n  "sdk": {\n    "version": "10.0.100",\n    "rollForward": "latestFeature"\n  }\n}\n' > global.json
grep -q '^\.stangent/' .gitignore || echo ".stangent/" >> .gitignore
git add -A && git commit -q -m "Phase 7b bar 3 (g) setup: a stand-in deploy, tickets on YouTrack DEMO, release settings, SDK pin relaxed"
git branch -f main HEAD; git branch -f uat HEAD
git checkout -q -b dev
mkdir -p bar3
echo "one" > bar3/one.txt;      git add -A; git commit -q -m "DEMO-21: tracker test feature one"
echo "two" > bar3/two.txt;      git add -A; git commit -q -m "DEMO-22: tracker test feature two"
echo "fail" > bar3/deploy-fail; git add -A; git commit -q -m "DEMO-23: tracker test feature three (its deploy fails on purpose)"
git log --oneline -4
git push -q --force origin main uat dev 2>&1 | tail -2
