#!/bin/bash
# Phase 7b bar 4 (D643): a gitlab.com copy of the Sonarr fork, set up as bar 3's GitHub one was. Usage: setup.sh <user>/<project>
set -euo pipefail
P=${1:?gitlab.com project path, e.g. someone/sonarr-7b}
B=~/stangent-bench/sonarr-7b-gitlab
[ -d "$B" ] || git clone -q --single-branch --branch develop https://github.com/hohkokyoung/Sonarr "$B"
cd "$B"
git checkout -q -B setup origin/develop
git config user.name "Hoh Kok Young"; git config user.email "$(git -C ~/stangent-bench/sonarr-fork config user.email)"
git config commit.gpgsign false
git rm -q --ignore-unmatch .github/workflows/stangent.yml
cat > .gitlab-ci.yml <<'YML'
# Phase 7b bar 4: a stand-in deploy. It runs after a push to uat or main, and fails when bar4/deploy-fail is in the tree.
deploy:
  image: alpine:3.20
  rules:
    - if: '$CI_COMMIT_BRANCH == "uat" || $CI_COMMIT_BRANCH == "main"'
  script:
    - if [ -f bar4/deploy-fail ]; then echo "stand-in deploy failed on purpose"; exit 1; fi; echo "stand-in deploy passed"
YML
# The suite was bar 2's; tickets REL-n; the release settings bar 3 used.
sed -i '' -E 's|^  testCommand: .*|  testCommand: "true"|; s|^  projects: \[\]|  projects: [REL]|' stangent.yaml
cat >> stangent.yaml <<'YML'
release:
  branches: shared
  prod: main
  deployChecks: [deploy]
YML
printf '{\n  "sdk": {\n    "version": "10.0.100",\n    "rollForward": "latestFeature"\n  }\n}\n' > global.json
grep -q '^\.stangent/$' .gitignore || echo ".stangent/" >> .gitignore
git add .gitlab-ci.yml stangent.yaml global.json .gitignore .github
git commit -q -m "Phase 7b bar 4 setup: a stand-in GitLab deploy job, release settings, SDK pin relaxed"
git branch -f main HEAD; git branch -f uat HEAD
git checkout -q -B dev
mkdir -p bar4
echo "one" > bar4/one.txt;  git add bar4; git commit -q -m "REL-1: bar 4 feature one"
echo "two" > bar4/two.txt;  git add bar4; git commit -q -m "REL-2: bar 4 feature two"
echo "fail" > bar4/deploy-fail; git add bar4; git commit -q -m "REL-3: bar 4 feature three (its deploy fails on purpose)"
git log --oneline -5
git remote set-url origin "https://gitlab.com/$P.git"
git push -q origin dev main uat 2>&1 | tail -3
git branch -vv | head
