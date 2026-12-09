# Phase 7b bar 4, the live run (2026-12-09, D643, D644)

On a public gitlab.com copy of the Sonarr fork, `kokyoung1520/sonarr-7b`, free, through the owner's own `glab` sign-in.
`setup.sh` made the test branches as bar 3's did: `main`, `uat` and `dev` cut from `develop`, a stand-in `deploy` job in
`.gitlab-ci.yml` (runs on uat and main, fails when `bar4/deploy-fail` is in the tree), `ci.testCommand: "true"`,
`release.deployChecks: [deploy]`, `dev` the default branch. `dev` holds REL-1 to REL-3; REL-3 adds `bar4/deploy-fail`.
`run.sh <name> <args>` runs one command in the copy and saves its JSON here.

| Part | What ran | Result |
|---|---|---|
| (a) | `release build REL-1 REL-2 --source dev --to uat`, `release open` (`a-*.json`) | met: MR !1 into uat, the release check as its description, the hidden key, "delete source branch" off |
| (b) | `release open` again (`b-open.json`) | met: !1 `edited`, no second MR |
| (c) | !1 merged through GitLab's API, then `release open --branch release/bar4-uat-1 --to main` (`c-open.json`) | met: MR !3 into main from the same tested branch, "Same branch as tested"; the branch survived the merge |
| (e) | `release status --branch release/bar4-uat-1` (`e-status-unverified.json`) | partly: !1 read as merged by `kokyoung1520` and when; the deploy `running`, since the named job never ran. The passing and failing deploy reads are owed (D644): gitlab.com runs no pipeline until the account is verified, and the owner chose not to. REL-3's release is open as !4 (`e-*-fail.json`), never merged |
| (f) | every open above | met: one records MR, !2 into dev, `edited` or `unchanged` in place each time |

Every pipeline failed at once with GitLab's reason "The pipeline failed due to the user not being verified" (read through
GraphQL's `failureReason`; the REST pipeline and its jobs list say nothing). The test project and its MRs !1–!4 stay on gitlab.com.
