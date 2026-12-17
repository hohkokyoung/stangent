# Stangent in plain words

*What the project does, part by part, with an example of each. Written 2026-11-11 from `spec.md`, `roadmap.md` and `decisions.md` on branch `claude/phase2c-spec` (worktree `.claude/worktrees/phase2c-spec`); updated 2026-11-16 from `roadmap.md`, `decisions.md` (to D359), `phases/r4-pages.md` and the handoff note; updated 2026-11-18 from `roadmap.md`, `decisions.md` (to D397) and `phases/fs-fsd-source.md` on branch `claude/fsd-source` (worktree `.claude/worktrees/admiring-edison-d9620d`); updated 2026-11-19 from `roadmap.md`, `decisions.md` (to D409) and `phases/tm-truth-map.md`. If this page and those files disagree, they win; fix this page.*

## The one-paragraph version

Stangent is a set of tools that helps an AI do software work **without making things up**. It reads a project's code and writes down, as facts, what the code does: which button calls which server endpoint, what gets saved to the database, what is checked along the way. Later steps (writing specs, linking them to code, handling tickets, and eventually writing code, tests and PRs) work from those facts instead of from an AI's guess. The rule behind everything: **code decides whatever code can decide; an AI only puts things into words, or picks from options code laid out; and code or a person checks every AI output** (D18, D155).

It's a .NET command-line tool (`stangent`) plus a Claude Code plugin that calls it. It works on .NET backends and React or Angular frontends, and it's tested on three real open-source apps: **Sonarr** (a TV-show downloader), **Kavita** (an ebook and comic reader) and **nopCommerce** (an online shop).

## The full pipeline you asked for, and where each piece stands

| # | Piece (from `spec.md`) | In plain words | Status |
|---|---|---|---|
| 2 | Code graph | A map of the code: what calls what, front to back | **Rebuilt and checked** (layer 2) |
| 1 | Requirements / spec | What the app should do, written as checked facts | Flows done (layer 3); developer pages parked (layer 4); an FSD is checked by `stangent fsd review`: an agent reads the code, code checks its quotes (layer 5, live: 27 of 30 on Kavita, 29 on Sonarr); the old route and the requirement steps cut (layer 7); **the FSD now lives in the repo as Markdown chapters the PM edits, and is the source of truth (phase fs, done 2026-11-18)** |
| 7 | Tickets | Pull a Jira or YouTrack ticket, hand the developer everything relevant, draft the reply | **YouTrack added beside Jira (2026-12-09, D642):** same steps, through YouTrack's REST API with a token you save once; tested against a pretend YouTrack, not yet a real one. **Closed (layer 6, D340):** Phase 3's version kept, plus impact told to the developer's session; **a ticket is now judged against the PM's rulings before any test is written (truth map, done 2026-11-19: 8 of 9 right on Kavita, 9 of 9 after the KAVR-8 fixes)** |
| 9 | Agents | Fix a bug, or build a feature test-first, with one AI agent per ticket | **Done 2026-11-26 (D343–D484):** bugs fixed from the bug proof's failing test (`/stangent:fix`), features from acceptance tests a developer approves (`/stangent:feature`); code runs every check, on the ticket's own branch, never pushed. Bugs: 11 of 12 clean. Features: 7 of 10 right by the developers' hidden tests across runs; the other three nearly (S5 218 of 221, S10 106 of 108, S7 right once its names are adapted) |
| 4 | Testing | Which tests run and which check each part of the app, for a PM; tests picked per change | **Phase 5 done (2026-11-28):** layers 1–5 and 6a past their bars; 6b's AI reading shown only as 🟡 "read, not proven" (D534); layer 7, gap tests, built and past bar 5 (D537: 14 of 16 paths got a kept test); bar 6's reread by the owner later |
| 5 | PR | A review package that's quick for a senior to read and comment on | **Phase 6 done (2026-12-03, D575):** one review posted on the GitHub PR: what changed (before → after), what could break worst first, each risk read by two AIs separately and the disputed ones proven from the code, the PM's rules it goes against first, other open PRs on the same code, the tests it needs, the team's written rules checked; never blocks, never judges correctness |
| 6 | CI/CD | Deploy on GitHub Actions, easy to watch and retry | **Phase 7 done (2026-12-04, D607):** on every PR push GitHub runs the tests the change needs, then Stangent's review once they pass; after each merge, the whole suite, open PRs re-reviewed free, and one "saved files" PR keeping flows current. A project adds one small file naming a Stangent release (`v0.1.5`). Tried on a public Sonarr fork: 8 of 8 free scenarios work. Not tried: the paid AI review on GitHub (skipped, D605). It never deploys the app (D577) |
| — | Releases | Ship chosen Jira or YouTrack tickets from dev to uat, then prod, as one checked merge request | **Phase 7b done (2026-12-10, D611–D657).** You name the tickets; Stangent finds their commits, warns when one needs code from a ticket left out, copies them onto a release branch, and opens one MR describing what's going out. The AI recommends at each choice and your team decides; a conflict stops for you. Your own pipeline deploys; Stangent reads the result back, then comments on and moves the Jira tickets on your yes. GitHub first, then GitLab. **Step 1 built (2026-12-05):** `stangent release plan` lists each ticket's commits, what uat already has, and warns when a ticket needs code a left-out one added; on 10 real Sonarr pairs it warned on all 3 that wouldn't build and on none of the 7 that did. **Step 2 built (2026-12-05):** `stangent release build` copies the tickets' commits onto a release branch on your machine; a conflict stops with who clashed with whom and four choices; then the whole suite runs and a release check and a record are written. Prod can copy the tested uat branch, and any change that differs is named. **Step 3 built (2026-12-09):** `stangent release open` pushes the release branch to GitHub and opens its one merge request (running it again edits that one, never a second); every release's record goes onto one standing merge request into dev. After someone merges, `stangent release status` reads whether the deploy passed (GitHub runs it for you after each merge). Only after a passed deploy does `stangent release jira` show the comments and status moves for Jira, and nothing is posted until you say `--post`. A hotfix made on uat can be brought back to dev with `stangent release back-merge`. Tested against a pretend GitHub and Jira, then for real on the Sonarr fork (2026-12-09): PRs opened and edited, promotion to prod both ways, a passing and a failing deploy read back, a hotfix brought back to dev. The real Jira post is still owed: the test Jira site needs reactivating. **Step 4 built (2026-12-09):** the same commands work on GitLab. You sign in once with GitLab's own tool, `glab`; Stangent never holds your password or token. It tells GitHub from GitLab by the repo's address, and a company's own GitLab server works too (it may need one line in `stangent.yaml`). The deploy's result is read from the GitLab pipeline's jobs on the merged commit. Tested against a pretend GitLab, then for real on gitlab.com (2026-12-09): merge requests opened and edited, promotion to prod, the records merge request. Reading a real GitLab deploy's result is still owed: gitlab.com runs no pipeline until the account is verified. **Step 5 built (2026-12-10, not yet tried for real):** the AI helps, only under a cost cap you set for the release. At each choice (a ticket that needs a left-out one, a conflict) it recommends one of the choices with a one-line reason; code throws the recommendation away unless the choice was really offered and every line it points at is a line the commits change. You still decide, and the record keeps your pick beside its advice. Once the branch is built, it writes what each ticket changes, before and after, every sentence tied to a changed line. And when you want PROJ-14 out without the PROJ-15 it was built on, it can rewrite PROJ-14's change onto uat's code in a scratch copy; code then checks it only touched PROJ-14's files, builds, and passes every test, and you read it beside the original and accept or reject it. With no cap, no AI runs and the release check says so. You run it all through `/stangent:release` in Claude Code. Tried for real 2026-12-10: the advice and the words on two planted choices ($0.08, every sentence and recommendation checked again), and the rewrite on 10 real Sonarr ticket pairs: all 10 passed code's checks for $1.10. Two of them pass without really being the ticket (one fakes a missing class, one changes only a comment) and say so in their summary: you still have to read a rewrite before accepting it. **Step 6, your read (2026-12-10):** the first try was too noisy to read, so the merge request was laid out again: at the top, what goes out, what stays behind and why, and what to do next; then what each ticket changes; then what was held back, with the AI's suggestion marked as taken or not; fixes made only on uat shown as an optional extra this release doesn't move; and everything that found nothing folded away at the bottom. A record now says the step its release is at (for example "the deploy failed: find out why"), never "merge" again. You read the first item and called it good. **The real ticket post, 2026-12-10:** tried on your YouTrack. A release to uat whose deploy passed commented on its two tickets and left their status alone, because "In UAT" isn't a status your project has, and it said so. Promoted to prod, it commented again and moved both to Done. A second post was refused, and a release whose deploy failed posted nothing. **Named for any tracker (2026-12-10):** the last step is now `stangent release tickets` (the old `release jira` still works), its setting `release.tickets.status`, and its messages say "YouTrack" when you use YouTrack. Run again after posting, it shows what was already posted, who posted it and when, instead of a list that would never go out. **Three small fixes (2026-12-10, D655–D657):** each release record now says when its status was last read ("status read 2026-12-08 14:02 UTC"), so a record nobody has checked for days stands out; when the AI can't rewrite PROJ-14 without PROJ-15 (it would have to fake PROJ-15's code), it now says so and nothing is offered, and the stop tells you to hold PROJ-14 back or add PROJ-15; and the cut-off error seen in the rewrite test was the test script's own mistake, now fixed. Still owed before a team relies on it: reading a real GitLab deploy's result |
| 8 | Dashboard | One place to see spec ↔ code ↔ tests ↔ deploys | Started: Home, truth map, ruling and Save |
| 3 | Demo | Quick clickable prototypes before real code | Not started |

## Why there's a rebuild

On 2026-11-07 the spec-to-code links failed their targets: they found 24 of 30 known links with 44% false alarms. Most of the failures came from **an AI being asked to find or decide too much**. So you approved D155 ("deterministic first") and D156: rebuild from the bottom up, in layers, and **don't touch a layer until the one under it passes its checks**. The old versions keep running until each rebuilt layer replaces them.

## The layers, one by one

### Layer 1 — Foundation ✅ built and checked
**What it does:** the plumbing. Every run records which model, effort and settings it used. A repeatability check runs an AI step three times on the same input and compares the results by code.
**Example:** if a step gives three different answers to the same question, the check flags it as unreliable.
**Caveat:** so far it's tested only with fake AI runs. A check with real Claude Code is still owed.

### Layer 2 — Code graph ✅ built and checked
**What it does:** reads the C# (with Roslyn) and the TypeScript (with its own extractor), and stores every function and every connection between them in a database (`.stangent/graph.sqlite`). It also stores facts: button labels, permission checks, validation rules, database writes, outside calls, background jobs, and the condition each call sits under.
**Example:** in Sonarr, it can follow the "Add series" button → the React click handler → the app's state store → `POST /api/v3/series` → the C# controller method → the database write.
**Answers it gives:** "If I change this method, what else might break?" (`stangent impact`).

### Layer 3 — Flows ✅ built and checked
**What it does:** turns the graph into **flows**, by code alone, no AI. A flow is one thing a person or the system does, step by step: who starts it, what's checked, each step and the condition around it, where each branch ends, and what it leads to. Every step points to the line of code that proves it, marked ✅ proved, 🟡 a labelled guess, or ❓ can't see.
**Example flow:** Kavita's "Want to Read": the button → the frontend call → the endpoint → the user check → the save to the user's list.
**Where it stands:** finds 95–96% of what hand-checked answer keys hold, with no wrong ✅. Flows are grouped into **areas**, the app's parts as its menu names them (Sonarr 63, Kavita 28, nopCommerce 142), which you confirmed. Gate 2 of layer 4 then showed real effects layer 3 didn't mark, so it learned them (D291–D305): browser pushes, file writes, timers, plugin calls to outside services, and errors that are caught further up ("handled", not stops). Its file format went to `flows` v2.

### Layer 4 — Developer pages ⏸ done with known gaps, parked (D323, D660)
**What it does:** writes one `page.md` per area for a **developer**, by code, no AI (D278, D285). For each click that changes something: a chart with the code's own labels and step numbers, a table of every way it can go (refused, outside service failing, skipped), what runs afterwards on its own, and what happens in shared code.
**Example:** Sonarr's Series › Add New page, click "Add {title}": "calls SkyHookProxy, outside (step 37)", "saves Series (step 133)", and afterwards the three handlers of `SeriesAddedEvent`.
**Where it stands:** it passed gates 1 and 2 (nothing lost; a fresh reader got 35 of 36 answers right from the page). Gate 3, "would a developer open it before the code", didn't pass after eight runs, and in a task test the page helped an agent no more than the code alone, so it's parked: code kept, no further work (it's written with everything else now that switches are gone, D381).

### Layer 5 — Checking an FSD ✅ built (D341), live 2026-11-18: 27 of 30 on Kavita, 29 of 30 on Sonarr
**What it does:** `stangent fsd review <doc>` (or `plugin/scripts/fsd-review-run.sh --max-cost 8 <doc>`). An agent reads the FSD and the code, read-only, and lists gaps, conflicts and screens the FSD leaves out. Code checks every FSD quote word for word and every `file:line` at the reviewed commit, gives one retry, and drops what still fails. Two runs are merged into `specs/fsd/<doc>/review.md`.
**Why this way:** on planted test FSDs the agent beat the old linking on every number (26–29 of 30 found, 0–8% false alarms, against 24 and 31%). On the saved Kavita runs the merged command found 29 of 30.
**Example:** Kavita's FSD never mentions the "Remove from On Deck" menu entry, so it's reported as a screen action the FSD leaves out, with the code line that proves it.
**Live (2026-11-18, D399–D405):** the first live runs found only 2–17 of 30, because the built prompt had drifted from the measured one; back on it (D401), gaps and conflicts were good but only 2 of 10 things the FSD leaves out were found. So code now lists every screen and control in scope, and a second AI call answers each one "covered, with the FSD's words" or "left out" (D403, D404). Each run now finds 25–27 of 30 on Kavita (merged 27) and 29 on Sonarr, about $2–3 a review. A control answered "covered" comes back as a match the PM confirms (D405).
**Caveat:** one planted FSD per app; about 350–500 "left out" findings per review, and how they best reach the PM is still your call (D404 (5)).

### The FSD in the repo, and the PM's rulings ✅ built (phase fs, D376–D397; truth map, D361–D374)
**What it does:** the client's Word, PDF or Excel file is converted once; after that, the FSD is Markdown files in the repo, one per chapter (`specs/fsd/<doc>/chapters/`), each heading carrying a hidden permanent id (`<!-- S-0012 -->`) so a rename never loses its rulings. Steps read only what's **committed**: a commit is the approval (D380). The PM rules on each finding of the review ("the code is right", "the FSD is right", or their own words) by number, through Claude (`/stangent:rule`), and `stangent fsd write` turns those rulings into the FSD's own sentences, a "code is right" one drafted by AI and checked by code against the real code line. `stangent fsd check` runs before every commit and refuses anything that could put a ruling on the wrong section. A newer client file is never imported over the PM's edits: it's compared three ways, section by section, and `stangent fsd take` copies in only what the PM picks (with its attached files).
**Example:** Kavita's FSD says "Deleting a series deletes its folder"; the code asks first. The PM answers "12 code", `fsd write` drafts "Deleting a series asks whether to delete its folder", `fsd check` passes, the PM reads the diff and commits; a ticket "folder not deleted" is then judged against that sentence.
**How the PM reads it (D415, D416, done 2026-11-19):** a view of files, an index, one summary per area and one file per module, with each linked flow's who, journey and edge cases in plain words. Code picks the steps, an AI words each in one line, and code checks the line. A measurement trusted the words: a fresh agent judged 63 Kavita and 100 Sonarr lines all true, and you agreed on 10 (D419, $0.31). The first run had failed on a code fault and was fixed.
**Also in this phase:** every on/off switch was removed (D381): a feature is on once built and checked, and one that looks useless is raised with you first. The Word export was cut (D397); `stangent fsd export --whole` gives one Markdown file.
**The truth map judges tickets (phase tm, done 2026-11-19, D409):** before writing a test, `ticket prove` says whether the PM's rulings back the ticket, contradict it, or leave it unclear, quoting the ruling, checked by code. Only a backed ticket gets a test; the others get a question to the PM in Jira, whose `Ruling:` reply comes back as a new ruling. On nine planted Kavita tickets: 8 of 9 right and no wrong ticket tested (after D408, built after a first run's 5 of 9 showed the test check came too early). Example: KAVR-1 asked for what the PM had ruled the code right on, so it was contradicted and `fix start` refused it.
**Caveat:** tested only on the benchmark apps' planted FSDs; no real client's two versions yet; `fsd write`'s AI drafting hasn't had a live run. The one miss (KAVR-8) was general: rulings reached a ticket only by file, and most cite frontend files, so a backend-file ticket missed them. Fixed (D410): a ruling now also reaches a ticket through the flow its code is on, or that flow's screen; the right ruling is now in the bundle for 9 of 9. Its ruling said "keep this code" plus, in the PM's words, how it should behave; now "keep" with the PM's words means keep it working as the words say (D411), and KAVR-8 is backed with a failing test: 9 of 9 (both fixes made after seeing it fail).

### Layer 6 — Tickets ✅ closed (D340)
**What it does today:** `stangent ticket <KEY>` pulls a Jira ticket and builds a bundle for the developer's Claude Code. The bundle holds where in the code to start, the related spec pages and FSD sections, what might break, and the attachments. For a bug, it tries to reproduce it with a failing test before anyone fixes it. It drafts the Jira comment, and a person posts it.
**What changed (D338):** starting points stay with the agent search, which found the fix file for 36 of 40 bugs (code alone found 19). **Tested (D339):** on 20 Sonarr bugs whose fix touched several files, an agent with `graph impact` named the whole fix 8 times, without it 3 times (a small, fragile gain: better on 5 bugs, worse on 4). So `/stangent:ticket` now tells the developer's session to run it on each file it will change. Comment templates (P7) weren't built: drafts already have every claim checked by code.
**Still owed:** a re-run of the bug proof, and a test of whether the bundle helps an agent actually fix a bug.

### Layer 7 — Cuts ✅ built and committed (D342)
**What it did:** removed what layer 5 replaced and what never proved it helps (P8): the old link route behind `/stangent:fsd-link` (candidate finder, link judge, agree checker, disprover), requirement steps and the ticket matcher, claims, workflow files, test journeys, `spec ask` and the security flag. About 15,500 lines; build clean, 1861 of 1861 tests, fresh check found no breaks.
**Example:** `stangent fsd prepare` is gone; `stangent fsd status` now says the next step is `fsd-review-run.sh`.
**Caveat:** half the cut. The old reference pages and `specs/trace.yaml` stay, frozen, because ticket starting points and bundles still read them. They go once a ticket run without them shows the starting points hold.

### Phase 4 — Fixing a bug, building a feature ✅ done (D343–D484)
**What it does:** takes a bug whose failing test the bug proof already wrote, and has one AI agent fix it in a copy of the repo on its own branch (`stangent/fix-<KEY>`). The agent says what it changed, where and why (a quote from the ticket, say). Code then checks five things in order: the plan's places and quotes are real, it only edited what the plan reaches, it builds, the failing test now passes with nothing else broken, and the test really runs the changed code. One retry; then a person. Nothing is ever pushed.
**Example (made up: nothing real has run yet):** `fix-run.sh --max-cost 3 SONB-14` → branch `stangent/fix-SONB-14` and `report.md`: "fixed · plan: `CommandResource.cs` · why: ticket 'the server crashes on a nested body' · 5 checks ✅ · $0.62 of $3".
**Features, test-first (D426–D484):** for a feature, an AI writes the acceptance tests first, each failing today on what's missing; code checks them; you approve them one at a time; then the fixer builds until they pass, without touching them. A thin ticket asks its questions in Jira first (D471, D474). "Still works" asks become guards that must keep passing (D477). Code names are the writer's choice; words a user sees are exact or asked for (D479).
**Example (from the benchmark):** S10, "Parse Polish tracker naming conventions": 8 tests approved (like `Latarnie / Lanterns [S01E02]` parsing to series "Lanterns", season 1, episode 2), one slice, the fixer green after running the 12 nearby parser test groups; 106 of the developers' 108 hidden tests pass (D484).
**First real run (D345, 2026-11-16, $2.20):** on 12 Sonarr bugs, the agent fixed every one with only the ticket and the failing test, and the same 12 with the whole bundle for 27% more tokens. So the bundle doesn't earn its cost on bugs like these; the fixer now gets the ticket, the test and the file finder's list of files. Caveats: these bugs were easy enough that nothing extra was needed; on 6 of them the developer changed 2–3 files and the agent changed one, and a fresh judge found 3 of those green fixes left part of the bug (the same flaw in a second place), on both sides (D359); the 5 browser-test bugs can't be checked yet.

### Phase 5 — The app's tests, for a PM (D485–D538), done
**What it does so far:** `stangent tests coverage` records which test classes run each line (layer 1, "runs"); `stangent tests check` switches each exit off in a scratch copy and reruns those classes: a class that then fails **checks** the exit, one that still passes only **runs** it (layer 2).
**Example (Sonarr):** `RssParser.cs:200` rejects a feed item with no publish date; switched off, `TorrentRssIndexerFixture`'s `should_record_indexer_failure_if_unsupported_feed` fails ("1 Error(s) were expected but 2 were logged"), so that class checks it.
**Caveat:** an app that turns every error into the type the test expects hides the switch (2 of 63 on Sonarr); most exits on both apps are run by no test at all, which the dashboard's Tests tab is for.
**Gap tests (layer 7, D535; bar 5 met, D537):** `stangent tests fill` has an AI write one new test per untested path that code can switch off, on a branch of its own per area; code keeps a test only if it passes today and fails with the path switched off. Example (Kavita): `WantToReadController.cs:78` refuses a user who can't see the series; the new test calls the controller as such a user and fails when line 78's check is switched off. Nothing is pushed; a developer merges the branch. Paths code can't switch off get no test, and say so.

### Phase 6 — The PR review for seniors (D539–D575), done
**What it does:** `stangent pr review` reads a PR's diff, places each changed line on the app's map and posts to the GitHub PR: one summary comment (areas touched, untouched callers, the PM's rulings touched, the tests the change needs) and comments on the changed lines (a test whose expected value changed, a critical path with no real test, a broken rule).
**Example:** a PR changes a rate in `QualityParser.cs:120` and a test's `0.20m` to `0.30m`; the review says it lands in Add series (critical), that API v3 also calls it, and on the test's line: "expectation changed: confirm the test was wrong, not the code".
**Posting (layer 2, D555):** `--pr 12 --post` puts it on PR #12 through the developer's own `gh` sign-in. After the next push, a re-run edits the same summary and adds only findings not already there, even when a rebase moved their lines (tried on a private scratch repo, D556). A PR from a fork is refused.
**Rules check (layer 3, D557):** with `--max-cost 0.6`, an AI reviewer reads the change against the rule files the repo has committed (its `AGENTS.md`, its skills, pinned packs) and code keeps only findings that quote a real rule on a line the PR adds. Example: a PR adds `{items.length && <List/>}` and the comment quotes the React pack's "use ternary, not && for conditionals". On 10 real Sonarr PRs with breaks planted it caught 10 of 12, with 1 false finding in 11, for $1.72 (D559).
**What changed and what could break (layer 4, D561–D574):** an AI writes each change as before → after, and the risks rated 🔴 data lost, 🟠 a feature breaks or ⚪ cosmetic. A second AI reads the same change without seeing the first list. Code pairs the two lists by the lines they point at. A third AI must prove each risk only one named, rated differently, or rated 🔴/🟠, quoting code lines that code checks. Example (Sonarr scratch #5): both readers said "a missing series now throws"; the check answered "not new: the old code already did", so it moved to the closed box. Sure risks come first; the tool's own notes are in a closed "How this review was made" box.
**Safe before merge (D564–D567):** the PR is laid on a map of `main` as it is now; other open PRs on the same code are named; a change that seems to go against one of the PM's rules is listed first (⚖️).
**Caveat:** it points at risk, it never says whether the code is right; the senior still reads the code. The AI's wording and ratings still vary between runs (#4's risk came back ⚪, confirmed, where the bar wanted it ruled out).

### Phase 8 — The dashboard 🚧 started (D664–D674, D705–D730)

Web pages for the PM and the developers, run on your own machine with `stangent dashboard`. It prints an address such as
`http://127.0.0.1:53124/`; open it in a browser. **Since 2026-12-14 it is one main page** (D712–D730): on the left the
FSD's sections, each with a plain number of what waits on the PM, and the app's areas; on the right the picked one in tabs:
The text (each sentence as the FSD has it), Rulings (each finding with its answer buttons), Tests (what the app does that
its own sentences are about, nothing else: Kavita's 9.1 Account shows 2 things, where it showed 131) and Tickets (the tickets linked to it, with a link to the original). Example on Kavita: 7.2 shows "3";
"Open" on a finding, or a click on any sentence of the text, opens that one sentence's page (D809): whether the app does it, why, the code lines that
show it, the ruling, its edge cases, tickets and tests ("Font size can be set from 50% to 200%": the app allows 300%). On 7.2
the PM opens it, rules on the filter box, saves, and if a ticket had asked, clicks "Post to KAVR-10" to tell it. The
paragraph below describes the pages before this change; Home, the separate Tests and FSD pages are now parts of the main
page. Before: three pages were built. **Home** lists what waits on the PM. **The truth
map** has one line per FSD section with one word for where it stands (Ruling needed, Words needed, Settled, Not checked);
a line opens to what was found, and a waiting finding has the answers as buttons. **Save** writes the FSD's new sentences,
shows them old and new, and makes one git commit under the PM's name. Example on Kavita: Home says 7.2 needs a ruling on
the filter box (the FSD says 25 items, the app uses 10); the PM clicks "The app is right: change the FSD", then "Review
and save", then Save. An AI drafts the new sentence for that ruling, paid, only after the PM types a spending limit.
Nothing is pushed. **FSD** shows the FSD to read and save as a PDF (D706). **Test coverage** (D708) lists each area of the
app with one word for how well tests cover it (None, Very low, Low, Medium, High, Not measured) and the PM's priority
for it; an area opens to one sentence with the counts, its behaviours, and the edge cases an AI proposed, each marked
Critical, Important or Not needed like everything else (D774). Example on Kavita: the PM marks Reading Lists Critical and "clicking the Want to
Read star twice fast" Important; a bar at the bottom says "3 answers are not saved yet" and Save makes one commit
under the PM's name. Questions, Words to write and the app map are dropped, their jobs on the truth map (D707). The
**Since 2026-12-16 everything the app does has one place** (D761): one step decides which feature each behaviour belongs to, and the
dashboard only shows it. Kavita's "Theme" settings, which its FSD never mentions, are a feature of their own, listed under "Settings" after the FSD's chapters, with their
tests; "Want to Read" lists all four of its behaviours, three of them under "Not in the FSD yet". Code places 224 of 272 and says why;
an AI decided the other 48, once each, for $0.19, and its answers are kept. **Each feature has one priority** (D768): "Customize: critical" covers its 13 behaviours and no other settings page. **Every decision is made under Rulings** (D762): the PM is asked once about a
whole feature the FSD never mentions ("The app has Email settings. Should the FSD say so?"), not once per button, and either writes a sentence for it or takes it out of
the app. A feature ruled out has its tests marked "to be removed" at once; they go when a developer takes the feature out. The PM ranks tests by FSD section. The
other pages (Releases, Settings; Contents dropped, D712) are being built next (D711); a real PM's try waits until after them. How it
works: `docs/dashboard.md`.

## How work gets checked (why things take the time they do)

- **The bar, set before building:** each layer gets a target agreed in advance, and it can't move afterwards. Layer 3's was: no wrong ✅, at least 95% of steps found, every guess explained, rebuilds byte-for-byte identical, nothing skipped silently (D177).
- **The answer key:** a fresh AI agent reads the app's source and writes down what the right answer is. You approve some of it, and stangent's output is scored against that key.
- **Fresh checks:** after building, a separate agent with a clean context looks for mistakes. That way the agent that built something never grades its own work (D61, D158).
- **General fixes only:** a fix that helps only one of the three test apps counts as a fault, because the rules have to work on any project.

## Where things stand today (2026-12-13)

- Everything is merged into `main`. Phases 4, 5, 6, 7 and 7b (agents, testing, PR review, CI, releases) are done since this page's
  last full rewrite; their rows above are current.
- Phase hk, housekeeping (D658–D662), done: every phase reads the newest version of what it uses (D659); the roadmap and open
  questions brought to today (D660); the developer pages (layer 4) closed as done with known gaps; 1d's part 2 dropped.
- Phase 8, the dashboard: grilled and designed (D664–D673); the truth map (D674); Home, ruling from the page, the FSD's
  words and Save, so a PM works without Claude Code (D705, 2026-12-13); the FSD to read and print (D706); test coverage
  with the PM's priorities and edge-case answers, saved from the page (D708). Ruling "the app is right" now changes the FSD's
  sentence in the same save (500 MB becomes 100 MB), or takes it out when the app never did it (D760, 2026-12-16).
- Guardrails G.1–G.3, built 2026-12-12 (D684–D691): agents that build and run code do it in a sandbox with the network
  off (.NET still runs with the network, with a warning); text from tickets, comments, code and PRs is fenced as data, not
  orders; run data can't be committed by accident. The cost cap now holds for parallel jobs whatever the timing (D700, D701).
- The audit trail, built 2026-12-12 (D697–D699): every version of a ticket kept, runs never wiped, one run log
  (`stangent audit PROJ-12` tells a ticket's story in order), posted text kept, a fix commit names its run, costs, stops
  and refusals recorded.
- Built 2026-12-13 (D702–D704): a bug with no ruling is the temporary truth, its failing test written from the ticket while
  the PM is asked; the coding agents get the online skill packs too, after the repo's own, plus packs picked per codebase
  (EF Core, AI/ML, number crunching, tests); `skills check` and `skills packs` say whether each pack changed upstream, and
  that no pack yet teaches writing a secure web API.
- Not built, by choice: guardrail gaps G.4–G.13 are proposals in `improvements.md`; audit AU.4–AU.6 and AU.10 only if a
  client or regulator asks.
- The dashboard reshaped as one main page and built, 2026-12-14 (D712–D730): tickets linked to the truth map, "Post to
  KEY" after Save, areas with each behaviour's three parts. Then one real PM tries it on one real project.
- Set aside by you, not dropped: 7b's real GitLab pipeline result and Jira's own status move.

## Words you'll see

| Word | Means |
|---|---|
| **D123** | Decision number 123. One line each in `decisions.md`, full text in `decisions/` |
| **Layer / Phase** | Layers are the rebuild's order (1–7). Phases (0, 1a–1d, 2a–2c, 3…) are the original build, still running |
| **FSD** | Functional spec document: what the app should do. It arrives as the client's Word, PDF or Excel file; after import it's the chapter files in the repo |
| **Chapter file** | One Markdown file per FSD chapter, under `specs/fsd/<doc>/chapters/`, the copy the PM edits |
| **Ruling** | The PM's answer to one review finding, kept in `rulings.yaml` until it's written into the FSD's words |
| **Truth map** | All the PM's rulings for one FSD, built by code (`.json` for agents; for the PM a view: `specs/fsd/index.md`, one summary per area, one file per module, D415); tickets are judged against it |
| **Point** | A function or method in the graph |
| **Flow** | One user or system action, laid out step by step by code |
| **Area** | A group of flows (one part of the app, as its users name it), confirmed by a person once |
| **Tie** | A flow two or more areas could hold; code lists the choices and a person picks one |
| **✅ / 🟡 / ❓** | Proved by code / a labelled guess with its reason / code can't see it, with why |
| **Bar** | A layer's pass/fail target, frozen before it's built |
| **Key** | The hand-checked right answers a layer is scored against |
| **Fresh check** | A review by a new agent with no memory of the build |
| **Contract** | The agreed file format one layer hands to the next (e.g. `flows` v2); changing one flags the layers that read it |
| **Gate** | One of layer 4's three pass/fail checks, run in order (D280) |
| **Handled error** | An error some code higher up catches, so the flow doesn't stop there |
| **Shared guard** | A refusal many flows share (a login or role check); the page counts it instead of repeating it |
| **Bundle** | Everything a developer's AI needs for one ticket, put together by code |

## Keeping this page current

Update this page when a layer changes status, or when a decision changes what a part does. One line per change is enough. If it grows past two screens, cut it down rather than adding to it.
