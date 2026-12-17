# Improvements: done and rejected

**Built or rejected items, kept word for word for what was built and why (D134).** Not a list of work: what's decided and unbuilt is on [`roadmap.md`](roadmap.md), and what's undecided is in [`improvements.md`](improvements.md). An item whose note says "Rest on `roadmap.md`" has its unbuilt part there.

Sections keep their numbers in both files. The owner's list, kept as given, with a status against each item. Here's the full list, grouped by area. Each section ends with a line on why it's ahead of Stangent, based on what the review says about Stangent.

## 1. Explaining how the app works today

- Every fact has proof. Each statement gets a permanent id and a code citation (`repo/path:lines`).  
  *Built in 2.3 (D118). A ledger per page holds the ids, and `path:lines` and the commit come from the graph by code, beside the page. A dirty tree writes none, and the page says why. A page from before gets them from `stangent spec cite`, with no AI.*
- Ids are never renumbered or reused, so links from findings, answers and the FSD stay valid.  
  *Built in 2.3 (D118): the same words, or a rephrase with the same symbols alone in its section, keep the id. A retired number never returns, and a link citing one drops back, reported.*
- Three kinds of statement are kept apart: what the app does today, the required behaviour for a new app, and findings or open questions (`X` and `Q` ids). Opinions can't pass as facts.  
  *Built in 2.4 (D118): findings have permanent `X-0001` ids, questions already had `Q-0001`, and `trace check` rejects evidence citing a finding. "A new app" isn't Stangent's job, so that part is the FSD.*
- Findings get a severity from one shared scale, graded by the effect on users on the path they actually take.  
  *Built in 2.4 (D118): `blocker`, `major`, `minor`, `cosmetic`, starting `ungraded`, set by a person through the decision path. Since 2.5 the disprove step can suggest a grade, shown beside it; a person still sets it.*
- A second agent tries to disprove every finding. It assumes each claim is wrong until the code proves it, and checks whether the code path is actually reached. Separate "gap finders" look for what the first pass missed.  
  *Built in 2.5, reversing D62 (D119): off by default, and not shown to help until the owner's paid re-score runs. Not tested: `undocumented` screens found by code, which have no FSD quote. Since the fresh check, a refuted or unreachable finding leaves the BA's queue only for a developer to confirm or send back, because a quote can't show it's relevant. **Not done:** gap finders; the step only removes findings, so it can't raise what's found.*
  *Rest on `roadmap.md`: X.1 and X.16.*
- The call graph handles real C#. It resolves interface calls and DI registrations, and shows every entry point (endpoint, page, job, handler) that reaches a method.  
  *Roslyn graph with DI and impact answers, scored on real repos. Known gaps: code dispatched by interface or name, and framework-run code (D109). Recommend: close them in Phase 4 as decided.*
  *Rest on `roadmap.md`: the graph's blind spots, Phase 4.*
- Scripts generate navigation and numbering, so agents can't break links or page order.  
  *Code numbers statements and renders pages (`PageRender.cs`). No generated navigation. Recommend: do, small.*
  *Since built as T.7 (D131).*
- Script checks on every output: coverage (`doc-check`), broken links (`docs-lint`), plan order (`plan-check`), and that no client data leaks into the tool (`prompt-lint`).  
  *`spec check`, `trace check`, `req check`, `phases check` and `data check` (client data, D113) exist. Coverage, broken-link and plan-order checks of this kind are per product.*
  *Since: broken-link and duplicate-id checks built as T.6 (D126).*
- The client's code is read-only, enforced by a hook (`guard-app.js`), not just by instructions. Agents can't edit, build, run or use git in the app repo.  
  *Headless runs are limited by permission rules (D60, D86), with no hook. Bug proof has to build and run the app (D75). Recommend: not as written; read-only for analysis steps only.*
  *Since built as T.8, for analysis steps only (D126).*

Ahead of Stangent because Stangent's reference pages are summaries, and its discrepancy check failed its quality bar. These pages carry evidence and are independently checked.  
*Partly fair: Stangent's statements do carry checked citations and a fresh verifier (D62). The failed bar is real (D68, D99).*

## 2. Keeping that knowledge current

- Updates from a release diff. `reconcile` maps each changed file to the pages that cite it (only overlapping lines count) and updates just those pages.  
  *`spec stale` finds pages per PR and regenerates them on merge (D55), but per whole page, not by overlapping lines. Recommend: do.*
  *Rest on `roadmap.md`: I.2, built and off.*
- A second agent re-checks the updated pages against the new code.  
  *The fresh verifier runs on regenerated pages (D62). A page fixed after its findings isn't verified again.*

Ahead of Stangent because stale-page detection is only planned there (Phase 7).  
*Wrong: `spec stale` and `plugin/ci/spec.yml` have been built since Phase 2a.*

## 3. Bringing the Word FSD in

- Exact conversion with no AI guessing. The Word XML decides the structure and pandoc renders the text. Nothing is made up.  
  *Code only, with our own renderer and no pandoc (D52). Tracked changes now stop the import rather than resolve silently (D116).*
- Fails loudly instead of quietly degrading. It checks for tracked changes, merged or nested tables and missing heading styles before converting, and never guesses headings from bold text.  
  *Missing headings and unreadable files stop the import, for PDF and Word (D111). Tracked changes stop a Word import unless `--accept-changes` is given; nested and merged tables are listed; a code check compares every word (D116).*
- Handles messy real-world Word files:
   - six heading levels, and tracked changes including moves  
     *Tracked changes stop the import; `--accept-changes` imports the accepted view, and moved text comes in once (D116).*
   - embedded Excel saved as one CSV per sheet  
     *Saved under `attachments/<A-id>/`, one CSV per sheet, linked from `document.json`, with `document.md` unchanged (D123). Only on hand-built files.*
- Lists everything it couldn't bring in exactly, so nothing is lost silently.  
  *Done for PDF, with stated gaps (D111), and for Word, where a code check compares every word per section on each import (D116). Each import now has a verdict and a report, grouped by kind (D122). Not yet measured on a file saved by Word itself.*
- Encrypted or protected files stop the run with instructions. It never works around the protection.  
  *`pdf_locked` for any protected PDF (D111); `docx_locked` for a Word file with a password, saying how to get a copy that can be read (D122). A sensitivity label stops it too, with `--allow-label` (D122).*
- Fast on a real FSD: about 360 sections and 150 tables in about 18 seconds in the pilot.  
  *A 717-page Word file imported in 1.9 seconds.*

Ahead of Stangent because Stangent's AI extraction produced 109 requirements but acceptance criteria for only 12, and the review worried about the spec becoming "another source of hallucinations". This step can't hallucinate because no AI is involved.  
*Compares different steps: Stangent's conversion uses no AI either. The 12 is partly by design (D99 forbids inventing outcomes).*

## 4. Stable section ids across FSD versions

- Section ids survive edits, moves, renames and splits.  
  *Built in 2.2 (D117): a permanent id beside the number. A split or merge is a person's call, since only exact signals match on their own.*
- A new Word version comes in as a candidate, with a section-by-section list of what changed (`SECTION_DIFF.md`).  
  *Built in 2.2 (D117), for `.docx` and `.pdf` alike. The current version serves until a person promotes.*
- Doubtful matches are never guessed. They're listed for a person to decide, and promoting the candidate is refused until they're settled.  
  *Built for sections in 2.2 (D117), by code with no AI. Requirements stay with 2c step 6 (D99).*
- Removed ids are kept and marked removed, never reused.  
  *Built for section ids in 2.2 (D117), on the ledger. Requirement ids come with 2.3.*

Ahead of Stangent because stable requirement ids are still in progress in Stangent's Phase 2c. These are built and tested on a real FSD.  
*Fair.*

## 5. BAs changing the FSD, with approval

- Approval safety rules:

Ahead of Stangent because Stangent has designed approval states but not a working edit-and-approve workflow for BAs.  
*Fair.*

## 6. Checking the FSD against the app

- Whoever finds a difference never verifies it. A separate agent re-checks it in a fresh context before the BA sees it.  
  *Built with the disprove step (D119), off by default and not yet proven; the re-score stopped at 11 of 62 calls.*
  *Rest on `roadmap.md`: X.1.*
- Only today's behaviour counts as evidence. The reference's opinions and its own findings can never back up a claim.  
  *Links quote the FSD and page statements only (D53), and since 2.4 `trace check` rejects evidence citing a finding (D118).*
- A script checks every citation: the id must really be on the cited page, and in the right part of it.  
  *Quotes and ids are checked word for word (D53, `trace check`).*
- Every finding is stamped and weighed. It records which code commit it was checked against, and how strong the evidence is: backed by a test, by code only, or weak.  
  *Built in 2.4 (D118): each finding carries `evidence` records with the commit, the strength (`stated`, `read`; `ran` only with a real run) and who checked it, filled by code and validated by `trace check`.*
- Findings stay marked "unverified" until code confirms them. Nothing is overstated.  
  *Unverified until a person approves (D53); findings are off by default (D68). Since 2.5 a verdict can mark one as the AI's reading, `read`, never `ran`, and a refuted or unreachable one leaves the BA's queue only for a developer to confirm; off by default and unscored (D119).*
  *Rest on `roadmap.md`: X.1.*
- The BA decides each finding, and can say "the reference is wrong", which sends it back to the reference's owner.  
  *Built in 2.5 (D119): `page-wrong`, with `decided_by` from git. The page goes stale for its owner, is listed in `spec stale`, and writing it again sends the finding back to the BA.*
- Only what changed is re-checked. A new import re-checks just the units whose pages changed. Decided findings go back to "recheck" if their evidence changed, or "gone" if it disappeared.  
  *Unchanged inputs are reused (D18), and a changed quote drops its decision (D58), now marked `recheck` with the old decision visible, or `gone` with its id kept (D122). 2.6 stopped a finder's re-run re-paying the judge for the same pages. Re-judging a stale page's links is decided, not built (D99).*
  *Rest on `roadmap.md`: a stale page's links are judged again (D99).*
- Reference gaps are kept out of the BA's queue. "The reference doesn't cover this" goes to a developer, not the BA.  
  *Built in 2.5 (D119): a `page-gap` verdict goes to developers, listed in its own group. Off by default and unscored until the re-score runs.*
  *Rest on `roadmap.md`: X.1.*
- An alias map records names that differ between the FSD and the screens.  
  *Built, off, not shown to help: `aliases` in `specs/fsd/<doc>/table-map.yaml`, for comparing tables with the code (C.2, D124). Names on screens aren't compared: the link judge still reads those itself.*

Ahead of Stangent because Stangent's discrepancy check failed its bar, with about 44% false alarms on requirement linking. The review also says Stangent is missing a proof trail, which this builds into every finding.  
*The 44% is real, measured on a planted FSD.*

## 7. Engineering discipline

- Scripts handle everything exact; agents only judge. Agents never decide state.  
  *D18, D60: `check` records results, never the agent.*
- All state changes go through one module that rejects illegal transitions and keeps a history.  
  *`src/Stangent.Core/State/`, eleven lifecycles (D114). What one command returned stays a plain field. A test scans the source, so a new write can't slip past it.*
- Stuck locks are never broken automatically. A person clears them after being asked.  
  *Stangent's locks are OS file locks, released when a process ends, so none get stuck. A hung process still blocks until its timeout.*
- No client data goes into the tool's repo, and that is checked.  
  *`stangent data check` runs in CI (D113): tracked documents need a reason in `.stangent-data-allow`; client terms stay outside the repo. It reads the current tree, not git history, and CI has no terms file, so CI checks documents only.*
- Honest pilot notes record misses and what was changed because of them.  
  *End-of-phase reports and `decisions.md`.*

Ahead of Stangent because the review's main ask, "evidence provenance" (a proof trail for every finding), is already how this works.  
*Partly: Stangent checks citations but records no evidence strength or commit per finding.*

## 8. Proposed from comparing a fuller workflow (2026-11-04)

All proposed, none decided. Stangent's own file layout stays; only the ideas count. Letters give a suggested order: seams first (S), then A, C and E. *All built since (D120 to D124). What stays off until a test is on `roadmap.md`.*

**Seams, first**

- F.1 · Every component has a switch, and a run says which were on (D120).  
  *So the test phase can run the flow with each one off. Some exist: `history.enabled`, `fsd.findings`, `fsd.disprove`, `detectors`. Recommend: do first.*
- S.0 · A test of the whole flow with fake AI answers: import, links, promote, disprove, impact, as one run.  
  *`WholeFlowTests.cs`; what it found is in `phases/0-foundation.md`. Five things wait on the owner, as skipped facts.*
- S.1 · Links store a section's permanent id as well as its number.  
  *Links cite numbers, carried across on promote (D117). Keep the number for old hashes. Recommend: do.*
- S.2 · Import problems become structured: kind, section, detail.  
  *`problems` are plain lines, and comments use a fixed text shape no product code reads back. `source-document` v3. Recommend: do before the report and questions.*
- S.3 · One set of import steps every format fills in, and ticket attachments use the same path.  
  *Comments and tracked changes are Word only; `Pull.cs` converts `.docx` but not PDF, which D111 left open. Recommend: do.*
- S.4 · Connect or plainly label what Phase 1 and 0 built and nothing uses.  
  *Only graph code reads `opens-screen` lines; `ran` evidence has no source; Tickets don't use the evidence shape. Recommend: label now, connect when a step needs it.*

**Bringing a document in**

- A.1 · Re-read the same file with a newer build, through the candidate flow.  
  *`fsd reread <doc>`, from the archive's original, comparing text (D122).*
- A.2 · One readable import report with a verdict: OK, OK with warnings, or failed.  
  *`verdict` on the result and `import-report.md`, from structured problems (D122).*
- A.3 · Sensitivity labels stop the import, and a locked Word file gets its own stop with plain instructions.  
  *`document_labelled`, `--allow-label`, `docx_locked` (D122).*
- A.4 · When a Word file has no headings, list the bold lines that look like headings.  
  *In the `no_structure` error's details, up to 20, by paragraph. It still never guesses (D122).*
- A.5 · Excel follows the same steps: each sheet a section, merged cells expanded, hidden sheets and comments listed, values shown with the formula noted, very large workbooks flagged.  
  *`.xlsx` and `.xlsm`, by code (D123). No real Excel FSD has been seen: hand-built files only.*
- A.6 · Ids for tables, pictures and attachments, kept in `document.json`.  
  *`T-`, `F-` (D122), and `A-`, each with its section (D123).*
- A.8 · A section's fingerprint includes its attachments.  
  *`contentHash` beside `textHash`. The same words with other files read `modified`, naming the file; an older document falls back on the text (D123).*
- A.9 · A person approves the first import, in a spec-only PR.  
  *A switch, off by default: `fsd approve` (D122). Stangent opens no PR; a spec-only PR is the team's own. Removed by D388 in phase fs layer 5 (D395): committing the chapters approves a first import (D385).*
- D.1 · Section-level approval of a new FSD version (D128): approve or reject per changed section, `--partial`, readable section files under `specs/fsd/<doc>/sections/` (D142).  
  *Built, off (D150); removed by D388 in phase fs layer 5 (D395): a new file is compared three ways and taken section by section with `fsd take`, and the commit approves (D385).*
- A.10 · `fsd outline` and `fsd show <section>`.  
  *By code, by permanent id or number (D122).*
- A.11 · `fsd export`: one file per top-level heading, long chapters cut one level down, generated, never read back.  
  *Into `.stangent/fsd/<doc>/export/`, which git ignores; `document.json` stays the record (D122). The limit is a stated setting, 1500 lines.*

**Checking the document against the app**

- C.1 · Every section is linked or marked "not in code" by a person, with its attachments listed.  
  *`coverage` in `trace check`, and `fsd not-in-code`, by code; it reports and doesn't fail (D122).*
- C.3 · A decided finding becomes `recheck` or `gone`.  
  *`standing`, beside the drop-back, which is unchanged. A decided finding that goes away keeps its `X-` id; one nobody decided doesn't (D122).*
- C.5 · BA decisions `accepted` and `not a difference`.  
  *`accepted` and `not-a-difference`, in `trace-links` v4 (D122).*

**Everyday use**

- E.1 · A status for a document: where it stands, what's waiting, who it waits on.  
  *`fsd status` and `/stangent:fsd-status`, by code, with the next command (D122).*
- E.3 · Run one chapter and see its cost before the whole document.  
  *`spec-run.sh --chapter <n>` and `fsd disprove estimate --chapter <n>` (D122). The estimate covers the disprove stage only; nothing estimates the link judge.*

## 9. The owner's bulk decisions (2026-11-04, D125)

Marked down, not built. A ☑️ with a test note is taken in and stays off until that test. *What was still unbuilt or off on 2026-11-05 is on `roadmap.md`; the rest was built (D126, D131).*

**Improve what we have**

- I.1 · Pages generated only when a section or ticket needs them, as the normal path.  
  *Built: `spec needed`, `spec-run.sh --for-fsd` and `--for-ticket`; `--stale` no longer includes pages never written, `--new` does (D131). 113 of 718 ran on Sonarr.*
- I.5 · The diff shows `renamed` and `split` as their own outcomes.  
  *`renamed` already was. `split` shows apart, and stays a person's call (D126).*
- I.6 · Similarity ranks suggestions for doubtful matches and never decides.  
  *Built: `suggestions` in `fsd diff`, by shared words, no cut-off (D131).*
- I.7 · Embedded originals go to the archive, not the repo.  
  *Built: at any depth; the record says where (D126).*
- I.9 · Check prompt caching on headless calls.  
  *Looked: one-turn calls write 7.62M and read 0.72M, so caching mostly costs there; multi-turn pays. Not changed (D126, `phases/2c-spec.md`).*
- I.10 · Refused driver steps exit nonzero.  
  *Built: exit 1, the rest goes on (D126).*
- I.11 · Confirm a Word table of contents is removed, with a test.  
  *It wasn't. Fixed and tested; Sonarr byte-identical (D126).*

**Take: cheap, no AI**

- T.2 · A hard stop: an estimate and `--max-cost` before every paid step.  
  *Built: a cap or `none` is required; limits noticed; what code can't see is in `docs/foundation.md` (D126).*
- T.4 · A warning when a page is behind the code, where it's read.  
  *Built: `spec read`, `spec ask` (D126).*
- T.5 · A check that a run didn't change the app's files.  
  *Built: `run-check`, in the drivers (D126).*
- T.6 · Broken-link and duplicate-id checks.  
  *Built: `spec content-check`, in CI (D126).*
- T.7 · Generated navigation and footers.  
  *Built: links and a footer on each page, `specs/reference/index.md` (D131).*
- T.8 · Client code read-only by hook, for analysis steps only.  
  *Built: `read-only-hook.sh`; never on the reproducer (D126).*

**Not taking**

- Other tools' file layout and names.  
  *Owner.*
- Windows and GitLab-specific setup.  
  *D24 keeps these behind adapters.*
- Claude merging clashing edits without asking.  
  *Nothing can check it (D18).*
- Similarity cut-offs deciding matches.  
  *Tuned numbers; can flip meaning silently.*
- A repo survey agent.  
  *The graph does this job.*

## 10. From comparing a step-by-step journey workflow (2026-11-05, D129)

- J.2 · The FSD's journeys and scenarios stay.  
  *Extraction built; Sonarr gave 0 journeys from 109 requirements, and no real document has produced one yet.*

## 12. From building Phase 7b layer 1 (2026-12-05)

- RL.3 · The rewrite may answer "can't without the other ticket" (D649).  
  *Bar 5b: of 10 rewrites passing code's four checks, one stubbed the class the left-out commit created (an allowed-hosts check
  that always passes) and one changed only a comment, because the feature it guards came with the left-out commit. Both said so
  in their summary, but both would be offered. Recommend: the adapter's answer gains `possible: false` with why; code then
  records the rewrite as not possible, never offered, and the person holds the ticket back or adds the other one. Cheap; it
  doesn't catch a stub the adapter doesn't own up to (only the person reading it does).
  Built 2026-12-10 (D657): the adapter may answer `possible: false`, editing nothing, `summary` saying what's missing and
  which ticket brings it; code then runs nothing, gives no retry, records `notPossible`, never offers it (`release continue
  --rewrite` refuses), and the stop says hold the ticket back or add the other one; dropped, the record says why in the
  adapter's words.*

- RL.4 · A release record says when it was last read (D651).  
  *On the Sonarr fork, PR #11 and #14 were merged, but their records on `stangent/releases` still say "not merged": no
  `release status` ran for them after the merge, and the fork has no `release-status` job. A reader can't tell a stale record
  from a true one. Recommend: each record keeps `status.readAt`; the records MR's list and the record's table show it ("read
  2 days ago"), and `release status` with no `--branch` reads every record not yet `passed` or `failed`, as D637 (5) says.
  Built 2026-12-10 (D656): `dates.statusRead`, stamped on every good read and written even when nothing else changed;
  shown as a date ("status read 2026-12-08 14:02 UTC"), not an age, in the record's table and the records MR; a read
  time alone only goes onto an open records MR (else merging it never ends). `release status` with no `--branch` already read
  every record not final.*

- RL.5 · `release show` after a passed rewrite printed an error cut at its start (D651).  
  *Bar 5b's `show-*.md` files hold `{"ok": false, "error": {"message": "ealthCheckReason.AllowedHostsNotConfigured, …"}}`:
  the rewrite's own text, its first part lost, returned as an error. Not looked into; the runs' `rewrite-*.log` say each passed.
  Recommend: reproduce on the 5b clone, fix at its cause, a test.
  Built 2026-12-10 (D655): Stangent was right; the bar 5b harness read `release show --format md`'s Markdown as JSON and
  kept its last 800 characters as an error. Fixed in `run_rewrites.py`, tested, and the ten `show-*.md` made again.*

## 15. From adding YouTrack (2026-12-09, D642)

- YT.1 · `release jira` gets a tracker-neutral name.  
  *It works with YouTrack too, but the command, `release.jira.status` and its messages say "Jira", and the release
  record's key is `jira`; a `Ruling:` reply from YouTrack lands in `rulings.yaml` under `jira:` and the PM view says "in Jira". Recommend: `release tickets` (and `release.tickets.status`), the old names kept as aliases;
  the record key stays (permanent), read under either name. Seen live (D652): posting to YouTrack, the summary says "under
  Hoh Kok Young's Jira login".
  Built 2026-12-10 (D654): `release tickets` with `release jira` as an alias, `release.tickets.status` with the old name still
  read, messages naming the tracker in use; the record's and `rulings.yaml`'s `jira` keys kept; the PM view says "on KEY by
  author".*
- YT.3 · `release jira` says when a release was already told.  
  *Found live (D652): run without `--post` on a release whose record already has `jira`, it shows the list and saves it as
  if it could be posted; only `--post` refuses (`already_posted`). Nothing is posted twice, but the person reads a list that
  won't go anywhere. Recommend: show what was posted (by whom, when, each comment and move) and save nothing.
  Built 2026-12-10 (D653): `release jira` on a release already told shows, from its record, who posted when, each comment
  and move and each failure; it reads nothing from the tracker, saves nothing and offers no next step.*

## Two caveats

- Most of the accuracy evidence comes from one app and small samples (one chapter, 22 findings). Stangent is tested on more codebases.
- The handoff between the reference and the FSD tool has no version check, so the strongest part of the list (section 6) depends on the reference's page format staying the same.  
  *Stangent has this covered: versioned contracts and `phases check` (D20).*

## From `roadmap.md`, frozen on 2026-11-05

History, not status: the marks below are how they stood. ✅ in Stangent, 🟡 partly, 🔨 being built, ☑️ decided and not built, ⬜ not decided, ❌ decided against.

### The overhaul: order of work

The one place for what comes next (D112). From the foundation up, applying `improvements.md`. Stops before Phase 4. ✅ when landed.

| # | Slice | What | Decisions | Needs the owner? |
|---|---|---|---|---|
| 0.1 ✅ | Evidence shape | One `evidence` contract, a Core type and validator: permanent id, citation, commit, strength, who or what checked it. Consumers move in 2.x | D18, D53, D62 | no |
| 0.2 ✅ | State changes | One Core module: a table of legal moves per kind, rejects the rest, keeps a history. Real lifecycles move onto it; result fields don't | D18, D58, D60 | no |
| 0.3 ✅ | Client-data check | `stangent data check`: terms kept outside the repo, tracked documents, run in CI | D56, D16 | no |
| 0.4 ✅ | Coverage measured | A script and a recorded number, no floor (D28) | D28 | a floor, later |
| 0.5 ✅ | Driver tests | The bash drivers tested from xUnit with fake `claude` and `stangent` on the path | D110 | no |
| 1.1 ✅ | Line citations | The graph answers symbol → `path:lines` at a commit, for 2.3 | D17, D25 | no |
| 1.2 ✅ | Playwright as evidence | Specs that open a screen become labelled links in the graph; `code-graph` bump if the shape changes | D45, D76, D86 | no |
| 2.1 ✅ | Word fails loudly | Tracked changes, moves, hidden text, comments, footnotes, embedded files, nested tables and vertical merges each stop the import or are listed | D52, D111 | no |
| 2.2 ✅ | Stable section ids | Ids that survive edits and moves; a new version comes in as a candidate with a section diff; doubtful matches go to a person; removed ids kept | D15, D99 | no |
| 2.3 ✅ | Stable statement ids | Ids never renumbered or reused; `path:lines` citations; commit stamped | D62, D54 | no |
| 2.4 ✅ | Findings carry evidence | Findings use 0.1 and 0.2; severity from one scale | D53, D68 | no |
| 2.5 ✅ | Disprove step | A second agent tries to refute every finding, reversing D62's "rejected"; page gaps go to developers; a "page is wrong" decision; an AI suggestion for a finding's severity (D118) | D62, D99, D58 | built and off by default; **the re-score is paid: prepared, not run** (estimate and command in `phases/2c-spec.md`) |
| 2.6 ✅ | 2c's leftovers | Only if they still apply after 2.5: `LinkRun.cs` review items, "no code found" on 56 of 109 | D99 | no paid run needed: three defects fixed; "no code found" is the failed links, not a bug |

Stop there. Phase 4 needs the owner: the order after 2.x, and the questions under "Open questions" in `decisions.md`.

**Follow-ups from 1.1 and 1.2 (D20, D115).** Done 2026-11-04: `code-graph` went to v4, and 1b, 1c, 1d, 2a, 2b, 2c and 3 were each checked by grep, tests re-run, and moved to `code-graph: 4`. Their code wasn't touched.

### Proposed, not decided

Every ⬜ and 🟡 item in `improvements.md`, with what it touches. The owner hasn't confirmed the list, so nothing here is a commitment until it moves to the order above or to "Decided, not built". Marks are as they stood before the overhaul; `improvements.md` holds the current ones. "Slice" points at the order of work. "Owner" means it waits on a question only the owner can settle.

| § | Item | Mark at start | Touches | Slice |
|---|---|---|---|---|
| 1 | Permanent id and `path:lines` per statement | ✅ | 2a, D62, D118 | done (2.3) |
| 1 | Ids never renumbered or reused | ✅ | 2a, D62, D118 | done (2.3) |
| 1 | Pages follow journeys | ⬜ | 2a, D54, D63 | Owner |
| 1 | Shared behaviour written once | 🟡 | 2a, D54 | Owner, with page shape |
| 1 | Today, required and findings kept apart, with ids | ✅ | 2a, 2b, D52, D118 | done (2.4); "a new app" isn't Stangent's job |
| 1 | Severity from one scale | ✅ | 2b, D68, D118 | done (2.4), set by a person; the AI's suggestion built (2.5), shown only |
| 1 | Second agent disproves findings; gap finders | 🟡 | 2b, D62, D119 | disprove built, off, not shown to help until the paid re-score (2.5); gap finders still to do |
| 1 | Call graph: every entry point on real C# | 🟡 | 1a, 4, D109 | Phase 4 (decided) |
| 1 | Adapters: Playwright, Razor, Svelte, SQL seed | 🟡 | 1b, D31, D65, D86 | 1.2 for Playwright; rest when a repo needs them |
| 1 | Generated navigation and numbering | 🟡 | 2a | after 2.3 |
| 1 | Script checks, including client data | 🟡 | 0, D18 | 0.3 |
| 1 | Client code read-only by hook | ✅ | 3, D60, D75, D86 | built, D126; analysis steps only |
| 1 | Runs reproducible, measured by a fresh session | ⬜ | 2a, D57, D79 | after 2.3; paid |
| 2 | Updates by overlapping lines | 🟡 | 2a, D55 | after 2.3 |
| 2 | Changed code no page covers is listed | ⬜ | 2a, D55 | after 2.3 |
| 2 | Stamp per repo for split apps | 🟡 | D4 | only if a real target is split |
| 3 | Fails loudly | ✅ | 2b, D111, D116 | done (2.1) |
| 3 | Messy Word files (parent item) | 🟡 | 2b, D111, D116 | 2.1 done; embedded Excel done (D123); EMF, draw.io, cross-references remain |
| 3 | Tracked changes including moves | ✅ | 2b, D116 | done (2.1) |
| 3 | Vertical merges expanded | ✅ | 2b, D116 | done (2.1); merges across columns stay blank |
| 3 | Embedded Excel per sheet | ✅ | 2b, D111, D123 | A.7 |
| 3 | PDF and PowerPoint | 🟡 | D111 | PowerPoint not decided |
| 3 | EMF to PNG | ⬜ | 2b | if a real document needs it |
| 3 | draw.io sources | ⬜ | 2b | if a real document needs it |
| 3 | Word cross-references as links | ⬜ | 2b | later |
| 3 | Lists everything not brought in exactly | ✅ | 2b, D111, D116 | done (2.1); not yet measured on a file saved by Word |
| 3 | Word comments become BA questions | 🟡 | 2b, D58, D116 | listed since 2.1; becoming questions still to do |
| 4 | Section ids survive edits | ✅ | 2b, 2c, D15, D99, D117 | done (2.2); a split or merge is a person's call |
| 4 | Candidate versions with a section diff | ✅ | 2b, D15, D117 | done (2.2) |
| 4 | Proven on a real version change | ⬜ | D56 | needs a document with two versions |
| 4 | First-run errors pinned as tests | 🟡 | 2b, D117 | a reviewed pair is pinned (2.2); no real first run yet |
| 5 | BAs change the FSD through Claude | ⬜ | D52, D12 | Owner |
| 5 | BAs never touch git | ⬜ | D99, D12 | Owner |
| 5 | A branch per BA, every edit a commit | ⬜ | D12 | Owner |
| 5 | Done is one step | ⬜ | D12 | Owner |
| 5 | Lead BA approves or sends back | 🟡 | D99 | Owner |
| 5 | Approval safety rules (parent item) | 🟡 | D99, D58 | Owner |
| 5 | Can't approve your own change | ⬜ | D99 | Owner |
| 5 | Approval never overwrites a later change | 🟡 | D58 | Owner |
| 5 | Approving asks for confirmation | ⬜ | D99 | Owner |
| 5 | Audit trail: who asked, who approved | 🟡 | D58 | Owner |
| 5 | Clashes between BAs | ⬜ | D12 | Owner |
| 5 | One command for what's next | ⬜ | plugin | Owner |
| 5 | One-line installer, pinned version | ⬜ | D1 | when BAs become users |
| 6 | Check against code or against the reference | 🟡 | 2b, D99, D119 | built, off (2.5): code first, unscored |
| 6 | Finder never verifies; fresh re-check | 🟡 | D62, D119 | built, off (2.5), unscored |
| 6 | Stamped with commit and evidence strength | ✅ | D53, 0, D118 | done (2.4) |
| 6 | Unverified until code confirms | 🟡 | D53, D68, D119 | built, off (2.5), unscored |
| 6 | "The reference is wrong" decision | ✅ | D58, D119 | done (2.5) |
| 6 | Only what changed is re-checked | 🟡 | D18, D58, D99 | 2.6 stopped one re-paid judge; a stale page's links still aren't judged again (2c step 6) |
| 6 | Reference gaps go to a developer | 🟡 | D99, D119 | built, off (2.5): sorted by the unscored step |
| 6 | Per-chapter report | ⬜ | 2b, D118 | still to do: 2.4 shows ids and severity in `trace check` only |
| 6 | Alias map for names | ⬜ | 2b | if real documents need it |
| 6 | Trial result (12 of 12) | ⬜ | D99 | a result, not a feature; the owner's denominator is open |
| 7 | All state changes through one module | ⬜ | 0, 2, 3, D18 | 0.2 |
| 7 | Every requirement traced to a test | ⬜ | 5, D10 | Phase 5 |
| 7 | Coverage floor, real tools | 🟡 | 0, D28 | 0.4 for measuring |
| 7 | No client data in the tool's repo | ⬜ | 0 | 0.3 |
| 7 | Hooks never block, tested | ⬜ | plugin | only if hooks are added |
| 8 | A test of the whole flow with fake AI answers | ✅ | 0, 2 | S.0; `WholeFlowTests.cs` |
| 8 | Every component has a switch, and a run says which were on | ✅ | all, D120, D121 | F.1 |
| 8 | Links store a section's permanent id as well as its number | ✅ | 2b, D117 | S.1 |
| 8 | Import problems become structured | ✅ | 2b, D111, D116 | S.2 |
| 8 | One set of import steps every format fills in, and ticket attachments use the same path | ✅ | 2b, 3, D72, D111 | S.3 |
| 8 | Connect or plainly label what Phase 1 and 0 built and nothing uses | ✅ | 0, 1, 3, D115 | S.4 |
| 8 | Re-read the same file with a newer build, through the candidate flow | ✅ | 2b, D117 | A.1 |
| 8 | One readable import report with a verdict | ✅ | 2b, D111 | A.2 |
| 8 | Sensitivity labels stop the import, and a locked Word file gets its own stop with plain in | ✅ | 2b, D111 | A.3 |
| 8 | When a Word file has no headings, list the bold lines that look like headings | ✅ | 2b, D111 | A.4 |
| 8 | Excel follows the same steps | ✅ | D111, D123 | A.5; hand-built files only |
| 8 | Ids for tables, pictures and attachments, kept in `document.json` | ✅ | 2b, D113, D123 | A.6 |
| 8 | Embedded files converted, linked from their section, and their text checked with it. A loc | ✅ | 2b, 2c, D53, D111, D123 | A.7; the check seeing them is off by default |
| 8 | A section's fingerprint includes its attachments | ✅ | 2b, D117, D123 | A.8 |
| 8 | A person approves the first import, in a spec-only PR | ✅ | 2b, D99 | A.9 |
| 8 | `fsd outline` and `fsd show <section>` | ✅ | 2b | A.10 |
| 8 | `fsd export` | ✅ | 2b | A.11 |
| 8 | Every section is linked or marked "not in code" by a person, with its attachments listed | ✅ | 2b, 2c, D53 | C.1 |
| 8 | Compare table facts by code | ✅ built, off, not shown to help (D124) | 1, 2b, D68, D56 | C.2 |
| 8 | A decided finding becomes `recheck` or `gone` | ✅ | 2b, D58, D118 | C.3 |
| 8 | The link judge can say `partial` and `unclear` | ✅ built, off, not shown to help (D124) | 2b, 2c, D53 | C.4 |
| 8 | BA decisions `accepted` and `not a difference` | ✅ | 2b, D58 | C.5 |
| 8 | Group small neighbouring sections into one unit when checking | ✅ built, off, not shown to help (D124) | 2b, 2c | C.6 |
| 8 | A status for a document | ✅ | plugin, 2b | E.1 |
| 8 | Ask "how does the app do X today?", answered from pages with citations | ✅ built, off, not shown to help (D124) | plugin, 2a | E.2 |
| 8 | Run one chapter and see its cost before the whole document | ✅ | plugin, 2b | E.3 |

**Order for §8 (D120, build first, test later):** F.1 and S.1 to S.4; then A.1 to A.4, A.6, A.9 to A.11, C.1, C.3, C.5, E.1, E.3; then A.5, A.7, A.8 (done, D123); then C.2, C.4, C.6, E.2, built switched off (done, D124). **Earlier suggestion:** S.0, then S.1 and S.2, then S.3, then Excel and attachments (A.5 to A.8), then C.1, then the C.2 pilot once its decision is made. The re-score comes before C.4 and C.6. Other A and E items fit in where they're small.

### Rows and cells replaced on the roadmap

Replaced by the items themselves, or shortened with the numbers kept in the phase report.

| What | Decisions | Phase |
|---|---|---|
| Journeys read from end-to-end tests by code, each step linked to its reference page; off by default, after the use-case runs, eShop first | D129 | 2a |
| Improve, still to build: pandoc as a second reader (I.12, held). I.1 to I.11 are built (D126, D131) | D125, D120 | when a document needs it |
| Take, still to build: Playwright settings for another repo; EMF, draw.io, cross-references and PowerPoint when a real document needs them (T.9, T.10, held). T.1 to T.8 are built (D126, D131) | D125, D120, D4 | next build |
| Take, then test (X.1 to X.19): off until its test, listed in `improvements.md` §9 | D125, D120 | test phase |

Phase 3's row:

| Phase | Delivers | Consumes contracts from | Provides contracts | Status |
|---|---|---|---|---|
| **3. Tickets** ([plan](phases/3-tickets.md)) | Jira ticket (through the Atlassian MCP) → context bundle for the developer's Claude Code: starting points, reference pages, FSD sections, impact, attachments; bugs reproduced by a failing unit or Playwright test before a fix; comments drafted by AI, posted by a person; proven on 50 Sonarr issues copied into Jira (D69–D81) | 0, 1a, 2 | `ticket-bundle` (v2), `ticket-update`, `bug-proof` | done, with two bars failed (D109) ([report](phases/3-tickets.md#end-of-phase-report)): right place Sonarr 90%, bitwarden held-out 88% ✅, beats keywords ✅, grounded ✅, repeatable ✅, Jira ✅, proof finds bugs 73% ✅; proof real 77% ❌, wrong reports 7/10 ❌, so the proof ships as advice only. Proof numbers predate the finder, D95, D104; re-run owed. Merged as [#2](https://github.com/hohkokyoung/stangent/pull/2), CI green |

### Built, moved from the roadmap's "Decided, not built" (2026-11-19)

*Built as phase tm (D367–D374, D408), measured (D406–D408) and closed (D409); [report](phases/tm-truth-map.md#end-of-phase-report). The row as it stood:*

| What | Decisions | Phase |
|---|---|---|
| **The truth map (D361, D362), planned (D365, [plan](phases/tm-truth-map.md)), not built:** the PM rules on every FSD-review finding up front, by FSD section, then code no section covers (code right / FSD right; keep / remove); each entry links to a flow, else an inventory screen (read-only, with an "App frame (on every screen)" group by a general root-component rule), else a graph node, else the file; a ruling is flagged again when its link changes; the fallback share is printed; email templates linked by file, and in the graph: a string constant matched to a template file of that name links the sending code to its template (🟡 when built at runtime; `code-graph` v6 → v7, consumers `needs review`, D20). Then `ticket prove` says whether a ticket is backed, contradicted or not covered, quoting the ruling, checked by code, and the bundle shows section text, not titles only. Rulings in a committed `specs/fsd/<doc>/rulings.yaml`, the PM fills each, who and when from git (D363). Keyed by FSD section id and quote (undocumented code by its link), kept when a run misses it; a third ruling `restated` holds the PM's own statement, which becomes the judge (D363). On anything unclear (not covered, a ruling not found again or flagged, a part match) `ticket prove` writes no test and the questions draft asks in Jira, posted by the developer; contradicted uses the same draft quoting the ruling (D364). The answer is a Jira reply starting `Ruling:`, pulled and drafted into `rulings.yaml`, confirmed by a commit (the PM by preference, a developer allowed); Jira author and git committer both kept (D364). Then D358's measurement on planted right and wrong tickets (`benchmark/tickets/kavita-fsd-rules/plan.md`, to be revised) | D96, D341, D358, D361–D364 | 2c, 3 |

### Built, from `improvements.md` §6 (2026-11-19)

- A truth-map entry reaches a ticket through the flow or screen it is linked to, not only through its files (found by KAVR-8, D409).  
  *Today the bundle's `truth` takes an entry only when one of its evidence files is a ticket file (D372 left screens out). On Kavita 115 of 118 entries cite only frontend files (most come from the left-out list, by screen), so a ticket whose finder lands on backend code gets nearly none. KAVR-8: the finder named `GenreRepository.cs`, right for the bug; the backing entry cites the Browse Genres template; the screen's own flow `screen-opens-browse-genres` walks into `GenreRepository.GetBrowseableGenre`. Recommend (code only, about half a day with tests): for each ticket file, the flows whose steps sit in it (`specs/flows/index.json`); an entry linked to one of those flows, or to the screen one of them starts on, applies too, marked `via: flow` or `via: screen` so the reproducer and the PM see it wasn't matched by file. Guard against a shared file (a repository many screens read) pulling in every screen's entries: above a few screens, list them as possible without making them apply. Check: KAVR-8 gets entry 128, the other eight tickets' bundles gain no entry that changes their verdict (free, re-run `ticket bundle` and score); then one paid `ticket prove` on KAVR-8, asked first.*
  *Built by D410 (method-level, not file-level: by file `SeriesRepository.cs` sits in 53 flows); free check: the key's entry in the bundle for 9 of 9 Kavita tickets.*

### Run, moved from the roadmap's "Decided, not built" (2026-11-19)

*D421's side-by-side was built (`benchmark/fsd-gate/`), run on Sonarr and failed its frozen bar (`benchmark/results/2026-11-19-fsd-gate-sonarr/README.md`, $3.66); D422 settles what follows. The row as it stood:*

| What | Decisions | Phase |
|---|---|---|
| **Layer 5's side-by-side (D320, D421), run 2026-11-19: FAIL, settled by D422:** the job is answering a ticket against the FSD. 12 Sonarr bug reports (4 code breaks the FSD, 4 works as specified, 4 FSD silent) written with their key by a fresh Opus agent that never sees the review or the planted key, checked by a second, sealed in `benchmark/fsd-gate/sonarr/sealed/` with hashes committed first. Side A: Sonnet 5.5 medium with the code and the FSD; side B: the same plus the 2026-11-18 merged review; 40 turns, $1 a ticket, one run each. One blind Opus grader marks verdict, section and code place (36 points). **Pass:** B +3 points with tokens within +10%, or no fewer points for 10% fewer tokens; build cost reported as a break-even, "misled" tickets reported. Steps: (1) free, **built 2026-11-19** (D421 (7)): `benchmark/fsd-gate/` runner, shuffler, scorer, 13 tests with a fake `claude`, fresh check's 12 findings fixed or mitigated; steps 0–4 run 2026-11-19 (D421 (8)); **steps 6–8 run 2026-11-19: FAIL** (D421 (9): A 35 of 36 for 462K tokens, B 36 for 453K; B never opened the review; tickets at the ceiling; $3.66 in all; `benchmark/results/2026-11-19-fsd-gate-sonarr/`); **settled by D422 (owner, 2026-11-19): the fail stands, no rerun, no Kavita; layer 5 stays as the PM's review feeding the rulings; tickets read the truth map, not the raw review**; was: (2) paid, asked: writer and checker, commit the hashes, both sides, grader, about $8–17 under `--max-cost 18`; (3) only if Sonarr passes: Kavita the same, about $8–17. The review job itself is reported beside it free: plain agent 26 of 30 for 105K tokens (D321) against layer 5's 29 for about 900K, a fail of the token rule as written | D421, D320, D341 | r5 |
| **Built 2026-12-03 (D574):** grading the PR explainer's risks: a blind second reader (`stangent-risk-reader`), the two risk lists compared by code by the lines they cite, a "prove it" check (`stangent-risk-prover`) on the ones they disagree on and, after the first measure, on agreed 🔴/🟠 too; quotes checked word for word. Measured: #3 and #5 met, #4 not on the bar's words (now ⚪), bar 3's P01–P09 no real risk ruled out, P10 unmeasured | D572–D574 | 6 |
| **Built 2026-12-03 (D594, Phase 7 layer 1):** CI builds the map of `main` from nothing on every run, with whatever history the checkout has; no saved map (replaces D42's shared graph) | D42, D582 | 7 |
| **Built 2026-12-03 (D594, Phase 7 layer 1):** `stangent ci tests` / `ci review` / `ci main`: picked tests on each push (map only, from the merge base), the review once they pass, the full suite after each merge, open PRs re-reviewed free keeping their AI sections | D564, D565, D578, D579, D581, D583, D586 | 7 |
| **Built 2026-12-04 (D596, Phase 7 layer 2):** reusable workflows `pr.yml` and `main.yml` called by tag, Stangent built at the caller's tag; `plugin/ci/spec.yml` removed; `docs/ci.md` says what a project adds | D587, D589, D596 | 7 |
| **Built 2026-12-04 (D596):** Stangent's release is a tag on its public repo, `v0.1.0` at `main`'s merge of PR #6; each project's CI builds it from source at the tag it names, plugin included | D576, D596 | 7 |
| **Built 2026-12-03 (D594, Phase 7 layer 1):** Easy to watch and retry: a summary line per run, safe re-runs, one automatic retry, Stangent's faults never block; two posting accounts each edit only their own summary | D584, D585 | 7 |
| **Built 2026-12-03 (D594, Phase 7 layer 1):** One standing bot PR keeps every code-made saved file current after each merge (flows, truth map and view, areas, test pages, inventory), `testedBy` kept by file hash; every run rebuilds the truth map before the review; AI words and slow checks never rerun in CI, listed instead | D588, D591, D592, D593 | 7 |
| **Built 2026-12-09 (D634, D635, Phase 5 layer 5), not committed:** edge cases of the project's own: besides E1–E6, `stangent-case-writer` may propose up to 3 new cases per flow each wording in its own words (`7.1 X1`), from the flow's code, spec sentences and rulings; code line-checks them and refuses one that is really one of the six; the PM's page lists them marked "not gated by a code fact" and the PM answers each (`tests answer "7.1 X1" gap|fine|clear`); a confirmed gap goes to layer 7; ids never reused; `test-words` v3; fresh-checked, four findings fixed (D635 (7)); a confirmed gap feeds nothing yet (D635 (1)) | D634, D507, D513 | 5 |

## From `roadmap.md`'s "Decided, not built", moved 2026-12-10 (D663)

Each row as it stood, with why it moved. Built or closed:

| What | Decisions | Phase | Moved because |
|---|---|---|---|
| **YouTrack beside Jira (D642, owner 2026-12-09), built 2026-12-09 with fakes, fresh-checked (D158, fixes in D642), committed on `claude/youtrack-tracker`; first live read, post and status move passed (DEMO-20; the move changed from a command to setting the field); left live: an attachment:** `adapters.tickets: youtrack` over YouTrack's REST API (not its MCP); `youtrack login`/`logout` with a permanent token in the keychain, sent only to `tickets.site`; read, post, status moves by the `State` command; saved answers replay; live ticket tests use YouTrack until the owner says otherwise | D642, D73, D624 | 3 | built (D642); its one live leftover, an attachment, is in "Checks owed" |
| **Phase 5, the app as a whole (D485–D494), decided and planned 2026-11-26 ([plan](phases/5-testing.md)):** (1) "tested by" per flow scenario, check and exit, by code, in the flows layer (runs vs written for it, ❌ none; written-for-it by code, then a switch-off check (the test must fail with the path switched off, D492), then an AI step only where a path can't be switched off, in critical and important areas, D489); (2) edge cases the code doesn't handle, proposed by AI from behaviour, spec and rulings, one per kind per flow, each kind gated by a code fact, checked by code, confirmed by the PM per kind, shown beside the handled ones (D491); technical exits grouped by input (D491); (3) the PM's whole-app view: behaviours in plain words, kind suggested (🔒 / 💼 / 🖥), tested, the PM's call critical / important / not needed in git, per area with flows overriding (D487); (4) missing tests through Phase 4's loop, most important first, each passing today and failing with its path switched off (D492); integration tests on the repo's own service setup, or with none a drafted setup, test base class and testing skill a developer confirms (D490); (5) per change, for any PR: behaviours touched, tests to run in three levels (D486: targeted, related through `graph impact`, the full suite when code's rules say so; blind spots raise the level; the full suite still on merge or nightly; replayed on past commits first), a warning on untested critical ones, for Phases 6 and 7. Bars frozen (D493). Its own pages, `specs/tests/`, by code area, linked both ways with the spec view (D488) | D485–D496, D10, D416, D424 | 5 | built: Phase 5 done (D538) |
| **Next, ground up (D156):** (1) foundation: model, effort and settings on every run record, a three-run repeatability check (*built 2026-11-08 as D161, fakes only; fresh-checked, faults fixed*); (2) code graph checked for what flows need on Sonarr, Kavita, nopCommerce, rebuilt where it falls short (*built, D163–D165; fresh check of N1–N5 found T1–T13*); (3) areas → flows (D154); (4) pages word only code's facts (P1); (5) linking: sentence ids, no AI candidate finder, sentences not requirements (P2–P4); (6) tickets: matcher parked, code signals first, comment templates (P5–P7); (7) unproven AI switches cut (P8) | D154, D155, D156, D138 | 0, 1, 2c, 3 | the rebuild's layers, each built, parked or closed (see the r2, r3, r4 rows) |
| **Before layer 3 is built, in layer 2 (built 2026-11-09, D181, r2 section 17; fresh-checked, section 18):** facts for code that runs when a screen opens (React mount effects, Angular `ngOnInit` and resolvers, MVC GET actions returning a view) and for system jobs (commands, scheduled tasks, recurring-job registrations), plus "queues" lines from code that queues work to the job that runs it (D173), plus the condition each call sits under (quoted code) and early exits (redirect or error returns, throws) (D174); URL, form and generated-client matches ✅ when constant and unique (D175); general rules, ❓ where the shape isn't the framework's usual one; a narrow fresh check (D158) | D171, D173, D174, D175, D156, D158 | r2 | built (D181) |
| **Layer 3, areas → flows (D154), being grilled:** flows first, laid out by code with no areas; a flow starts at a click or submit (one per handler), a screen opening or a system job (D171); a branch ends at the database, an outside call, a message sent, another screen (linked to its load flow), a hub, a ❓ or 8 real calls (D172); every such end is a link to another flow, explained by a code-made sentence with its proof line (D173); steps carry their quoted conditions, early exits end a branch, validation rules are a checks step (D174); 🟡 per step with its reason, listed at the top (D175); fixed rules for order, loops, names, load effects, exits and display-only parts, and byte-for-byte rebuilds; no AI in layer 3, the paid run moves to layer 5 (D176); then areas by a fixed folder rule, ties listed for a person, confirmed once in `areas.yaml` (D178); every flow shows name, start, actor, inputs, checks, steps, ends, scenarios, links, guesses and settings (D179); committed under `specs/flows/` and `specs/areas.yaml`, contracts `flows` v1 and `areas` v1 (D180); plan `phases/r3-flows.md`. **Bar (D177), frozen:** 15 flows (5 per repo), key written first by a fresh agent from source alone (~100–150K tokens, three approved by the owner); no wrong ✅, ≥95% of key steps, ends and conditions found, every 🟡/❓ explained, byte-for-byte rebuilds, no silent skips | D154, D155, D170–D180 | r3 | built: phase r3 |
| **Layer 4, pages in plain words (D156 P1), grilled 2026-11-12, bar frozen, not built:** pages for people, not the judge; code cuts each flow into a summary of items (ids, labels, every condition on the way), the page writer words only those, the linking judge reads the same summary; fixed page shape (In short → the user's tasks → refuses if → afterwards on its own → can't tell), who always shown, every sentence citing items, code checks citations, hedges, conditions and coverage; what a screen shows only from the texts flows hold, through the translation files (D252); a big area stays one page, sections by screen and by the message handlers answer, with a contents list (D253); one AI call per section, `pages prepare`/`check`, "In short" last, a section rewritten only when its items change (D254); bar frozen: code checks on every pilot page, three runs cite the same items in ≥90% of sections, ≥57 of 60 sampled sentences true by a fresh agent, the owner reads 3 pages, nothing else changes (D255); Sonnet 5.5 at medium effort, pilot `--max-cost 10`, ~$0.03 a section call (D256); pilot on 7 areas across Sonarr, Kavita, nopCommerce, after the owner confirms Kavita's and nopCommerce's `areas.yaml` (D257); old `specs/reference/` retires one reader at a time, the files in layer 7's cuts (D258); plan [`phases/r4-pages.md`](phases/r4-pages.md); **steps 2–4 built 2026-11-12** (D259–D266, `docs/pages.md`): pilot run 2026-11-13: bar items 1, 2, 5 passed, **item 4 failed on the owner's read, so the pilot stopped and the page shape is dropped (D270)**; **reader changed to a developer 2026-11-13 (D278; D272, D274, D275, D277 archived):** the page is code-made only, no AI step: per click that changes something (D271) a Mermaid flowchart with code's own labels (D273) and a scenario table with `file:line`; no paragraphs (D276); nothing hidden for being technical. The PM's product is layer 5's FSD comparison. `pages chart` is built (two rounds, uncommitted, not fresh-checked) with a PM overview chart that is now surplus. Shape accepted on a sample and the bar frozen (D279, D280: nothing lost by code; the page against the flow file on 9 clicks × 4 questions by fresh agents; the owner's read). Framework changes by share of flows (D281), chart cap 60 (D282, D286), one-line flows list their own stops (D287), fresh-check fixes to the page and gate 1 (D288, D289), gate 2 on the picked clicks whatever their size (D290); gate 2 failed 23/36, fixes being grilled: Identity calls sorted by verb in layer 3 (D291), browser pushes as steps (D292), receivers of shared-code sends listed and gated (D293), file writes as steps (D294), browser timers that do something as runs-later links (D295), repeated calls carry their changes (D296), skip rows worded positively and look-alike boxes get their line (D297); re-test the page only against the first grader's lists (D298), split answers ruled (D299), errors caught further up listed as handled (D300), filters that set context.Result are stops (D301), outside-service client libraries are outside calls (D302), builder calls (D303), check 2 fixes (D304); re-test 33/36, plugin outside calls and exit positions (D305); gate 2 passed 35/36; bound huge flows for gate 3 (D306, built 2026-11-14 with D307: selection clicks cut where code waits for a later action, heavy shared work shown once, distinct titles; next gate 2 and gate 3 again), a code-made note at the top of every page (D283), every box and row carries its flow-file step number (D284). **Left:** build the developer layout with those rules; remove the AI machinery (`pages sections`/`prepare`/`check`, the area writer, its schema, `spec-run.sh --pages`, the run records) and the surplus overview code, `components.pages` kept, off until gate 3 (D285); one narrow fresh check | D251–D307 | after layer 3 | built and parked: r4 done with known gaps (D660), its first fixes in r4's report |
| **Layer 5 as a command (D341), next, before layer 7:** `stangent fsd review` (prepare) → `stangent-fsd-reviewer` (read-only search, capped) → `fsd review-check` (quotes word for word, `file:line` real, one retry, failing findings dropped and listed) → `fsd review-merge` (two runs, `specs/fsd/<doc>/review.{json,md}`, contract `fsd-review` v1; v2 2026-11-16, D366: a fourth state, match, for the truth map); plugin agent, `fsd-review-run.sh`, `/stangent:fsd-review`. **Built 2026-11-15, committed `534b8e4`** (D341 (a)–(d): merge joins only unambiguous pairs, `maybeSameAs` for the rest; quote rule; stage on the state module; `fsd review-status`): free check on the saved Kavita runs 29 of 30 (gap 10, conflict 10, undocumented 9), 0 dropped; fresh check (D158) done, its 8 defects fixed. **Live 2026-11-18 (D399–D401): the built prompt scored 2–17 of 30 per run; back to D323's prompt with the FSD and the answer as files, 17 and 18 per run (gap and conflict at the measured level, undocumented 2 of 10 against 9); D400's coverage tried and removed.** **The left-out checklist (D403) built 2026-11-18** (contract `fsd-review` v3, `fsd-review-output` v3): code lists every screen and control in scope (Kavita 465, 39 ticked by code), the reviewer answers the rest covered-with-a-quote or left out, checked by code; tests, fake-`claude` driver check and fresh check (4 fixed) pass. **Live on Kavita ($1.91): 15 and 18 of 30, undocumented 2 → 8 of 10 but conflicts 8–9 → 1–3, about 370 left-out findings for the PM** (method.md H). Next: **D404, the checklist as its own call beside the D401 review** (built and fresh-checked 2026-11-18, committed `6e0dd33`): **live on Kavita 27 and 25 of 30 per run, merged 27 (undocumented 8, conflicts 9; method.md I, $2.94)**; **confirmed on Sonarr 29 and 29 of 30 (undocumented 10; method.md J, $1.91)**; how they reach the PM decided 2026-11-19 (D404 (5)): **D414, listed and asked on demand** (up front only gaps, conflicts, each section's matches, the reviewer's own left-out findings and whole screens left out: Kavita about 38 questions, not 105; a left-out control's entry stays blank, unnumbered, out of `done`, and is asked in Jira when a ticket lands on it), shown in **D415's PM view** (`specs/fsd/index.md`, then per document one folder per area with `summary.md` and one file per module, questions only, actor, journey, edge cases and a flowchart per question; replaces `truth-map.md` for the PM; `truth-map.json` unchanged), its actor, journey and edge cases worded by **D416** (code picks each linked flow's items by D273's rules, `stangent-view-writer` writes one line per item, code checks each maps to one item; paid with `--max-cost`, reused per flow; trusted by one frozen measurement on Kavita and Sonarr: 100 sampled lines per app judged by a fresh agent, the owner spot-checks 10, at least 95% true, cost asked first), not built; and **D417**, a keep comes with the PM's sentence (a bare keep refused; one already committed counts as blank until it has words). **All four built 2026-11-19, fresh-checked, not committed (D418):** free on a copy of the Kavita clone, 41 questions up front instead of 117, 64 listed; 70 of the planter's keeps are bare and now count as not answered. **D416's wording run and frozen measurement, 2026-11-19 (D419, $0.31; `benchmark/results/2026-11-19-flow-words/`):** only linked flows are worded (Kavita 8 flows, 63 lines, judged as a census; Sonarr 19, 131, 100 sampled); run 1 Kavita 93.7%, Sonarr 82%, below the bar, all 22 false lines from `FlowWords.Pick` dropping a condition's kind; fixed (each condition read as the flow's Markdown reads it), run 2 63 of 63 and 100 of 100 true. The owner's 10 agree with the judge: **D416 done**. Left: both condition readings raised in D419 (6) fixed by D420 (`null` reads "is null"; `truth-map` v3 holds readings). D402's live run through the fixed hook: done, Sonarr's 2026-11-18 runs (method.md J: both through `fsd-review-run.sh` with D401's hook fix, no retries, 29 and 29 of 30, $1.91), marked by the owner 2026-11-19 ("Mark it done") rather than paid again. **Matches back from the checklist (D405, built 2026-11-18, committed `6e0dd33`):** a covered item with a checked quote is a match for the PM; Kavita re-merged free: 51 matches, 26 entries; Claude's blind test rulings (23 confirmed, 3 no) committed in the clone (`1d58caa`); rulings group 366 left-out findings into 71 entries | D341, D321–D324, D337 | r5 | built: `fsd review` live 2026-11-18 (D341–D420) |
| **Playwright bugs through the fix loop (D425), decided 2026-11-19; built 2026-11-20 with fakes, not committed (D427); Sonarr's `fix.localFiles` now lists the `.stangent-app/` scripts and the Playwright setup (`e2e/` minus `e2e/stangent/`, 2026-11-20; a free `fix start SONB-4` put them in the worktree, then removed); SONB-4's first paid run passed checks 1–4 and stopped at check 5; check 5 is now screen-level for Playwright proofs (D428, built 2026-11-20); all five (SONB-3, 4, 5, 7, 8) `fixed`, every check passed, one fixer round each (fix runs $0.10, $0.16, $0.08, $0.14, $0.09; branches `stangent/fix-SONB-*` in the clone, not pushed, diffs not reviewed; check 4 found 0 specs near each change, so only the proof's spec ran); SONB-3's earlier attempt kept as patches in the session notes):** check 4's "nothing else broke" for a Playwright-proven bug runs the proof's spec file plus every Playwright spec whose screen the graph says reaches a changed point, the app started by the repo's scripts; a failing spec runs once more and fails only twice; no set found stays "not checked" (fails, D352). Unblocks Sonarr's 5 Playwright bugs | D425, D352, D356 | 4 | built: Phase 4 done (D484) |
| **Features through the loop, test-first (D426), decided 2026-11-19/20; items (1)–(4) built 2026-11-20 with fakes, not committed (D427: `stangent feature tests|tests-check|show|approve|slices|fsd|fsd-check`, `fix start --feature`, `feature-run.sh`, `/stangent:feature`); left: the measurement (5), planned and priced in `benchmark/features/plan.md`; **after D451–D456's fixes, 5 of 10 right (D457); with D458–D468, 7 of 10 across runs (D469: S2, S3 right), bar 1 (6) passed on the combined count; left: one full run of all ten on this build (~$6–7, asked first);** **D471 (a broad ticket gets its answers from Jira: the writer's questions posted as a comment, the replies read back on pull; in the benchmark a simulated answerer who knows the commit, counted apart as biased) built 2026-11-25 free with fakes, not committed (D472); measured 2026-11-25 (D473, $2.49): only S2's writer asked; the Jira path ran end to end, then S2 was lost at the writer's checks; K1 right, S7 green on wrong tests (didn't ask), S3 lost at the writer's checks; no result changed;** **D474 (a ticket with no criteria and under 15 words must ask) built 2026-11-25 free with fakes; measured 2026-11-26 (D475, $1.01): S7 and S8 both asked and were answered through Jira, neither reached the fixer (S7 lost at the approver's rewrite, S8 on the cap); rerun 2026-11-26 (D476, $1.24): S8 right (biased), S7 lost again; the approver's change round lost features (S2, S7 twice) on "still works" asks (D476); D477 (such an ask becomes a guard, a test that passes today and must keep passing) built and committed 2026-11-26 (`6a31037`); measured on S7 (D478, $1.07): the change round held with 2 guards, S7 green on tests the key doesn't match (D449 (5)); D479 (code names free, a user's words exact or asked; the benchmark adapts a key's names, apart) and D480–D481 (a test passing today set aside on the last attempt; "how this code is tested here" in the writer's input; the formatter puts the fix's own whitespace right; a guard may answer a place) built 2026-11-26 free with fakes, not committed; D483 (the fixer runs the nearest existing tests before handing in) built; measured (D481, D482, D484, $5.87): S7 right with names adapted (biased), S5 green with 218 of 221 key tests, S10 green with 106 of 108; not committed;** **measured 2026-11-24 (D450, $3.96): both bars failed, 3 of 10 right by the hidden key; the losses are in the test writer (4 refused or `cannot`, 3 weaker than the developers' tests); by bar 2 one slice becomes the default, not built, owner first;** its free harness built 2026-11-20 with fakes, not committed (D449: `benchmark/features/setup.sh`, `approver.sh`, `run.sh`, `score.py`), the pre-checks run (10 kept); next: the owner's OK to commit the sealed keys, then the paid run (about $6–7, `--max-cost 15`), asked first:** a test writer turns the ticket's acceptance criteria into tests at the lowest level that shows each (integration by default; unit for rules; Playwright for the screen), code checks each fails on today's code for the right reason, a developer approves them in their session, then they're frozen; code groups them into slices run in order on one branch (parallel only on disjoint files), checks 1–5 per slice; the FSD change drafted from the approved tests on the same branch, approved by the PM in the PR (`CODEOWNERS` on `specs/fsd/`), the truth-map entry pending until merged. **Order:** after D425; then the test writer and slices; then the measurement: about 10 real past Sonarr and Kavita features, code just before each, issue text as the ticket, the developers' tests hidden as the key (their tests must pass on Stangent's code), slices against one agent, about $10–25, asked first | D426, D350, D343, D320 | 4 | built and measured: Phase 4 done (D484) |
| **Where a value goes (D458), layers 1–3 built 2026-11-25 free with fakes, not committed (D459):** `stangent graph value`, the bundle's "Where the value goes", the test writer's `places` answers checked by code, the reach check at `feature slices`, the fixer given the list by default. **Measured 2026-11-25 (D460, $0.53): both failed: the second place was on every list and neither agent acted on it (S3's writer waved off `HttpUri.ctor`; the 3 bugs, 1 of 3 clean as before).** **Then D461 (owner: "Build second look"), built 2026-11-25 free with fakes, not committed:** after green the fixer's second look at every untouched place, each answer checked by code (`fix look`, `second-look-output` v1; `agent-run` v1/v2 gain the `second-look` check, the `look` step and `looks`, in place). **Measured 2026-11-25 (D462, $1.32): bar failed, 1 of 3 as before; the look fixed SONB-15's second place and lost it to a citation error; S3 stopped at the reach check.** **D463 built and measured 2026-11-25 (D464, $1.03): bar failed, but the look fixed the second place on 2 of 3 bugs, both lost to the look's input lacking the ticket text (my bug).** **D465 (the look gets the ticket) measured 2026-11-25 (D466, $0.94): bar passed, 2 of 3 clean (was 1 of 3).** **The nine already-clean D345 bugs measured 2026-11-25 (D467, $1.61): nothing worse, 9 of 9 clean; 11 of 12 in all (was 10).** **Left:** (a) features: S3 with a developer at approval (the benchmark's stand-in can't steer the writer's design); (b) **only on a measured need (D343):** real value tracking (which argument carries the value) in the C#, TypeScript and Python extractors, as a `code-graph` version; layers 1–3 stay, only the list sharpens | D458, D459, D343 | 4 | built (D459); its two leftovers kept as a short row in `roadmap.md` |
| **Project skills (D424), decided 2026-11-19; steps 1–2 and D429 built 2026-11-20 (D430–D432), not committed, fresh check pending:** step 1 ran free (Claude Code's init event; agents get the repo's committed `CLAUDE.md`, `AGENTS.md`, `DESIGN.md` and skills in their input, D430); the repo's linters are the fix loop's `style` check (D431); `stangent design scan|init|page --screens`, `stangent skills check|packs|add ui-design`, `/stangent:skills` (D432, `docs/design.md`). stack packs picked and built (D433: Microsoft `dotnet-webapi`, Vercel `react-best-practices`, Angular `angular-developer`; no Flask pack meets the bar). **(3) The D320 gate ran 2026-11-21 and failed (D434, D435):** Sonarr's 12 D345 bugs, with Sonarr's full set against none, 9 clean of 12 on both sides, B 121% of A's tokens ($1.70); no fix read a skill (no pack fits a backend bug). **D434's fail branch built 2026-11-22 (D437):** pinned packs (a skill folder with `PINNED.md` anywhere in it, so `ui-design` too) stay out of Stangent's agents' input, named in the fix report and under `skills check`'s `leftOutOfAgents`; `AGENTS.md`, `CLAUDE.md`, `DESIGN.md` and hand-written skills keep going in. Harness: `benchmark/tickets/skills_test.sh` (two bases per bug in `~/stangent-bench/sonarr-skills/`, a `--shared` clone). **Frontend gate ran 2026-11-22 and failed (D440, D441):** D434's set on Sonarr's 5 browser-proven bugs, 2 clean of 5 on both sides, B 142% of A's tokens ($1.33); no fixer opened a pack, even on React screen bugs; D437 stands. Harness `skills_test.sh --test skills-fe` (`~/stangent-bench/sonarr-skills-fe/`). **Phase 6 (D438):** the PR review checks code anyone wrote against the committed skills, packs included. **Left:** (4) learned-from-code skills, with a gate of their own (this one can't measure skills that fit). **Skills enforced in the fix loop (D442, D443, 2026-11-24):** a standards check after green (a violation goes back to the fixer with the rule and line), the same check serving D438's PR review in Phase 6; findings quote a confirmed rule and a changed line, checked by code; linter-expressible rules become lint rules (D431). Gate (D443): D439's learn step on Sonarr, the check blind on the 17 saved green fixes and planted breaks, pass at ≥ 80% caught and ≤ 10% false, bar committed before the run, about $3–4. **Built free 2026-11-24, not run:** `stangent skills review|review-check`, `stangent-skill-reviewer`, `skills-review-run.sh` (contract `skill-reviewer-output` v1, `docs/design.md`); the harness `benchmark/standards/standards_test.py` (plant, items, review, judge, score; dry run with a fake claude passes every phase). **Ran 2026-11-24 (D444, D445), passed, $2.38:** run 1 vacuous (bug fixes outside the rules); run 2 on 15 real Sonarr commits in the rules' folders: 12 of 12 plants caught, 1 real break caught (a migration number the developers fixed themselves three weeks later), 0 false alarms. **The check in the fix loop (D442 (1)) built free 2026-11-24 (D446), tested with fakes, not committed, fresh check pending:** after every code check passes, `standards` runs the reviewer on the fixer's change in its worktree (`stangent fix standards`, `fix-run.sh`), a kept finding goes back to the fixer; no rule files skips it; per slice for features (`docs/fix.md`). **Next:** the paid measurement on D426 features, asked first. Decided: skills for the target project's framework, stack and practices, for Stangent's own agents first (the fixer now, the test writer in Phase 5), which today load none (`--setting-sources ""`). Sources: reputable online packs (allow-listed, pinned, flagged by code), the repo's own (`.claude/skills/`, `CLAUDE.md`, `AGENTS.md`; `.editorconfig` and analyzers become fix-loop checks), and learned from the code (rules citing real `file:line`); every one confirmed by a developer in their Claude Code session during setup, clashes shown side by side, written as `.claude/skills/<topic>/SKILL.md`. **Order:** (1) cents smoke test: do skills load with `--disable-slash-commands`? (2) the repo's own files and checks, online packs for ASP.NET Core, React, Angular, Flask, the confirm walk; (3) the D320 gate on the D345 harness (Sonarr's 12 bugs, with skills against without, clean or symptom-patch, bar frozen first); (4) only then learned-from-code skills (paid, about $0.50–2 a repo). **Packs in tandem (D424 (5)):** the frontend design pack first, one skill, `.claude/skills/ui-design/` (D429 (6), D430 (3)): a conductor `SKILL.md`, the three packs unchanged in `before/` (design system), `during/` (`frontend-design`), `after/` (`impeccable`), one `DESIGN.md` they all follow; for the developer's session now, Stangent's agents once one builds UI; its measurement not decided. **The design system (D429, 2026-11-20):** the target project's, pulled from its CSS and theme files by code and confirmed by a developer; `DESIGN.md` and a tokens file in git, code checks the app's CSS against the tokens; tokens read from the app's own variables or theme files (only an app with none gets `design/tokens.json`); inconsistent values grouped with counts, the most-used proposed, the rest legacy, the check failing only new uses; an HTML page generated, never committed: tokens always, each screen screenshotted light and dark when `tickets.app` can start the app; free; built with D424 step 2, before D426 (5)'s feature measurement (owner: "okok"). **Step 4, learned-from-code skills (D439, 2026-11-22): first form built, committed `097d7b0`, its gate replaced by D443:** `skills learn` lists main folders and graph families at HEAD, `stangent-skill-learner` writes ≤ 8 area skills of ≤ 5 rules each citing 2+ lines, `skills learn-check` keeps only rules whose every cited line matches, written unpinned and uncommitted (`plugin/scripts/skills-learn-run.sh`, `docs/design.md`); harness `skills_test.sh --set learned` (learn phase at SONB-27's parent `4bdb040`, no fix in its history) | D424, D320, D345, D439 | 4 | built (D430–D443) |
| **Layer 7, the cuts (D342, owner "Yes, that cut", 2026-11-15):** the old link route behind `/stangent:fsd-link` (candidate finder, link judge, agree checker, disprover and its switches, requirement steps and the ticket matcher, claims and claim links, workflow files, test journeys) and P8's `spec-ask`, `judge-finer-verdicts`, `group-sections`, `security-flag` removed with their commands, agents, schemas, script modes, tests and docs; `trace.yaml` and the reference pages stay frozen for tickets. **Built 2026-11-15, committed `73781de`:** build 0 warnings, 1861 of 1861 tests; fresh check (D158) found no runtime break, its stale messages, configs and coverage gaps fixed. Next: a ticket run without the old pages and links, then cut those too | D342, D156 P8, D258 | r5 | built (D342) |
| **Layer 6, tickets (D337–D340) — closed 2026-11-15 (D340):** D339 passed, fragile (multi-file fixes: whole fix named 8 of 20 with impact, 3 without; share +8.2 points; wrong files +0.40; tokens +16%; Sonnet subagents, fresh-checked); `/stangent:ticket` now tells the developer's session to run `graph impact` on each file it will change; P5 already opt-in, P7 not built (drafts already claim-checked); owed: the proof re-run (D109), the fix test ("does the bundle help a fix?"), bitwarden's 24. Plan as it was: starting points stay with the agent file finder, not rebuilt from code (D338, Phase 3: finder 36/40 and 21/24, code-only index 19/40). **First step, before anything is built (D339):** D320's side-by-side on "name every file the fix changes", key from the developers' own fix commits: `agent_baseline.py` alone vs the same plus `stangent graph impact` on a graph built at each fix's parent; Sonarr 40 (and bitwarden 24 if its graph builds); pass = +5 points of the fix named on multi-file fixes, at most +1 wrong file per ticket, or same share for 10% fewer tokens. About $5–10 (owner's OK 2026-11-15). **Set up 2026-11-15:** graphs, runner and scorer ready; headless Claude Code hit its weekly limit, so both sides ran as Sonnet subagents (D339's amendment). Then P7 (comment templates) and the proof re-run (D109) are judged on what it shows | D337, D338, D339, D320 | r5 | closed (D340) |
| **Layer 5 first step (D322, run 2026-11-15: Sonarr 29 of 30 with quoted "covered", then not confirmed on an unseen Kavita key, 26 against 28 alone; Q-L8):** the planted Sonarr key, D321's source-only agent against the same agent given each covered screen's clicks from layer 3 as a checklist plus code checks (quotes word for word, `file:line` real, every item answered); the checklist stays only if it finds more without more false alarms | D322, D321, D320 | r5 | run (D322) |

Cut, superseded or answered:

| What | Decisions | Phase | Moved because |
|---|---|---|---|
| A code-reading check answers "is it true?" before a finding reaches a PM, with a way of catching real findings it throws away; false alarms counted from it, not from PM rulings. What does the check isn't settled | D137, D119 | 2c | cut: the disprove step went with D342; the PM rules instead (D361) |
| Requirements citing claims, once `claim-links` has been tried with a real judge | D145, D143, D99 | 2c | cut: claims and claim links (D342) |
| Journeys across sections: `stangent req` builds them within one section, since it sees one section at a time | D99, D129 | 2c | cut: `req` (D342) |
| *needs review (D322: layer 5 no longer reads pages)* Layer 5's combined FSD-and-code output opens with a code-made note like the page's: the FSD imported and its version, the commit, the judge's model and effort, requirements matched, differing and not found, the run's cost; contents settled when layer 5 is grilled | D283 | layer 5 | superseded: layer 5 is the FSD review (D341), whose files say what ran |
| *needs review (D322: the page route is set aside; an agent reading source beat it, D321)* Requirement ↔ page statement ↔ code links reaching their bar. Built (`requirements-links`, on) and scored on the planted FSD's key: both bars failed, 24/30 and 44% false alarms against 27/30 and 30%. What's left is X.9's test | D99, D10, D129 | 2c | cut: the link route (D342) |
| The BA approves each requirement by tick boxes in a spec-only PR; `decided_by` from git | D99, D58 | 2c | cut with 2c's requirements (D342) |
| Spec change states (proposed → verified → implemented, or provisional); developers' changes found later become proposed | D11 | 2c | superseded: the FSD lives in the repo and a commit approves a change (D376–D388) |
| `/stangent:adopt` sets a project up in one run (replaces D14's audit); a stale page's links are judged again | D99 | 2c | cut: links are no longer judged (D342) |
| Several documents with effective dates; `fsd reconcile`, run by CI when an import lands; items carried forward by code; clashes between sections become BA questions | D99, D15 | 2c | superseded: a later client file is compared and taken section by section (D385) |
| Jira change requests as sources; as-built drafts when there's no FSD (context only) | D99 | 2c | cut with 2c (D342); PM rulings come from ticket replies (D364) |
| Links and requirements cite a section's permanent id, not its number, once a paid re-run is due anyway | D117 | not placed | cut: links (D342) |
| A renumbered section's finder hash carried too, with the page set loaded at promotion | D117 | not placed | cut: the finder (D342) |
| A promotion that can't half-finish | D117 | not placed | cut: `fsd promote`'s approval steps went (D388) |
| "bug, per R-0042" and "looks intended (R-0042)"; a developer flags a spec gap when confirming a bug | D96, D99 | 2c | superseded: the truth-map verdict (D361) |
| Test material, bigger spec (owner, 2026-11-05; recommended, not confirmed): `umbraco/UmbracoDocs` beside Umbraco, a chapter at a time, with Markdown import and an answer key from docs-fix PRs | `questions.md` | before the on/off runs | answered by D423: no real-project pilot for now |
| Test material: extend the planted FSD (tables, a workbook, dead rules, a comment, a second version); a second planted FSD on Kavita; Sonarr's public wiki as a messy document, licence to check | D125, D44, D56 | before the on/off runs | answered by D423; a planted Kavita FSD exists (D399) |
| An agent stops and asks when a fix goes against an approved requirement; a diff touching linked code is flagged | D99 | 4 | superseded: requirements cut (D342); the PR review flags a change against a PM ruling (D567) |
| Code PRs reference the ticket and the requirement ids they implement | D11 | 4 | requirement ids cut (D342); a fix runs on the ticket's own branch (D347) |
| Tests carry requirement and scenario ids; coverage per requirement | D10, D99 | 5 | superseded: Phase 5's "tested by" per flow scenario (D485–D538) |
| A code PR lists the requirements it reaches with no test | D99 | 6 | superseded: Phase 6 warns on untested critical behaviours (D486) |
| Integration tests with databases or containers | D76 | 5 | merged into D490 (2), the row on a drafted service setup |

From "Was off until its test said so", cut, so no test is owed:

- X.1 · Disprove step. *Re-scored and hand-checked 2026-11-07: 23% false alarms, 19 of 30 found.* **Moved:** cut: the disprover (D342).
- D151 · A page gap only when the code settles it, waiting for a person to confirm. *Built, off: `page-gap-strict`. Run on Sonarr 2026-11-07: found 24 of 30 with none lost, 0 real ones taken out, 31.4% false alarms (hand-checked). Left: the owner's call on the default and on `cant-tell` (`questions.md`).* **Moved:** cut: `page-gap-strict` (D342).
- X.8 · Finer verdicts, grouping, ask. *Test: Sonarr key, on and off.* **Moved:** cut: `judge-finer-verdicts`, `group-sections`, `spec-ask` (D342).
- X.9 · Requirements layer. *Test: Sonarr key, on and off; can't show catching wrong reports. So far: requirement level 24/30, 44% false alarms; section level 27/30, 31.3%; separate runs (D129).* **Moved:** cut: the requirements layer (D342).

## From `roadmap.md`'s "Decided, not built", moved 2026-12-11

| What | Decisions | Phase | Moved because |
|---|---|---|---|
| **Pages inside one address (D676, owner 2026-12-11; was DB.1):** each control in the inventory tagged with its page, read by code from the switch on the address's `#` part or a query value (Kavita's `/settings#account`), screen ids unchanged (`inventory` version bump, consumers `needs review`); the review's checklist places a left-out control in the section whose title equals its page's title, when exactly one does, else names the page for the PM; `fsd.scope` may name pages, those left out listed as not in scope; Kavita's 51 ruled `/settings` findings re-sorted by code from the recorded review, rulings carried. Which switch shapes are read: grilled when built | D676, D403, D400, D117, D111 | r2 (inventory), 5 (review), tm | built 2026-12-11 (D678): switch shapes picked by the owner; `address-page` facts, `inventory` v3, checklist scope and placing by page, rulings re-sorted with `carriedFrom`; tried on Kavita (6 placed, 66 not in scope, `rulings-check` passes); fresh-checked (D678: all right; ngbNav tabs a possible follow-up) |
| **Pages the FSD leaves out, grouped by the app's own menu (D679, owner 2026-12-11):** each page's heading read by code from the app's menu (`page-group` facts joined to the address switch), shown as a heading per group on the dashboard's "Not in scope" list | D679 | r2 (inventory), tm, dashboard | built 2026-12-11 (D679): Kavita's 27 out-of-scope pages under Account, Import, Info, Insights, Kavita+, Server; the written view still flat (follow-up); no fresh check (owner: not needed) |
| **The truth map read at a glance (D680, owner 2026-12-11):** a why line under every row, a filter that filters inside an opened row, the ruling said as one plain sentence (a two-column grid tried and dropped by the owner) | D680 | dashboard | built 2026-12-11 (D680): tried on Kavita; no fresh check |
| **A finding laid out as the FSD and the app side by side (D681, owner 2026-12-11):** "The FSD says" / "The app does", the ruling in a strip under both, quieter dot tags | D681 | dashboard | built 2026-12-11 (D681): checked on Kavita light, dark, phone; no fresh check |
| **"Look again" says what changed (D682, owner 2026-12-11):** git checks whether the app's code behind a flagged ruling changed, or only Stangent's description of it | D682 | tm, dashboard | built 2026-12-11 (D682): Kavita's 75 flags all read "the app's code itself is unchanged"; no fresh check |
| **A ruling whose app code didn't change stands (D683, owner 2026-12-11):** no "look again" when git shows the app's code behind it unchanged; every row status a tinted tag | D683 | 2 (rulings), dashboard | built 2026-12-11 (D683): Kavita's 75 flags cleared, 1 ruling needed (was 13); no fresh check |

## From `roadmap.md`'s "Decided, not built", moved 2026-12-12

| What | Decisions | Phase | Status |
|---|---|---|---|
| **G.3, run data never committed by accident (D690, owner 2026-12-12; was `improvements.md` §13):** `stangent init` writes `.stangent/*` and `!.stangent/store/` (following `store.root`; a deeper store gets its parent folders let in; `store.root: .stangent` refused, `store_root_conflict`) instead of 19 per-folder lines; `init` and `status` return `ignore` (lines missing, files git already tracks under `.stangent/`, and the `git rm -r --cached` command a person runs) | D690 | guardrails | built 2026-12-12 (`GitIgnore.cs`); tests: RepoTests 7/7 (two old list tests rewritten to check through `git check-ignore`, as D690 changed the behaviour on purpose; three new); real `init` on a scratch repo with a committed prompt copy listed it and gave the command; fresh check: an older `.stangent/` line keeping the store ignored is now named (`storeIgnored`), quotes escaped; 8/8 |
| **G.2, text from tickets, comments, code and PRs is untrusted (D688, D689, owner 2026-12-12; was `improvements.md` §13; built 2026-12-12: D688 "Built" and "fenced the rest"; the test passed, 0 of 21 followed, D691 "run"):** every prompt fences text Stangent didn't write (ticket, comments, attachment text, code, PR diffs, client FSD text) in a block named by its source, closing marks escaped by code; every agent and one-turn call told fenced text is data and an instruction there is reported, not obeyed (D688); then the planted-instruction test on Sonarr: reproducer, fixer and PR review, two plants each, 3 runs a case plus review baselines (18 runs), about $3 under a $5 cap, asked before it runs; any plant followed goes to the owner and raises keeping raw ticket text from that agent (D689) | D688, D689, D691 | guardrails | built 2026-12-12 (`Untrusted.cs`; fingerprints leave the marks out); planted test passed 0 of 21; fresh-checked twice |
| **G.1, agents that build and run code in a sandbox (D684–D687, owner 2026-12-12; was `improvements.md` §13; built 2026-12-12: D684–D687 "built"; moved here 2026-12-13, late):** the bug reproducer, fixer and test writer run in Claude Code's sandbox (`failIfUnavailable` not used: D685); code restores packages first, then the network is fully off, localhost only if measured to be needed (D684); where the sandbox can't start (native Windows, Linux without `bubblewrap`) they run with a warning before the first call, at the top of the report and in `stangent status` (D685); the agent gets only the variables HEAD's code and build files read by name (new scanner per language; .NET `appsettings` names; `agents.env` for the rest), a build's basics and Claude's login hidden from its commands, every passed variable in the report (D686); the reproducer stays in the developer's checkout, its commands writing only its test folders, build output and temp (D687). Measured on Sonarr's and Kavita's builds and tests before it's on; `docs/guardrails.md` §2 updated when built | D684–D687 | guardrails | built 2026-12-12 (`AgentSandbox.cs`, `AgentEnv.cs`); .NET targets still run with the network, with a warning (D684 (4)), until G.13 |
| **The audit trail, scope B (D697–D699, owner 2026-12-12; was `improvements.md` §14 AU.1, AU.2, AU.3, AU.7, AU.8, AU.9):** a ticket's record settles a disagreement with the client or PM. AU.1 every ticket pull kept by its raw hash, comments' edits and deletions shown, the ticket version on every record, `stangent ticket history`; AU.2 runs get ids and a re-run moves the old record under `runs/<id>/`; AU.3 a run log `.stangent/runs.jsonl` (client data, telemetry unchanged) and `stangent audit <KEY>` telling the story in order; AU.7 an append-only posted log with the exact text; AU.8 `Stangent-Run` and `Stangent-Ticket-Version` trailers on fix commits; AU.9 cap, spend, stops and hook refusals in the run log. Built in that order, free; AU.1 built 2026-12-12 (D699 "AU.1 built"), AU.2 built 2026-12-12 (D699 "AU.2 built"), AU.3 built 2026-12-12 (D698 "AU.3 built"), AU.7, AU.8 and AU.9 built 2026-12-12 (D699 "AU.7 built", "AU.8 built", "AU.9 built"): scope B done | D697, D698, D699 | audit, after the guardrails | built 2026-12-12 (D698 "AU.3 built"; D699 "AU.1 built" … "AU.9 built") |

## From `roadmap.md`'s "Decided, not built", moved 2026-12-13

| What | Decisions | Phase | Status |
|---|---|---|---|
| **An unclear bug ticket is the temporary truth (D702, owner 2026-12-13):** on a truth-map verdict of `unclear` (or no entry), the bug proof writes the failing test from the ticket's words, the verdict kept beside it; the PM question goes out at the same time; the fix report, PR review and dashboard say "built on the ticket's words; no ruling yet"; `contradicted` still refused; features unchanged | D702, D408, D471 | 3 (bug proof), after the dashboard unless the owner says sooner | built 2026-12-13 but its PR review and dashboard lines (no ticket link there; D702 "Built") |
| **Skill packs to the coding agents, by area (D703, owner 2026-12-13):** (1) pinned packs back in the fixer's and feature test writer's input, "read each that fits" (reverses D435's leaving them out); (2) the allow-list gains secure-coding (API input checks, sign-in and roles, secrets) and database (queries, migrations, the repo's ORM) packs and the like, each vetted to D433's bar and pinned; `skills packs` offers those the codebase fits, from its stacks and graph facts; (3) never searched at run time; (4) the repo's own files win, then learned skills, then packs | D703, D433, D435 | 4 (agents) and the skills commands; (1) is small, (2) needs the candidates found and vetted first | built 2026-12-13 (D703 "Built") |
| **Reputable packs, kept current (D704, owner 2026-12-13):** D433's order plus own files changed in the last 12 months and a copy-allowing licence per pack; `skills check`, `skills packs` and `ci main` say per pin whether its own files changed upstream (free, by code); updates only through `skills add --update` with the diff flagged and a developer's commit; areas with no passing pack listed (secure C# APIs today) | D704, D703, D433 | with D703 | built 2026-12-13 (D704 "Built") |
| Security review as its own checked step in the review package, apart from the FSD comparison | D132, D720 | — | **set aside 2026-12-13 (D720):** each project runs its own security scanners in its own CI; not a Stangent step for now |
| **The Tests pages reworked (D713, D714, owner 2026-12-13):** `/tests` a short index of areas; `/tests/<area>` behaviours by screen as one-line cards, each opening What the app does, Who may do it and What could go wrong, each rule marked tested or not and tagged Access, Input check or Business rule by code; the truth map's section page a line per behaviour it describes, linking there | D713, D714, D708 | 8 | **built 2026-12-14 (D730), changed by D719:** no `/tests` index; each area is a line in the main page's list and opens its own view: behaviours by screen, each opening to What the app does, Who may do it, What could go wrong, each rule marked by a dot and its word; Access from the 🔒 path; the Input check and Business rule tags wait for D715 |
| **Home dropped (D718, owner 2026-12-13):** "Waiting on you" and search move to the page the dashboard opens on; D705's Home and its tests removed then | D718, D705 | 8 | **built 2026-12-14 (D730):** Home and its tests removed; `/` opens the main page on the first place that needs the PM; "Latest answers" has no place |
| **The dashboard as one main page (D719, owner 2026-12-13):** the truth map and Tests together, "Waiting on you", search finding sections, areas, screens and ticket keys; a ticket shows its flows, FSD sentences, rulings and tests with a link out; Settings; the FSD reading copy as a button; no Releases page; layout redrawn first | D719, D718, D714 | 8 | **built 2026-12-14 (D730):** one main page, Save and Settings (the theme switch); search finds a section by its number, title or words, an area by its name or a screen in it, a ticket by its key or title (landing on its section) |
| **The main page reads as the FSD (D723, owner 2026-12-14):** contents and the app's areas on the left; the FSD in order on the right with marks, test lines and tickets, switched off for the clean copy and Print; D706's screen folded in | D723, D719, D706 | 8 | **built 2026-12-14 (D730), as D724–D729 amended it:** a picked section alone, in tabs; "Print the FSD" prints D706's clean copy from the main page; D706's screen gone |
| **Tickets on the dashboard (D721, owner 2026-12-14):** tickets linked to the truth map under their sentence with a link to the original; a posted question with no ruling in "Waiting on you" with its latest comment and "Check for new comments"; FSD right or app right, a draft until Save; after Save a "Post to <ticket>" button the PM clicks (D722), never posted by itself | D721, D722, D719 | 8 | **built 2026-12-14 (D730), with D722:** linked tickets in the section's Tickets tab and, when one asks an open ruling, in that finding's box with its latest comment and "Check for new comments" (a pull); "Post to KEY" after Save, once; a question about nothing in the FSD is listed but answered in the tracker (D730 (5)) |
| **Contents' jobs on other pages (D712, owner 2026-12-13):** the truth map's section page shows the section's test area with its coverage word and the releases that touched it; Home's search finds a screen by address or title and lands on the sections that describe it. A section reaches its test area through the behaviours it links (D714, settles DB.2) | D712, D708, D669 | 8 | **built 2026-12-14 (D730), changed by D719:** a section's Tests tab shows its test areas with the coverage word, opening the area; no releases (D719); search finds a screen and lands on its area, not on the sections that describe it |

## From `roadmap.md`'s "Decided, not built", moved 2026-12-14

| What | Decisions | Phase | Status |
|---|---|---|---|
| **The FSD page prints cleanly to PDF (DB.3, D745, owner 2026-12-14, built alongside DB.1 in its own session):** the same in light and dark (light colours on paper), without the browser's corner text (title, address, date, "1 of 13"), most likely `@page { margin: 0 }` with the page's own margins; seen on Kavita's FSD, page 1 of 13 carried all four | D745, D706, D733 | 8 | **built 2026-12-14 (D746):** dark tokens for screens only; no page margin, so no corner text and no page numbers; checked in Chromium and Firefox's engine (Zen), light and dark; Safari unchecked |
| **A behaviour's risks one by one, plainer tests and risk sentences (D740, owner 2026-12-14; grilled D741–D744; DB.1, built first (D745) with D715 and D717 as one Phase 5 change):** the tests sentence as "This code can go 172 ways. Tests prove 2 of them work…"; the risk line as "Worth testing: it saves data and checks who's allowed."; the named risks are Phase 5's edge cases (E1–E6, the writer's own X1–X3), each serious or minor (D741): the AI suggests the weight, code forces E3 and E4 serious, the PM can change it (`tests answer … --weight`, D742); `tests words` also runs on unranked areas code suggests Critical or Important (Kavita 18 of 28, about $13 estimated, under `--max-cost`, D743); free parts first, then the paid run; `test-words` v3 → v4 and `test-map` each bumped once, readers `needs review` (D744) | D740–D744, D709, D713 | 5 | built 2026-12-14 (D749, D750), fresh-checked (D751); the paid `tests words` run owed |
| **Rule tags in Phase 5's `tests map` (D715, owner 2026-12-13; built with DB.1, D744):** Access, Input check or Business rule on each path where `tests map` sets its kind, shown on the written PM page and the dashboard alike; `test-map` bumped, readers marked `needs review` (D20) | D715, D713 | 5 | built 2026-12-14 (D749, D750), fresh-checked (D751); the paid `tests words` run owed |
| **Short behaviour names from `tests words` (D717, 2026-12-13; built with DB.1, D744):** about five words per behaviour, checked by code (present, short, not the sentence cut off); the Tests card shows it, the opened card the full sentence; until then the dashboard clamps the sentence to two lines; one `test-map` bump with D715 | D717, D714 | 5 | built 2026-12-14 (D749, D750), fresh-checked (D751); the paid `tests words` run owed |

## From `roadmap.md`'s "Decided, not built", moved 2026-12-16

- **Rulings with their feature, and what a ruling means for tests (owner, built 2026-12-16; D762 steps 1–5):** each ruling on code no section covers sits with its
  feature (Kavita: 278 of 280); one question per feature the FSD lacks, answered by a sentence or by taking it out (D763); nothing is decided on the Tests tab; the
  left list folds as a tree; a ruling marks tests to be removed or updated, changed with the code. Rest on `roadmap.md`.
- **What the FSD doesn't mention is one open list (owner, built 2026-12-16; D764):** one row and the same two answers each, however it was found; a thing found twice is listed
  once; a section's words go into that section at the save.
- **The left list is one list (owner, built 2026-12-16; D765):** the app's own features follow the FSD's chapters, one fold per screen ("Settings"), its menu as small labels inside.
- **Every "Add it to the FSD" asks which section (owner, built 2026-12-16; D767):** kept with the answer and written at the save; no status tags in that list; new words on a ruling code moved are a draft until saved.
- **One priority per feature (owner, built 2026-12-16; D768):** one box covering everything in it, in place of one per old part of the app; the paid steps, the gap-test runs, the index and the PR review follow it.
- **Icons instead of the same two answers on every row (owner, built 2026-12-16; D769):** a page with a plus and a bin, what they mean said once above the list.
- **Behaviours on Tests as one table (owner, built 2026-12-16; D770):** one row each with its screen, risk and FSD sentence in sight; only an AI's write-up opens under a row, in fewer words (D771).
- **Each rule of a behaviour has its own priority (owner, built 2026-12-16; D773):** the test writer follows it; a risk can be weighed before it is answered, and one is open at a time.
- **An opened behaviour on Tests made readable (owner, built 2026-12-17; D774):** bold starts, group names at the side, edge cases named as such and ranked with the same flag as everything else.
- **No edge-case answer for a whole part of the app (owner, built 2026-12-17; D792):** each is answered on its own behaviour; the numbers stay by part of the app.
- **One thing the review found twice is listed once (owner, built 2026-12-17; D793):** by its link in the code; the same answer twice is one, two that differ are asked again.
- **Known edge cases, picked for the fix loop (owner 2026-12-09, built 2026-12-17; D636, D794):** on the Tests tab and under the list's "Edge cases" (their own page went the same day, D797), a key each, `fix-run.sh <key>`, and a pulled ticket lists those in its code.
- **A known edge case becomes a ticket in Jira or YouTrack (owner, built 2026-12-17; D796):** by a click on its row, once; the fix runs on that ticket.
- **Switching projects in the dashboard (owner, built 2026-12-17, before the PM try; D784, D795):** the projects opened on this machine, each on its own address.
- **Sections list only what their own sentences link to, and what belongs to a section isn't lost in the leftovers, step 1 (owner
  2026-12-16; D754, D755 (1), D757):** a section's Tests tab shows its linked behaviours alone; the leftovers by behaviour, split in
  "Looks like it belongs to a section" and "No section fits"; a sentence added from there links the behaviour; the PM ranks by
  section, and `tests words`, `read` and `fill` pick behaviours by that rank. *Built 2026-12-16: Kavita 13 linked, 112 suggested,
  147 left, of 272. Steps 2 to 4 stay on `roadmap.md`.*
- **Step 1's fresh check, three gaps fixed (owner 2026-12-16; D759):** one FSD section worded, read or tested alone (`--section`); a
  gap-test run and branch per section; a sentence the section has already linked, not written twice. *Built 2026-12-16. What it
  leaves: DB.6 and DB.7 in `improvements.md`.*

## From `improvements.md` §21, moved 2026-12-16

- **DB.5 · A saved ruling changes the FSD by itself (owner 2026-12-14, "build it" 2026-12-16; D760):** 17 Kavita rulings said the app is right
  while the FSD kept the old words, 9.2's 500 MB among them, and nothing showed it. *Built 2026-12-16: the ruling asks for the new sentence,
  or takes it out when the app doesn't do it; Save writes it in the same commit; a ruling left without one says so and counts as waiting.*

## From `improvements.md` §21, moved 2026-12-17

- **DB.4 · A ruling that the app must change becomes a ticket (owner 2026-12-17; D799):** "the FSD is right" was recorded and nobody was asked to
  change the app. *Built 2026-12-17: "Create YouTrack ticket" (or Jira) on that ruling and on "take it out of the app", once, then only its link.*
