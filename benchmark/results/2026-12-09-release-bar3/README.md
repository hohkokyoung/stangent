# Phase 7b bar 3, the live run (2026-12-09, D640)

On the public fork `hohkokyoung/Sonarr`, free. `setup.sh` made the test branches: `main`, `uat` and `dev` cut from `develop`
with a stand-in `deploy` workflow (passes, or fails when `bar3/deploy-fail` is in the tree), Stangent's trial workflow off,
`ci.testCommand: "true"` (the suite was bar 2's), `release.deployChecks: [deploy]`, and the SDK pin relaxed for this Mac's
.NET 10.0.302. `dev` holds REL-1 to REL-5, one small file each; REL-3 adds `bar3/deploy-fail`.

| Part | What ran | Result |
|---|---|---|
| (a) | `release build REL-1 REL-2 --to uat`, `release open` (`a-*.json`) | met: PR #11 into uat, the release check as its body |
| (b) | `release open` again (`b-open.json`) | met: #11 `edited`, no second PR |
| (c) | `release open --branch release/bar3-uat-1 --to main` (`c-open.json`) | met: PR #13 into main from the same tested branch, after #11 merged |
| (d) | `--branches separate`: REL-4 to uat (#14, merged), `release build --promote … --to main`, open (`d-*.json`) | met: PR #15, "Same changes as tested", uat's record named, main's own commit listed |
| (e) | REL-5 merged (#17), REL-3 merged (#18), `release status --branch … --push --wait 5` (`e-*.json`) | met: `passed` and `failed`, merged by and when, the deploy run linked, records updated |
| (f) | every open and status above | met: one records PR, #12, `unchanged` or `edited` in place each time |
| (g) | `release jira` on the failed deploy (`g-jira-failed.json`) | refused, `deploy_not_passed`, live; posting skipped, owed (D639): the site's Jira needs reactivating |
| (h) | a hotfix pushed on uat, `release back-merge --from uat --into dev`, open (`h-*.json`) | met: PR #16 into dev; later opens into uat list the back-merge command |

GitHub had paused every workflow on the fork ("due to the scale of GitHub Actions usage"); the owner switched them back on.
The first merge (#11) came before that, so its deploy never ran and `release status` kept reading it as running: right for a
named check not started (D637 (5)), bounded by `--wait`.

Found: the hotfix commit picked up `.stangent/releases/` (two build worktrees as gitlinks and their state) through the test
script's `git add -A`. The fork was set up before layer 2 added `.stangent/releases/` to `GitIgnoreLines`, and only `stangent
init` writes those lines. Raised with the owner (`questions.md`).
