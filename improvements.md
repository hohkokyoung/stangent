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

## 13. Guardrail gaps (found 2026-12-09)

Found scouring the code for `docs/guardrails.md`, which says what holds today. Ranked by harm. G.1–G.3 are the ones that
matter most (decided 2026-12-12, D684–D690, now in `roadmap.md`); G.4–G.7 are small and free; G.8–G.12 are hygiene.

- G.1 · Decided 2026-12-12 (D684–D687) and built 2026-12-12: in `improvements-done.md`.

- G.2 · Decided 2026-12-12 (D688, D689) and built 2026-12-12: in `improvements-done.md`.

- G.3 · Decided 2026-12-12 (D690) and built 2026-12-12: in `improvements-done.md`.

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

- G.13 · .NET agents' builds and tests run in a container with its network off.  
  *Found 2026-12-12 (D684 (4)): Claude Code's sandbox blocks every connection, the one inside the Mac included, and VSTest's
  runner always talks to its test process over a localhost socket. So .NET targets run without the sandbox, with D685's
  warning: tokens stay out (D686), but the network is open. A container (Docker, `--network none`) keeps localhost working
  inside it and nothing outside. Recommend: the agent's build and test commands run through one container per checkout or
  worktree, mounted with the same write limits as D687; packages restored first, outside it (D684). Costs: Docker on every
  machine that runs Stangent (Desktop's licence for larger companies), slower first start, a .NET SDK image per version the
  repo's `global.json` asks for. Not chosen: .NET's newer one-process test runner (only works where the repo already uses
  it; Sonarr and Kavita don't); more sandbox settings (the likely ones failed). Real work; after G.2.*

## 14. Audit gaps (found 2026-12-09)

The owner asked whether everything Stangent does on a project can be traced afterwards: what ran, which ticket it read,
and that ticket's words at the time, in case someone edited it. Found scouring the code. Taken up after §13, once the
guardrails are decided (D638). What already holds: everything committed (pages, FSD chapters with the original's hash,
rulings, trace history, page corrections, the release record) has git's full history. Each one-turn AI call keeps its exact input
(`.stangent/calls/`); each multi-turn agent run keeps its transcript; people's moves go into append-only history with who
and why; every command adds one telemetry line (name, exit code, cost, model, Stangent's version, time). The gaps are in
what isn't committed. Ranked by harm. AU.1–AU.4 matter most.

- AU.1 · Decided 2026-12-12 (D697–D699) and built 2026-12-12: in `improvements-done.md`.

- AU.2 · Decided 2026-12-12 (D697–D699) and built 2026-12-12: in `improvements-done.md`.

- AU.3 · Decided 2026-12-12 (D697–D699) and built 2026-12-12: in `improvements-done.md`.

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

- AU.7 · Decided 2026-12-12 (D697–D699) and built 2026-12-12: in `improvements-done.md`.

- AU.8 · Decided 2026-12-12 (D697–D699) and built 2026-12-12: in `improvements-done.md`.

- AU.9 · Decided 2026-12-12 (D697–D699) and built 2026-12-12: in `improvements-done.md`.

- AU.10 · Every record says which Stangent made it.  
  *Usage records carry Claude Code's version but not Stangent's; telemetry has the assembly version, not the commit; CI
  prints the recipe's commit only in its log. Recommend: Stangent's commit in the run log and every usage record.*

## 15. From adding YouTrack (2026-12-09, D642)

- YT.2 · YouTrack wiki-markup text converted to Markdown.  
  *A YouTrack ticket written before its instance moved to Markdown comes as `youtrack-wiki` and reaches agents as
  written. Recommend: only when a real ticket shows up in that format; most instances use Markdown now.*

## 16. From housekeeping (2026-12-10, D659)

- HK.1 · Email template files get 📜 history hints.  
  *`HistoryReader` maps only `file` and `template` points, so v7's `template-file` points (Kavita's `EmailConfirm.html`)
  never get "usually changes with". Nothing broke: before v7 they weren't on the map at all. Recommend: add the kind when a
  ticket or review on an app with email templates shows the hint would have helped.*
- HK.2 · A flow says which email template its code sends.  
  *The flows walker never follows `sends-template`, so "sends the Email Confirm email" isn't a step. The truth map already
  reaches template rulings through the graph. Recommend: only if a PM's view or a ticket needs it.*
- HK.3 · A reference page says which email template its code sends.  
  *A page slice reaches a `template-file` point through `sends-template`, but `Bundle.Listed` leaves it out, and the line with
  it. Found by phase hk's fresh check (D662). Recommend: only with HK.2, if a PM's view or a ticket needs it; reference pages are
  frozen (D342) and a change marks every such page stale.*

## 19. From reading the FSD as a PM (2026-12-13, D706)

- FR.1 · A PM-style read of the FSD on its own: what it leaves unsaid.  
  *Stangent's review compares the FSD with the app's code, so it only finds what is written and differs, or what the code
  does and the FSD never says. It can't find what the document itself leaves open. Tried once on Kavita's FSD (2026-12-13,
  one Sonnet agent reading `fsd export --read`, about 68K tokens): 14 "must fix" (roles never defined; 7.1 and 7.2
  disagree on who may promote a list; "more than 25 items" with no word on exactly 25; "larger screens" with no size;
  "automatically" with no trigger; the public list link and user deletion with no rules; no answer for wrong input such as
  0 or 31 where 1 to 30 is allowed), 9 "should fix", 5 missing areas (empty and error screens, delete confirmations, who
  owns a list, when settings save, what an age restriction hides). Recommend: an AI step after each import, paid under a
  cap (D60: the CLI prepares the FSD, a reviewer agent writes findings that quote the FSD word for word with a section
  number, code checks each quote and section exists; D126), each finding a question on the dashboard's Questions page,
  answered by the PM in words that go into the FSD as `fsd write` writes them; a finding answered "fine as it is" is
  kept and not asked again. Open: whether findings belong in the truth map or a list of their own; how to keep two runs
  from asking the same thing in other words.*

## 20. From rediscussing the dashboard (2026-12-13)

- TK.1 · A question for the PM goes to the PM by itself: the ticket assigned back, or the PM named in the comment.  
  *Today a person posts the questions draft (`ticket post`) and nobody is told. The owner (2026-12-13): "we should be
  able to auto ping the PM or even assign the ticket back to PM to clarify". Recommend: on `ticket post` of a questions
  draft, name the PM set in `stangent.yaml` in the comment and, where the tracker allows, assign the ticket to them;
  still posted by a person (nothing goes out alone). Open: who the PM is per project or per area; YouTrack and Jira
  assign differently.*

## 21. From the owner's dashboard pass (2026-12-14)

The owner's list for the next session (2026-12-14: "i wanna do the improvement after especially the way tests are categorized
and written, then the page itself, and also fix the way the pdf print of the fsd when its light or dark mode and these weird
corner things"), in their order. DB.1 (D740–D745) and DB.3 (D745) are decided and on the roadmap; DB.2 comes after DB.1.

- DB.2 · The Tests tab's page itself, after DB.1 changes what it shows.
- DB.6 · A sentence can be tied to one behaviour only (found 2026-12-16, D759). A ruling is kept per sentence and holds one link, so
  "Users can edit or delete a list" can't be linked to both "Edit" and "Delete", and "Add it to the FSD" refuses a sentence that
  has a ruling already. Letting a ruling hold several links would fix it; it changes the `rulings` contract.
- DB.7 · Two FSDs in one project (found by D754's fresh check, read in the code, not tried): a behaviour linked only in the second FSD
  shows under "No section fits" on the first one's page, as if nothing described it. It could say "in <other FSD>, 2.1".
- DB.8 · A sentence whose proof sits in a method several behaviours share can be linked to the wrong one (found 2026-12-17, read in
  the code, not tried). `TruthLinks.Pick` takes a start flow before a shared one, then the first by id, and nothing marks it as a guess:
  "Delete many series", proven only by a line in the delete method "Delete one series" also runs, can be linked to "Delete one series".
  Recommend: link to every behaviour that fits (needs DB.6's several links per ruling), or until then mark the link unsure and name the
  others. First count how many of Kavita's and Sonarr's links had more than one behaviour to pick from. Not discussed yet.
- DB.9 · Requirements in several documents: which one wins (owner, 2026-12-17: "sometimes the requirements comes from many different
  documents also"). Each document is imported, checked and ruled on its own. The check of one sentence (D805) reads them all and
  names a sentence that contradicts it, but nothing looks for such pairs, and the PM answers the same difference once per document.
  Recommend: an order the PM sets ("the change request wins over the FSD"), and the losing sentence shown as replaced, not asked.
  To settle first: is it the whole document that wins, or section by section? Not discussed yet. See DB.7.
- DB.10 · A heading with sentences of its own and sections under it is left off the truth map while nothing was found on it (seen 2026-12-17, building D809).
  Kavita's "10 Server administration" says "These pages are shown only to administrators." and its "4 Readers" has one too: nobody sees there that
  neither was checked. `TruthMapPage.Build` skips such a heading as having "nothing of its own". Recommend: skip it only when it has no text.
  `DashboardTests` counts 6 sections with such a heading skipped, so that test changes with it: the owner's yes first. Not discussed yet.
- TW.1 · `tests words` sends a run's behaviours to the writer in batches, not one call (D752). Today every waiting behaviour
  of a run goes in one call (40 turns, at most 200 flows out); Kavita's Customize area has 131 behaviours and 454 open kinds.
  Recommend: batches of about 10 behaviours per call, each checked as today, under the run's one cap. Not discussed yet.
