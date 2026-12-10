# Improvements

**Ideas not decided yet.** The file an item sits in is its status (D134): not decided here, decided and unbuilt on [`roadmap.md`](roadmap.md), built or rejected in [`improvements-done.md`](improvements-done.md). When its state changes, the item moves, in the same turn as the decision or the work behind it.

Sections keep their numbers in both files, so "§6" means the same section in either. Each note says what's there today and what's recommended. Nothing here is a commitment.

## 1. Explaining how the app works today

- Pages follow how people use the app. Journeys are cut by step ("what happens at step 4" lives in one place), alongside list, report and admin pages. The team switched to this after a pilot.  
  *Pages are per screen and endpoint today (D54, D63). Decided by D144: pages stay, with workflow files on top. J.1 adds the order without changing the pages.*
- Shared behaviour is written once (lifecycles, shared steps) and linked. Feature pages only describe what's different.  
  *Shared components and endpoints have their own pages. Lifecycles and shared steps don't. Recommend: decide with the page shape.*
- Adapters for the actual stack: Playwright tests, Svelte screens, Razor pages, .NET code and SQL seed data.  
  *.NET, Angular and React are in. Playwright is used for bug proof (D86), and existing specs now link to screens in the graph as evidence of strength `read` (1.2, D115). Razor is a blind spot (D65). Svelte is out until a repo needs it (D31). No SQL seed data. Recommend: the rest when a repo needs them.*
- Runs are reproducible, and that was measured. A fresh session with no access to the first run found 9 of 10 key findings again. Runs are compared by the code lines they cite and their wording, not by id.  
  *"Repeatable" measures cache reuse only (D57, D79). Recommend: do.*
- Layer 4 pages say which data a screen shows, not only its labels: a layer 2 fact for a value bound into markup (React `{series.year}`, `<HeartRating rating={ratings.value}>`, Angular `{{ }}`, Razor `@Model.X`) as "shows the field `Year`", carried by flows as a shows item.  
  *Parked by D252: pages use only the texts flows already hold. New layer 2 and 3 work on three stacks plus a fresh check. Recommend: decide after pilot readers say whether pages miss what a screen shows.*

## 2. Keeping that knowledge current

- Changed code that no page covers is listed as new work, so it isn't silently missed.  
  *`spec stale` lists new and removed pages only. Recommend: do, small.*
- Every reference is stamped with the exact code it describes: commit and branch, per repo for apps split over several repos (`BUILT_FROM.json`).  
  *Each page records its commit and input hash. One repo only (D4). Recommend: reopen D4 only if a real target is split across repos.*

## 3. Bringing the Word FSD in

- Handles messy real-world Word files:
   - merged table cells expanded  
     *A cell merged down rows repeats its value and is listed (D116). A cell merged across columns still leaves blanks, not its value.*
- Open Word review comments become questions for the BA.  
  *Each comment is listed with its author, section and open or resolved state, in a fixed shape (D116). **Not done:** becoming questions. 2.5 didn't build it.*

## 4. Stable section ids across FSD versions

- Proven on a real version change: 294 sections unchanged, 27 modified, 25 added, 14 moved, with no open decisions. Matching took half a second.  
  *No real version change yet. It needs a document with two versions (D56). A planted edit of Sonarr's FSD found all it planted: a check of the rules, not this.*
- Mistakes were fixed and locked in. The matcher's three first-run errors each got a design fix and a test, and the reviewed result is pinned as a regression check.  
  *A reviewed pair is pinned (2.2). There's been no real first run to learn from yet.*

## 5. BAs changing the FSD, with approval

- BAs describe changes in plain words. Claude edits through the tool, and direct file edits are blocked so ids and numbering stay correct.  
  *Conflicts with D52 (the FSD is written outside Stangent). Recommend: decide after results, and first settle whether BAs have Claude Code.*
- BAs never touch git. Branches, commits and merge requests happen behind the scenes.  
  *D99 has BAs ticking boxes in a PR, and D12 has a dashboard in Phase 8. Decide with the BA workflow.*
- Each BA has their own branch, and every edit is a commit, so nothing is lost.  
  *Decide with the BA workflow.*
- Done is one step. It opens the merge request.  
  *Decide with the BA workflow.*
- The lead BA sees each change marked up and approves or sends it back with a note.  
  *D99 decided approval by tick boxes in a spec-only PR, not built. No send-back flow.*
- Approval safety rules:
   - you can't approve your own change (a one-BA app is the recorded exception)  
     *Not in Stangent. Decide with the BA workflow.*
   - an approval never overwrites a section that changed after it was reviewed  
     *A decision drops back when its quote changes (D58). Nothing blocks a merge.*
   - approving always asks for confirmation  
     *Decide with the BA workflow.*
- Every approved change is a commit on `main` recording who asked, who approved and which sections changed: a full audit trail.  
  *`decided_by` comes from git, never typed (D58). "Who asked" isn't recorded.*
- Clashes between BAs are handled: keep mine, take theirs, or combine.  
  *Decide with the BA workflow.*
- One command tells each person what's next. A note at session start says what's waiting on them.  
  *`/stangent:status` shows the store only. Recommend: do, with the BA workflow.*
- One-line installer for PMs, with the whole team pinned to one version and offered updates.  
  *"Installable for others" isn't placed (D1). A self-contained build ran with no .NET. Recommend: do when BAs become users.*

## 6. Checking the FSD against the app

- Two ways to check: against the code, or against the reference for BAs who don't have the code.  
  *Pages only today. Recommend: test against the code first (D99's "bigger option").*
- A per-chapter report of findings by result and severity, plus a count of FSD rules with no test, for QA. Still to do: `trace check` lists ids and severity, with no per-chapter view.  
  *Bulk approval works per chapter, but there's no report. Tests carrying ids are Phase 5. **Not done:** 2.5 didn't build it. Recommend: do after severity.*
- Trial result: every finding built on a correct reference page was right (12 of 12).  
  *A result, not a feature. Stangent's own: 44% false alarms (D99). The two aren't comparable.*

## 7. Engineering discipline

- When a change touches shared code, a separate agent writes regression tests for the behaviours it may affect, never
  touching production code (from an outside write-up on AI-assisted PR governance, D564).  
  *Today the review only points at the gap ("critical behaviour changed with no real test"). It writes code, so it needs its
  own design and checks. Recommend: decide after Phase 7.*

- Every requirement is traced to a test. The build fails if a scenario has no test, or a test names no scenario.  
  *Tests carrying ids in target projects are decided for Phase 5 (D10). Not done for Stangent's own code. Recommend: decide with Phase 5.*
- The test suite is strong: a 90% coverage floor, tests against real tools (git, pandoc, Office files) and end-to-end ingest tests.  
  *Real git and Office files are used. Coverage is measured now (`scripts/coverage.sh`: 69.7% of lines, 2026-11-04) and recorded in `phases/0-foundation.md`. No floor yet: the owner's call (D28).*
- Hooks never block Claude, and that is tested.  
  *The plugin has no hooks. Applies only if we add some.*
  *Since: T.8 added `read-only-hook.sh` (D126).*
- The fixer finds the whole cause, not just the place the failing test points at: when the flaw it fixes has a twin (a second validator, the input that also clamps, the state that also needs setting), the fix covers both.  
  *Seen in three gates: D359's and D435's 3 partial fixes of 12 backend bugs, and D441's 3 of 5 screen bugs, the same on both sides each time; skills in the input changed none of them (D435, D441). Recommend: decide how before the next fix-loop measurement; e.g. a step after green that asks where else the same cause lives, checked against the graph.*

- Picked tests on Microsoft.Testing.Platform: `ci tests` writes that runner's own filter (xUnit v3's `--filter-class`, MSTest's
  and NUnit's differ) and `tickets.testFilter` gets a form it takes, so a repo on it runs the picked tests, not the full suite.  
  *Today such a repo runs its test command alone, the full suite on every PR (D595): never a false red, but Stangent's own suite
  is about 11 minutes. The tickets' proof, coverage and switch-off runs use `tickets.testFilter` as VSTest's syntax too.
  Recommend: decide when a repo on it is trialled, Stangent's own first.*

- A new step identical to a later one in the same flow (two `return Accept();`) doesn't take that step's stable id.  
  *Today alike steps take a count in order (D602), so the new one takes the later step's id and that step a new one: the bot
  PR shows a step moved, not one added (D604, Sonarr's retention flow). Recommend: decide when it confuses a real reader.*

- An AI reviewer in the PR review that hunts bugs in the changed code ("line 120 looks wrong"), beside the code-made facts.  
  *Left out of Phase 6 by D545: code can't check a bug claim (D18), so it would be the noisiest part. Recommend: only after a measurement on past PRs with planted bugs shows real catches with few false alarms (≤ 10%, as D443).*


- `tests fill` doesn't send a throw no input can reach: a `switch` arm the code above it already rules out (Kavita's `StringExtensions.cs:197`, whose regex admits only the units the switch names) goes to "no test written" with that reason, instead of costing the writer a try.  
  *Seen once in bar 5 (D537): the writer gave up on it, rightly; it counted as a miss. Recommend: wait for a second case; the check is narrow (a regex or enum guarding the switch).*

- Flow files share their step rows too: the rows under one step that several flows list the same (`n`, `from`, `ref`) are
  written once, as the Markdown's parts already are, and a flow says "steps 2–1,582 are in part X" (from D598's follow-up).  
  *Today D598 writes each step's text once, but every flow still lists its own row per step: Sonarr's "Test all indexers" on
  Settings and on Health list the same 1,581 rows. Those rows are 18 MB of Sonarr's 61 MB; sharing them saves about 7 MB, at
  the cost of one more layer for `FlowFiles.Load` to put back. Recommend: only when a project's flows are still too big to
  commit after D598 and D599.*

## 10. From comparing a step-by-step journey workflow (2026-11-05, D129)

- J.3 · The page verifier also reads the tests.  
  *Today it reads the bundle only, and tests aren't a separate source. Recommend: decide after J.1, which has to read those tests anyway.*

## 11. From the critical review (2026-11-11)

*An outside-view review of the whole project, asked for by the owner. Nothing here is decided. Each item says what was found, then what's recommended. In the order recommended.*

**Bottom line of the review:** after 24 days (362 commits, 228 decisions, about 37K lines, 2,211 tests) one of the brief's twelve items passes its bars (the code graph). Nothing Stangent produces has yet been shown to help anyone fix a bug or write a spec.

- R.1 · Run "does the bundle help a fix?" before layer 4 is built.  
  *Open since 2026-11-02 (`questions.md`). `phases/3-tickets.md` records that a plain coding agent's own search passed the 70% right-place bar "by a wide margin", held-out set included, which is evidence against the graph's main job for tickets. Recommend: the same bugs fixed three ways (ticket alone; plus the failing test; plus the bundle), as `questions.md` already describes. Paid, on the owner's OK. If the bundle doesn't help, layers 4–6 change shape.*
- R.2 · Run flows on one repo Stangent was never tuned on, with no fixes, and report that number.  
  *Layer 3's item 2 went from 66% to 95.3 / 96.0 / 95.6% (bar 95%) through about 15 fix rounds and rulings R1–R11 on the same 15 flows; D185 and D211 changed the scoring after results were seen. Git history (D43) and bugs (D100) had a held-out repo; flows have none. Recommend: eShop or bitwarden/server (already cloned), a fresh key, one score, no fixing first. Also count how many new rules that repo would need: that is the real cost of adding a project.*
- R.3 · Test linking with flows by hand, now, on a few planted-FSD sections.  
  *The rebuild exists because links failed (24 of 30, 44% false alarms). `questions.md` traced that to a missing page, a judge that skips sentences and bundles missing backend code. The rebuild restarted at the graph, two layers below linking, so nothing shows flows fix it until layer 5. Recommend: hand-feed flows for 3–5 sections to the judge and compare with the saved runs. If the numbers don't move, layer 4 pages aren't worth building. About the cost of one small paid run.*
- R.4 · Cut the off switches now, not at layer 7.  
  *About 30 switches are built, off and "not shown to help" (`roadmap.md`). `Stangent.Spec` is the largest project (15.4K lines), mostly on the path that failed. D138's "one fix attempt, then removed" wasn't applied to the links (requirement level, disprove and `page-gap-strict` all missed). Recommend: delete what D156 P8 already names, keep what the pipeline can't run without.*
- R.5 · Build one thin slice end to end before perfecting any layer further.  
  *Agents, testing, PR, CI/CD, dashboard and demo aren't started, and they're where the brief's value is. Recommend: one ticket → fix → test → PR on one repo with what exists, to learn which lower parts matter.*
- R.6 · Find one real project with a real document, or narrow what Stangent claims.  
  *D1 says the owner's own use first, but the one real project is retired (D137) and the FSD is planted. Every score comes from three open-source apps the rules were shaped around.*
- R.7 · Shrink the brief.  
  *Demo, dashboard and CI/CD are things existing tools already do. The graph, flows and spec links are the parts that could be Stangent's own. Recommend: drop or defer the rest until R.1 and R.5 say the core works.*
- R.8 · Say what a bar can and can't show.  
  *"No wrong ✅" can't be proved by a sample: D217's 0 of 36 still allows about 1 in 12. The key was written by an AI and the owner approved 3 of its 15 files. Recommend: report item 1 as a rate with its range; treat a ruling or scorer change after scoring as a bar change, recorded as one.*
- R.9 · Label name-based rules as guesses everywhere.  
  *Several "deterministic" rules are guesses by name: a queue table is one named queue or pending (D205), a cache is a name containing "cach" (D215), a checking filter is named Validate, Verify, Check or Captcha (D207), any three links are a menu (D221, D226). Code making the same guess every time is repeatable, not right. Recommend: every such rule gives 🟡, and R.2's run counts how often each is wrong.*
- R.10 · Slim the paperwork.  
  *More docs commits (146) than feature commits (110). `decisions.md` was trimmed to one line each on 2026-11-07 (D157) and D202–D228 are paragraphs again. The r2 and r3 roadmap cells are long changelogs read every session. "What's next" on `roadmap.md` is the pre-rebuild order, never confirmed. `CLAUDE.md` rules 7 and 8 still say "build first, test later", which D158 ended. Recommend: changelogs live in phase files only; one line per decision in the index; fix the two rules; rewrite "What's next".*
- R.11 · Put the owner back in the challenger's seat.  
  *The assistant makes about ten decisions a day and the owner answers "Yes, that rule" or "ur call"; D217 and D226–D228 are the assistant's calls, the last three unconfirmed. Recommend: fewer, larger decisions put to the owner, each with what would prove it wrong; rule-level detail stays in the phase file without a D number.*
- R.12 · Push after every working session.  
  *Until 2026-11-11 the rebuild's 261 commits sat on one disk and CI had never run on them. Pushed that day (`origin/claude/phase2c-spec`). Recommend: push at the end of each session; check CI on the branch.*

**What the review says to keep:** bars set before building, the cost recorded on every decision, failures reported plainly, fresh checks (they found real faults every round).

## 12. From building Phase 7b layer 1 (2026-12-05)

- RL.1 · `release plan` names the conflicts ahead.  
  *Layer 1 finds code a released ticket uses, not lines it edits: when PROJ-14 changes lines PROJ-15 wrote, the cherry-pick
  will conflict without PROJ-15, and only layer 2 finds out. In Sonarr's history this is most same-file pairs (D632).
  Recommend: blame the lines each released commit removes or changes, at its parent; a line last changed by a left-out
  commit is listed as "won't apply without it", before any branch is built. A third kind beside D627's two, so the owner's call.*

- RL.2 · Taking a released ticket back out, as a release of its own (D621, D641).  
  *A ticket found broken after its release (REL-2 merged into uat Monday, failing Tuesday) is reverted by hand today, and the
  records still say it's in uat; Jira isn't told. Recommend: `release revert <KEY> --to uat` reverts its commits on a branch
  of its own through `release build` (the suite, the check headed "Takes REL-2 back out" with why, a record of kind `revert`),
  then `release open`, `status` and `jira` as any release. Owner 2026-12-09: a later improvement, not now.*

- RL.3 · The rewrite may answer "can't without the other ticket" (D649).  
  *Bar 5b: of 10 rewrites passing code's four checks, one stubbed the class the left-out commit created (an allowed-hosts check
  that always passes) and one changed only a comment, because the feature it guards came with the left-out commit. Both said so
  in their summary, but both would be offered. Recommend: the adapter's answer gains `possible: false` with why; code then
  records the rewrite as not possible, never offered, and the person holds the ticket back or adds the other one. Cheap; it
  doesn't catch a stub the adapter doesn't own up to (only the person reading it does).*

- RL.4 · A release record says when it was last read (D651).  
  *On the Sonarr fork, PR #11 and #14 were merged, but their records on `stangent/releases` still say "not merged": no
  `release status` ran for them after the merge, and the fork has no `release-status` job. A reader can't tell a stale record
  from a true one. Recommend: each record keeps `status.readAt`; the records MR's list and the record's table show it ("read
  2 days ago"), and `release status` with no `--branch` reads every record not yet `passed` or `failed`, as D637 (5) says.*

- RL.5 · `release show` after a passed rewrite printed an error cut at its start (D651).  
  *Bar 5b's `show-*.md` files hold `{"ok": false, "error": {"message": "ealthCheckReason.AllowedHostsNotConfigured, …"}}`:
  the rewrite's own text, its first part lost, returned as an error. Not looked into; the runs' `rewrite-*.log` say each passed.
  Recommend: reproduce on the 5b clone, fix at its cause, a test.*

## 13. Guardrail gaps (found 2026-12-09)

Found scouring the code for `docs/guardrails.md`, which says what holds today. Ranked by harm. G.1–G.3 are the ones that
matter most; G.4–G.7 are small and free; G.8–G.12 are hygiene.

- G.1 · The agents that build and run code (bug reproducer, fixer, test writer) run in a sandbox, with secrets kept out.  
  *Today their allowed `dotnet test` or `npm` runs whatever the repo's tests and build files say, and the agent may edit
  those first; it runs with the developer's network and every environment variable, tokens included. Recommend: Claude
  Code's own sandbox in the `--settings` each driver already passes (writes only inside the worktree, or the reproducer's
  test folders; network only to the package hosts a build needs, such as nuget.org and registry.npmjs.org), and the
  driver strips token-shaped variables (`*_TOKEN`, `*_KEY`, `*_SECRET`, `AWS_*`) from the call's environment. Measure that
  Sonarr's and Kavita's builds still pass inside it before turning it on.*

- G.2 · Text from tickets, comments, attachments, code and PRs is treated as untrusted input to the AI.  
  *Today anyone who can comment on a Jira ticket or open a PR can write instructions into what an agent reads. Code checks
  what an answer claims, but a steered agent that can run commands (G.1) can do harm before any check. Recommend: grill it
  as its own question. G.1 first, since it limits the damage whatever the text says; then mark ticket and PR text in every
  prompt as data, never instructions; then a measured test with planted instructions in a ticket, a code comment and a PR
  diff, on the reproducer, the fixer and the PR review.*

- G.3 · `stangent init` git-ignores every folder Stangent writes run data to.  
  *Tested 2026-12-09: `.stangent/calls/` (an exact copy of every prompt, ticket text and client code included),
  `.stangent/coverage.json`, `.stangent/coverage-runs/`, `.stangent/switch-off/` and `.stangent/spec-ask/` aren't ignored,
  so `git add .` commits them. Recommend: add them to `GitIgnoreLines`, and a test that walks every `.stangent/` path the
  code writes and fails when one is neither ignored nor meant to be committed, so the next new folder can't slip through.
  Free, small.*

- G.4 · The read-only hook refuses when it can't read its input, in every mode.  
  *Tested 2026-12-09: without `jq`, an agent started in a developer's own session through the plugin may write anywhere
  (driver runs already refuse). Plain refusing would also block the developer's own session, since without `jq` the hook
  can't tell who is calling. Recommend: read `agent_type` with a plain text match when `jq` is missing, refuse a stangent
  agent's write or command when the rest can't be read, and have `stangent status` say `jq` is missing. Free, small.*

- G.5 · The fixer may not edit the files that control tools.  
  *Today `.claude/settings*.json`, `.claude/agents/`, `.claude/commands/`, `.claude/hooks/`, `.mcp.json` and
  `.github/workflows/` aren't in its deny list; an edit there lands on the fix branch and runs when a developer opens Claude
  Code on it or pushes it. Recommend: deny them, as D430 denies the instructions. Build files (`*.csproj`,
  `package.json`) stay editable, since a real fix can live there, but the report names any change to them as "changes how
  the build runs". Free, small.*

- G.6 · Secrets are hidden before ticket text reaches the AI or `.stangent/calls/`.  
  *Today a ticket or log attachment holding a password or API key goes to the model provider and into the recorded call.
  Recommend: code masks key-shaped strings (private key blocks, `ghp_`, `sk-`, `AKIA`, `xox`, long hex or base64 after
  `password`/`token`/`secret`) in the pulled ticket and lists what it masked, like D111's "nothing dropped silently".
  Free; the patterns will miss some.*

- G.7 · `spec-run.sh --agents` runs its agents like every other driver.  
  *It is the one driver without `--setting-sources ""`, `--strict-mcp-config` and `--no-session-persistence`, so the
  developer's and the repo's own Claude Code settings, hooks and MCP servers load into the call. Recommend: the same flags
  as the rest. Free, one line.*

- G.8 · CI pins the Claude Code version.  
  *The setup action installs the latest `@anthropic-ai/claude-code`, so a new version can change a flag or permission rule
  without Stangent's release tag moving. Recommend: pin it in `.github/actions/setup`, move it on purpose with a release,
  and pin GitHub's actions by commit as well.*

- G.9 · Who may give a `Ruling:` in Jira.  
  *Today any commenter's `Ruling:` is drafted into `rulings.yaml` (uncommitted, author recorded). The commit is the gate.
  Recommend: an optional `tickets.rulers` list; a reply from anyone else is listed and asked back, never drafted. Only once
  a real project has more than one person replying.*

- G.10 · `fix start --replace` keeps a person's commits.  
  *Today it runs `git branch -D` on `stangent/fix-<KEY>` without looking. Recommend: refuse when the branch holds a commit
  Stangent didn't make (no `Stangent-Fix` trailer, D543), and name those commits.*

- G.11 · CI's tests job keeps `GH_TOKEN` away from the tests.  
  *The PR's test process inherits it (`pull-requests: write`). Recommend: `stangent ci tests` removes it from the test
  run's environment and keeps it for its own posting.*

- G.12 · CI reads the review's cap from the base, not the PR.  
  *Today `review.maxCost` comes from the PR's own `stangent.yaml`, so a PR can raise its own cap. Recommend: read it from the
  merge base, as the rule files already are (D557). Small, since a PR author could edit the workflow too.*

## 14. Audit gaps (found 2026-12-09)

The owner asked whether everything Stangent does on a project can be traced afterwards: what ran, which ticket it read,
and that ticket's words at the time, in case someone edited it. Found scouring the code. Taken up after §13, once the
guardrails are decided (D638). What already holds: everything committed (pages, FSD chapters with the original's hash,
rulings, trace history, page corrections, the release record) has git's full history. Each one-turn AI call keeps its exact input
(`.stangent/calls/`); each multi-turn agent run keeps its transcript; people's moves go into append-only history with who
and why; every command adds one telemetry line (name, exit code, cost, model, Stangent's version, time). The gaps are in
what isn't committed. Ranked by harm. AU.1–AU.4 matter most.

- AU.1 · Every ticket pull is kept, and every record names the ticket version it used.  
  *Today a live pull deletes the last pull's raw copy (`Pull.cs:48`) and rewrites `ticket.json`. Converted attachments are
  replaced the same way. So when the PM changes "round to 2 places" to "0 places" after a fix, nothing in Stangent shows
  the fix followed the old words. The text an AI was sent survives in `.stangent/calls/`, but nothing links it to a ticket
  version. Comments keep only `created`, so an edited comment looks unedited, and a deleted one is gone. Recommend: keep
  each pull under the hash of its raw results, never deleting; read Jira's `updated` for comments too; put the ticket's
  version hash on every bundle, draft, proof, fix report and call; `stangent ticket history <KEY>` shows what changed
  between pulls, description and comments.*

- AU.2 · A run never wipes the record of an earlier one.  
  *Today the latest run replaces the last: a ticket AI step empties its work folder (`AiStep.cs:65`), so do the PR review
  and the standards check (`PrExplain.cs`, `PrStandards.cs`) and the skills review and learning. `fix start --replace`
  deletes the whole fix folder, the report and the fixer's transcripts with it, and the branch (`FixLoop.cs:106`). Two
  identical one-turn calls share one `.stangent/calls/` folder, so the second one's answer and time overwrite the
  first one's. Recommend: each run gets an id and its own folder; a re-run or `--replace` moves the old one under `runs/`
  instead of deleting it; a call folder keeps one answer per time it ran.*

- AU.3 · One run log that ties it all together.  
  *Telemetry has one line per command but no run id, no target (which ticket, PR or document) and no person, so it can't
  answer "what happened to PROJ-12". The pieces (calls, transcripts, state history, commits, cost) sit in five places with
  nothing joining them. Recommend: a run id made by the driver and carried by every record it writes; the run log's line
  adds target, who and Stangent's commit; `stangent audit <KEY>` prints the story in order: pulls (and what changed), runs,
  AI calls, commands the agents ran, checks, costs, drafts posted, commits. Telemetry names no content today
  (`telemetry-event` v3), so whether a ticket key may go in it, or only in a separate log, is the owner's call.*

- AU.4 · The records outlive the laptop and the CI job.  
  *All of `.stangent/` is git-ignored and sits on one machine; it can be deleted or lost. CI keeps none of it: no workflow
  uploads telemetry, calls or transcripts, although `TelemetryWriter.DirVariable`'s comment says CI saves that folder.
  Recommend: CI uploads the run's records as a job artifact with a set retention; `stangent audit export` packs a ticket's
  or a date range's records into one file; where a team keeps them for good is the owner's call. Mind G.3 and G.6: the
  records hold client text and maybe secrets, so they go where client data may go, never into this repo (D113).*

- AU.5 · An edit to a record shows.  
  *Agents may edit `.stangent/**`, history included (D60, a known gap in `docs/foundation.md`), and a person can edit any
  file. Nothing would show it. Recommend: each history and run-log line carries the hash of the line before it, and
  `stangent audit verify` reports a break; the read-only hook and the fixer's deny list refuse writes to history files.*

- AU.6 · Who did it is recorded from a checked source.  
  *Today "who" is git's `user.name`, else `developer`, and `--by <name>` is free text. A `Ruling:` author isn't checked
  (G.9). Recommend: record where the name came from, plus git's `user.email`, and the signed-in Jira or GitHub account
  where Stangent used one; a free-text `--by` is marked as such.*

- AU.7 · Everything posted is kept as posted.  
  *`ticket post` records who, when and the comment id, but remaking the draft replaces that record, text included
  (`Drafts.cs:226`). The PR summary is edited in place on each review (`PrPost.cs`), and Stangent keeps no copy of earlier
  versions. Recommend: an append-only posted log: target, comment id, time, who, the exact text, the run id.*

- AU.8 · A fix commit leads back to its run.  
  *The `Stangent-Fix: <KEY>` trailer names only the ticket. Recommend: also `Stangent-Run: <id>` and the ticket version's
  hash, so a commit on `main` leads to the input, the transcript and the cost (AU.1–AU.3).*

- AU.9 · A run's cost, cap and stops are kept.  
  *The run's spend ledger and its refusals live in a temp folder deleted at the end (`cost-guard.sh`); a stop, the cap
  chosen and "app files changed" go only to stderr. Recommend: the run log line records the cap, what was spent, and any
  stop with its reason; read-only-hook refusals too, which today show only in a multi-turn transcript.*

- AU.10 · Every record says which Stangent made it.  
  *Usage records carry Claude Code's version but not Stangent's; telemetry has the assembly version, not the commit; CI
  prints the recipe's commit only in its log. Recommend: Stangent's commit in the run log and every usage record.*

## 15. From adding YouTrack (2026-12-09, D642)

- YT.1 · `release jira` gets a tracker-neutral name.  
  *It works with YouTrack too, but the command, `release.jira.status` and its messages say "Jira", and the release
  record's key is `jira`; a `Ruling:` reply from YouTrack lands in `rulings.yaml` under `jira:` and the PM view says "in Jira". Recommend: `release tickets` (and `release.tickets.status`), the old names kept as aliases;
  the record key stays (permanent), read under either name. Seen live (D652): posting to YouTrack, the summary says "under
  Hoh Kok Young's Jira login".*
- YT.2 · YouTrack wiki-markup text converted to Markdown.  
  *A YouTrack ticket written before its instance moved to Markdown comes as `youtrack-wiki` and reaches agents as
  written. Recommend: only when a real ticket shows up in that format; most instances use Markdown now.*
- YT.3 · `release jira` says when a release was already told.  
  *Found live (D652): run without `--post` on a release whose record already has `jira`, it shows the list and saves it as
  if it could be posted; only `--post` refuses (`already_posted`). Nothing is posted twice, but the person reads a list that
  won't go anywhere. Recommend: show what was posted (by whom, when, each comment and move) and save nothing.*
