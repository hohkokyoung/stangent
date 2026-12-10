# Phase 7b bar 3 (g), the live tracker post on YouTrack (2026-12-10, D652)

The post D639 left owed, made on the owner's YouTrack Cloud (`kokyoung.youtrack.cloud`, project DEMO) instead of Jira (D642),
on the owner's yes ("Yes, run it"). Free: no AI step. No code change was needed: `release jira` posts through the tracker
adapter (`Trackers.Open`), so `adapters.tickets: youtrack` is enough.

**Setup** (`setup.sh`): bar 3's fork setup on the public fork `hohkokyoung/Sonarr`, with the tickets keyed to DEMO.
DEMO-21, DEMO-22 and DEMO-23 are throwaway tickets made for this run through Stangent's own YouTrack client (summary
"Stangent release test 1–3", all in To do). `release.jira.status` maps `uat` to "In UAT", a value DEMO's State field doesn't
have, so the uat release lists it as unreachable; `main` maps to "Done". DEMO's State values: To do, In Progress, Done.

| Step | What ran | Result |
|---|---|---|
| a | `release build DEMO-21 DEMO-22 --to uat --branch release/yt-uat-pass`, `release open` (`a-*.json`) | PR #19 into uat; the ticket titles read from YouTrack |
| b | `release build DEMO-23 … --branch release/yt-uat-fail`, `release open` (`b-*.json`) | PR #20 into uat; `bar3/deploy-fail` in its tree |
| c | #19 and #20 merged; `release status --push --wait 5` (`c-status.json`) | #19 `passed`, #20 `failed` |
| d | `release jira --branch release/yt-uat-fail`, and with `--post` (`d-*.json`) | both refused, `deploy_not_passed`; nothing shown, nothing posted |
| e | `release jira --branch release/yt-uat-pass` (`e-jira-uat-show.json`) | DEMO-21, DEMO-22: a comment each; "In UAT is unreachable from To do (its workflow offers In Progress, Done): listed, not moved" |
| e | `--post` (`e-jira-uat-post.json`) | comments 7-3, 7-4 posted; 0 moves |
| e | `--post` again (`e-jira-uat-repost.json`) | refused, `already_posted` |
| f | the tickets read back from YouTrack (`f-youtrack-after-uat.json`) | each comment there under the owner's login (`admin`); every state still To do; DEMO-23 untouched |
| g | `release open --branch release/yt-uat-pass --to main` (`g-open-main.json`) | PR #21 into main, the same tested branch |
| h | #21 merged; `release status --branch release/yt-uat-pass --push --wait 6` (`h-status-main.json`) | `passed` |
| i | `release jira … --to main` (`i-jira-main-show.json`) | DEMO-21, DEMO-22: a comment, To do → Done (with the note that YouTrack's workflow may still refuse at `--post`) |
| i | `--post` (`i-jira-main-post.json`), then again (`i-jira-main-repost.json`) | comments 7-5, 7-6 and both moves made; the second refused, `already_posted` |
| j | the tickets read back from YouTrack (`j-youtrack-after-main.json`) | DEMO-21, DEMO-22 Done, two comments each; DEMO-23 To do, no comment |

Each release record on `stangent/releases` (records PR #12) keeps what was posted: by whom, when, each comment's id and move.

**Found, not fixed:**
- The summary says "under Hoh Kok Young's Jira login" and the help text "through Atlassian's MCP" while posting to YouTrack
  (YT.1, seen live).
- `release jira` without `--post` on a release already told still shows the list and saves it as if it could be posted
  (`e-jira-uat-reshow.json`); only `--post` says `already_posted`. YT.3.
- `release status` still lists bar 3's old records on the fork (#11, #14 "running", #13, #15, #16 open): known since D640, D651.

Test PRs #19–#21 stay on the public fork; DEMO-21..23 stay in YouTrack (safe to delete).
