#!/bin/bash
set -euo pipefail
B=~/stangent-bench/sonarr-7b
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
cat >> stangent.yaml <<'YML'
ci:
  testCommand: "true"
tickets:
  projects: [REL, SONB]
release:
  branches: shared
  prod: main
  deployChecks: [deploy]
  jira:
    status:
      uat: In UAT
      main: Done
YML
printf '{\n  "sdk": {\n    "version": "10.0.100",\n    "rollForward": "latestFeature"\n  }\n}\n' > global.json
grep -q '^\.stangent/' .gitignore || echo ".stangent/" >> .gitignore
git add -A && git commit -q -m "Phase 7b bar 3 setup: a stand-in deploy, Stangent's trial workflow off, release settings, SDK pin relaxed"
git branch -f main HEAD; git branch -f uat HEAD
git checkout -q -b dev
mkdir -p bar3
echo "one" > bar3/one.txt;   git add -A; git commit -q -m "REL-1: bar 3 feature one"
echo "two" > bar3/two.txt;   git add -A; git commit -q -m "REL-2: bar 3 feature two"
echo "fail" > bar3/deploy-fail; git add -A; git commit -q -m "REL-3: bar 3 feature three (its deploy fails on purpose)"
git log --oneline -5
git push -q --force origin main uat dev 2>&1 | tail -2
git branch -vv | head
