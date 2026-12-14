# The dashboard (Phase 8)

The PM's and developers' pages, on their own machine (D664, D665): a small web server inside the `stangent` CLI and pages
in React (D673). Built: Home, the truth map (D674) and Save; since D705 the PM rules from the truth map, the FSD's
new words are written, and Save commits them, with no Claude Code; the FSD to read (D706); Test coverage (D708), where the
PM sets test priorities and answers edge cases, also with no Claude Code. How it looks is [`DESIGN.md`](../DESIGN.md);
its values are [`design/tokens.css`](../design/tokens.css) (D671, D672).

## Running it

```bash
cd <a repo with stangent.yaml>
stangent dashboard              # a free port; --port 5199 to pick one
```

It prints one envelope as soon as it answers, then serves until Ctrl+C:

```json
{"ok":true,"result":{"docs":["kavita-fsd"],"pagesBuilt":true,"stop":"Ctrl+C","url":"http://127.0.0.1:53124/"}}
```

Open the `url` in a browser. It listens on 127.0.0.1 only and refuses a request naming any other host (400), so nothing
off the machine, and no web page elsewhere, can reach it. A write (D705) must also be a POST of JSON carrying the
`X-Stangent` header, with an `Origin`, when the browser sends one, on 127.0.0.1 or localhost at this server's own port
(a page from another local server is refused too); anything else is 403, and a body value of the wrong type is 400. A page
on another site can't send that header or JSON without the browser asking this server first, and it never says yes. Warnings (pages not built, no truth map) go to stderr. A port
already taken is exit 2, `port_in_use`.

## What it serves

| Address | What |
|---|---|
| `/api/docs` | the project's name (its folder's, "kavita" → "Kavita") and each FSD with a `specs/fsd/<doc>/truth-map.json` |
| `/api/truth-map/<doc>` | the truth map page's data (below), read from the file on every request; 404 for a doc the listing doesn't name |
| `/api/changes/<doc>` | D705, read only: answers not saved yet (from the truth map's `committed`), the files under `specs/fsd/<doc>/` a save would commit, the rulings still waiting to become FSD words (`own`, `toPlace` with each question's number, `toDraft`), the branch, the git name a save would use, the AI draft's state |
| `POST /api/rule/<doc>` | D705: `{questions, answer, words, mapId}` → `PmAnswers.Apply` per question (as `fsd rule`, refused when `mapId` isn't the map's), then `fsd rulings-check` |
| `POST /api/words/<doc>` | D705: `fsd write` with no cost cap: the PM's own words; with `{section, item, mapId}`, words about code no section covers placed there; then `rulings-check` |
| `POST /api/draft/<doc>` | D705, paid: `{maxCost}` (a dollar figure above 0, at most 100) → `plugin/scripts/fsd-write-run.sh --max-cost` in the background; its state in `/api/changes` |
| `POST /api/review/<doc>` | D705: `fsd check` (gives a new heading its id, the only thing it writes), its list of section changes, and each changed line of the chapters against HEAD, before and after, with the heading above |
| `POST /api/save/<doc>` | D705: `fsd check` again, then one commit of `rulings.yaml`, `chapters/` and `ids.json` (and `specs/trace.yaml` when the check moved its entries) under `git config user.name`; never a push; then `rulings-check` |
| `/api/tests` | D708, read only: `TestPages.Overview`, the test map as `tests map` builds it: each area and behaviour with its number, coverage word, priority, and edge cases proposed; which answers differ from the last commit (`saved`, `unsaved`); who and when from `git blame`; the map id; the git name and branch a save would use. 404 with how to make one when there are no flow files |
| `POST /api/tests/answer` | D708: `{number, call, note, mapId}` → `TestPages.Answer`, as `tests answer` (`5 critical`, `5.1 clear`, `7.1 E6 gap` with a note), refused when `mapId` isn't the map's |
| `POST /api/tests/save` | D708: `tests map`, then one commit of `specs/tests/answers.yaml` and exactly the pages it writes or removes, by name (never a page written by hand beside them), under `git config user.name`; the pages written again after the commit and put in it, so they name who answered; never a push |
| `/tokens.css` | `design/tokens.css` as it is, copied beside the assemblies by the build (D672) |
| `/assets/…`, anything else | the built pages; any page address gets `index.html` |

No new store: the repo's files are the source (D12, D58), and every write goes through the code the CLI runs, one at a
time, refused while the AI drafts (409). The server lives in `src/Stangent.Dashboard/` (`DashboardServer`, `TruthMapPage`,
`DashboardWrites`); the command in `src/Stangent.Cli/DashboardCommands.cs`. The AI scripts are found through
`STANGENT_PLUGIN_SCRIPTS`, else a `plugin/scripts` folder above the build (a build from Stangent's own repo); without
either, the page says it can't draft. The script is told to call this same build (`STANGENT`).

## The truth map page

Built from `truth-map.json` (contract `truth-map` v3, written by `stangent fsd rulings-check`) by
`TruthMapPage.Build`; the page decides nothing (D18).

- **Why a tag (D680).** Chapters stay one column (a two-to-a-row grid was tried and rejected). Each row says under its name why it has its tag (`why`, from
  the server: "3 of 8 findings wait for a ruling."; "2 findings, both answered by Planter PM on 18 Nov 2026."; "…; 2 not
  asked"; "…; 1 answer is not saved yet", D705). Under a filter, an opened row shows only the findings that answer it,
  then "Show the other N findings in this section"; under All, everything.
- **Rows.** One list per FSD chapter. A section is a row when it has findings of its own or no sections under it; a
  chapter's own findings are its row "The chapter as a whole". The code no section covers is a last list, "Not in any
  section", not counted among the sections. D676/D678: code on a page `fsd.scope` leaves out (`notInScope`) is a list of
  its own, "Not in scope: pages the FSD leaves out", one row per page (pages the app titles alike carry their address),
  never waiting, not counted, its row tag "Out of scope" (D694: it was "Settled", 27 of Kavita's 36, against the subtitle's
  "9 of 23"); its ruling words say "Not in scope: kept on record (ruled kept earlier)". A control list
  names its page: "On the page “Account” (/settings#account)". D679: those rows sit under a small heading per group, the
  heading the app's own menu lists the page under (`page.group` in `truth-map.json`, from the inventory), A–Z, pages with
  none last under "Other pages"; with no group at all the list stays flat. Pages titled alike carry their address only
  within one heading.
- **A finding waits for a ruling** when its standing is `blank` and it isn't a keep owing words, or it is `flagged`,
  `not-found` or an `unconfirmed` match. A listed control (`onDemand`) nobody has ruled on doesn't wait: it is asked when a
  ticket reaches it (D414).
- **A section's one status:** a finding waiting → Ruling needed; else a keep with no sentence (`needsWords`, D417) →
  Words needed; else any finding → Settled; else Not checked.
- **The header:** "Kavita's FSD compared with the app's code at `f4abc65`. 11 of 23 sections are settled." One figure.
- **The notice:** the one section waiting ("Ruling needed in 7.2 Reading list details. The FSD and the app disagree."),
  with "Open", which opens that row in place under the "Ruling needed" filter (D694: the waiting finding shown, the rest
  behind "Show the other …", the chapter's heading kept in sight); with several, it names how many and filters to them.
- **The filter:** All, Ruling needed, Words needed, Differs or not in the app (a conflict or a gap, ruled or not): the
  same words as the tags.
- **An opened row:** each finding with its kind (Differs, Not in the app, Not in the FSD, Not a match, Agreed), the FSD's
  sentence, what the app does ("In the app: …"), the new words a ruling gave, if any, and where it stands ("Ruled: the app
  is right", "Ruled: the FSD is right, the app changes", "Kept: words still to write", "Waiting for a ruling",
  "Confirmed"), worded as DESIGN.md rule 8 words the choices. Who answered and when follow each ruling, "(Planter PM, 18 Nov 2026)", from git; an answer not
  committed yet says "not saved yet" (D705). The waiting one comes first. D680: the page says a person's ruling as one
  sentence, first in the finding, the decision in bold: "Planter PM ruled on 18 Nov 2026: **the app is right**."; "Pat
  confirmed it on 18 Nov 2026."; a draft adds "Not saved yet." (D705); a finding nobody answered keeps its
  words ("Waiting for a ruling"). D681: a finding is laid out as DESIGN.md's Finding, one closed box: the
  FSD and the app side by side ("The FSD says" / "The app does"; an empty side says "Says nothing about this.", "Does what
  the FSD says." for a match, else "No note from the review."), its kind as the box's top line (the tinted tag, then "The FSD and the
  app say different things." and the like), the ruling and any new words in a strip at the bottom, blue while it waits.
  The findings are numbered in the margin (1, 2, 3), so they read as a list.
  D705 (was D693's line for Claude): a waiting finding's strip holds the answers as buttons, named by what happens, in the
  order of the box above (`answerChoices`): "The FSD is right: change the app" / "The app is right: change the FSD" / "In
  my own words" for a difference; "Keep it: add it to the FSD" (asks for the sentence, D417) / "Take it out of the app" for
  code the FSD leaves out; "Yes, the app does this" / "No, it doesn't" for a match; "Take it off the list" first for one
  the review didn't find again. A kept finding that owes its words gets "Write what it should do". The words go to
  `fsd rule` as `/stangent:rule` sends them; "Recording your answer…" while it runs; what refused it, in its words. A group
  of controls shown as one (D677) is answered control by control, each its own question and sentence. An answer not saved
  yet says "Answered: … Not saved yet.", offers "Undo this answer" (`clear`), and stays under the "Ruling needed" filter
  until saved. New words given to a ruling saved before (a keep that owed its sentence) keep that ruling's author and say
  "not saved yet"; they offer "Write the words again", never Undo, since `clear` would wipe the saved ruling too. A bar at the bottom says how many answers aren't saved, with
  "Review and save".
  D682: a "Look again" says whether the app's code changed or only Stangent's description of it (`codeSince`); D683: a
  ruling whose app code is unchanged isn't flagged at all. Every row status is a tinted tag (D683: dots and marks were
  tried and dropped).
- **Controls the FSD doesn't mention:** the review writes each as one sentence in a fixed shape
  (`FsdReview.LeftOutNote`); `FsdReview.ReadLeftOutNote` reads it back, so the page shows the screen once and "“Next”
  button: Goes to the next chapter" per control. Findings that only list controls and stand the same way are shown as one
  group, every control kept (D677).
- **Out of date?** A ruling whose code or FSD sentence changed since shows "Look again: …" (flagged by
  `fsd rulings-check`). The subtitle also says whether the app's code changed after the compared commit (`git diff`,
  Stangent's own files left out); if it did, some rulings may be out of date until `stangent fsd rulings-check` runs. Routes and code names show in
  monospace.

## Home (D705)

The address `/`. The subtitle says each FSD's settled sections in words and whether the app's code changed since the
comparison. "Waiting on you" lists, one line each with its tag and "Open": each section waiting for a ruling (opens the
truth map on that row under "Ruling needed"), the sections whose kept findings owe the PM's words (one line), and answers
written but not saved (opens Save). "Nothing waits on you." when none. "Latest answers": the five newest rulings, who,
when, what, and where. Search, from the mockup, isn't built.

## The FSD, to read and print (D706)

The address `/fsd`, under Home in the sidebar; `GET /api/fsd/<doc>` (`FsdReading.Build`). The FSD as last committed, so
never words nobody approved: its title, a version line ("Last changed on 18 November 2026 by Pat (commit f4abc65). Made on
13 December 2026."), a contents list linking to each section, then every section with each sentence a bullet, since each is a
requirement (the introduction before the first heading stays paragraphs; no numbers, which would move when a sentence is
added), the words unchanged (`FsdReading.Sentences`, tested word for word). "Save as PDF" opens the browser's own print
window: the page prints light whatever the screen's theme, the contents on the first page, each chapter on a new page,
page numbers at the bottom. No PDF library and nothing installed. `stangent fsd export <doc> --read` writes the same copy
as Markdown, `<doc>.read.md`.

## Test coverage (D708)

The address `/tests`, "Tests" in the sidebar. The PM's job here is to set each area's priority: areas marked Critical or
Important are worked on first (their behaviours put in plain words, edge cases looked for, missing tests written: `tests
words`, `tests fill`). Everything shown comes from `TestPages.Overview` (the same map `stangent tests map` writes its pages
from); the page decides nothing (D18).

- **Header:** "Test coverage", then "Kavita's tests, area by area. 1 of 28 areas have a priority." (the one figure, in
  words), then one line on what a priority does.
- **The notice:** when edge cases wait for an answer, "An edge case waits for your answer in Want To Read." with "Open",
  which opens each area holding one and goes to the first.
- **Filter:** All, Not set, Critical, Important.
- **The table:** Area · Coverage · Priority, one row per area in `tests map`'s order (Kavita: 28; areas are never merged
  on the page). Coverage is one word (D708 (1)), from the area's paths counted as `tests map` counts them (a shared check
  once), paths not measured left out, a path read as checked by an AI counted as checked: None (no test runs any of it),
  Very low (tests run it, check nothing), Low (under half checked), Medium (half or more), High (90% or more), Not
  measured. Priority is a select (Not set, Critical, Important, Not needed); changing it writes at once through `tests
  answer`'s code and shows "Not saved" beside it until Save; changing it back is the undo.
- **Suggested priority (D709):** while an area has none, its row says code's suggestion and why, without counts
  ("Suggested: Critical. Changes saved data and decides who may do it."), and "Use Critical" under the select sets it in
  one click, as any priority. Code reads three risks per behaviour from the flow files: *decides who may do it* (an access
  check or role rule of its own, not the shared sign-in check), *changes saved data* (a database save, a file written or
  deleted), *talks to services outside the app* (an outside call). Critical when one behaviour changes saved data and
  decides who may do it; Important when any behaviour has a risk; Not needed when the area only shows things; one step
  lower at High coverage; none for shared code. Nothing is written until the PM uses it. Kavita: 15 Critical, 3
  Important, 10 Not needed.
- **An opened area:** one sentence with the counts ("A test checks 2 of the 49 measured ways through this code. Tests run 9
  of them without checking what they do, and 38 have no test. 4 more weren't measured."), who set the priority, what code
  suggests with counts, then its behaviours **by screen** (D710): screens A–Z, "Opening a page" and "Background jobs" last;
  an area with more than ten behaviours shows its screens folded ("Cbl manager, 6 behaviours"), one with an edge case
  waiting or an answer not saved open. A behaviour's name is the AI's sentence when `tests words` gave one; else, by code,
  the button's text when it reads as a label and no other button on its screen has it, else the function it calls in
  words ("Update filter"; two "Add"s become "Add filter to stream" and "Add external source to stream"); a page opening
  "Opens Reading Lists (/lists)"; a job its method in words ("Backup database"), or its own job name when two jobs share a method ("Kavita+ want to read
  sync"). One line says where unworded names come
  from. The screen is the folder its code starts in, in words, "modal" read as "dialog" ("Import cbl dialog"). Under each
  name, its risks in a sentence ("Changes saved data and decides who may do it.") and the FSD sentence a truth map links to
  it (never a review's note on code the FSD leaves out); its coverage word; its own priority, "Same as the area" unless set.
- **Edge cases** under their behaviour, as the PM's page lists them (`1.1 E6`, the AI's own `1.1 X1` marked so): the case
  in words, then "Is this a real problem in the app?" with "A real problem" (opens "What should happen instead?
  (optional)", the `--note`, and "Record answer") and "Fine as it is", equal buttons (DESIGN.md rule 8). An answer reads
  "Planter PM said on 13 Dec 2026: **a real problem**: “…”", or "Answered: … Not saved yet."; "Change answer" offers the
  buttons again and "Take the answer back". A kind answered for the whole area in Claude Code (`3 E6 fine`) shows as the
  area's on each behaviour, with "Answer for this behaviour".
- **Save:** a bar at the bottom while answers differ from the last commit ("3 answers are not saved yet. They count once
  saved, as a commit by Planter PM on `main`. Nothing is pushed.") with Save; then "Saved as Planter PM on branch `main`
  (commit abc1234). Nothing was pushed." With no git name, Save stays off and the bar says how to set one. Separate from
  the FSD's Save page: a different file, a different commit.

## Save answers (D705)

The address `/save`. The subtitle names the branch and the git name the commit is made under, and says nothing is
pushed; with no git name it says how to set one, and Save stays off. Then, in order:

1. **Your answers:** each answer not saved yet, by section; to change one, Undo on the truth map.
2. **The FSD's new words:** the PM's own words written into the FSD by "Write them into the FSD" (free), each listed
   first with whose ruling it is ("5 Want to Read: From Planter PM's ruling on 18 Nov 2026", or "From your answer, not
   saved yet"), since the button writes every ruling waiting for its words, older saved ones too; each item of code
   no section covers with a section list and "Add to this section" (never guessed); and the rulings that the app is
   right: "Draft the sentences" stays off until the PM types a spending limit in dollars, then runs the AI writer in the
   background (the page looks again every 3 seconds and says when it ends and how).
3. **What saving approves:** `fsd check`'s list (new section, removed, renamed, moved, words changed) and each changed
   sentence before and after, under its heading, with the ruling it came from (who and when, or "your answer, not
   saved yet"; "Drafted by AI from …" for a ruling that the app is right); what the check refused, with Save off. Read again after each step.
4. **Save:** one commit, then "Saved as Pat on branch main (commit abc1234). Nothing was pushed."

## The pages

React 19 and TypeScript, built by Vite in `tools/dashboard/`:

```bash
npm --prefix tools/dashboard ci
npm --prefix tools/dashboard test        # the colour test and the page's tests
npm --prefix tools/dashboard run build   # → tools/dashboard/dist
```

`dotnet build` runs the npm build itself when the pages' sources are newer than `dist/` (Node needed only to build), warns
if it couldn't, and copies `dist/` and `design/tokens.css` to `dashboard/` beside the assemblies. To work on the pages
with hot reload, run `stangent dashboard --port 5199` in a repo, then `npm --prefix tools/dashboard run dev` (it sends
`/api` and `/tokens.css` to `STANGENT_URL`, default `http://127.0.0.1:5199`, with that address as the `Origin`, since
the server takes writes only from its own). `STANGENT_DASHBOARD_DIR` makes the server
serve another folder of built pages.

Rules the code keeps:

- **Colours only from the tokens.** `/tokens.css` is the first stylesheet (`vite-ignore`, so the build leaves it alone);
  every colour is a `var(--…)`. `src/colours.test.ts` fails on a hex value, an `rgb()`-style function or a colour name
  anywhere in the dashboard's files (D672). Icons draw in `currentColor`.
- **Theme.** `data-theme` on `<html>`, set before the first paint from the browser's `stangent.theme` (`light` or
  `dark`), else the system's scheme; the switch in Settings comes with Settings.
- **Nothing from the web.** IBM Plex comes from npm (`@fontsource`), bundled with the pages (D665).
- **Phone width.** Below 768px the sidebar folds under a "Pages" button and the filter scrolls sideways, faded at the
  right edge.
- **Sizes.** Spaces, type, radii and layout widths are tokens; a few literals are left (hairlines, 36px dense targets,
  line heights), since `tokens.css` has no token for them yet (raised with the owner, D674).

## Checked

`DashboardTests` (xUnit): the status rule and what waits, the words, the API, host refusal, the tokens served byte for
byte, no pages built, and the real command's envelope. `DashboardWritesTests` (D705), on a real imported FSD in git: an
answer written as `fsd rule` writes it and saved as one commit of the FSD's files only (a staged file elsewhere left
alone), an answer against an older map refused with nothing written, the PM's own words shown before and after and saved
with the chapters, words for code no section covers waiting for the section picked, a sentence given later to a
committed keep counted as unsaved, Save refused without a git name, a limit required for the paid draft, writes from
other pages refused (no header, a form, another site's Origin). A ruling code moved (D676) stays its author's though its lines are new to git. Page tests for Home, Save and the answer
buttons. `DashboardTestsPageTests` (D708), on a small test map in git: the coverage words and the opened row's sentence, each
area and behaviour numbered as `tests answer` takes them, an answer written and shown not saved, Save committing only
`specs/tests/`'s answers and pages as the PM (a staged file elsewhere left alone, the pages naming who answered), a
priority taken back counted as unsaved, an answer against an older map or with no map refused, Save refused without a
git name, writes refused without the header or from another Origin, no test map answered 404; `TestCasesTests` for edge
cases on the page (numbers, an area's answer, saved once committed). Page tests for the Tests page. Tried on a copy of
Kavita's test map in a headless browser (2026-12-13): Reading Lists set Critical, a behaviour Important, the Want to Read
edge case answered "A real problem" with a note, Save: one commit as the PM, the index naming the PM; desktop, 375px and
dark. A fresh reviewer read the commit (2026-12-13): five faults, each fixed with a test (a project in a subfolder of its
repo never counted anything saved; "Change answer" dropped the note; a behaviour's answer taken back showed saved; a huge
number gave a 500; Save could take a hand-written page in `specs/tests/`). A fresh reviewer (2026-12-13) read the commit: two real faults (a carried ruling read as a draft; Undo on new
words would clear the saved ruling), fixed with tests, and five small ones fixed (the commit message for words only,
the Origin's port, a wrongly typed body, a running draft on stop, "Check again" after a failed check). Tried
on a copy of Kavita in a headless browser (2026-12-13): Home → Open 7.2 → "The app is right" → Review and save → the PM's
own words written → Save, one commit as the PM; a control in a group answered on its own; phone width and dark. Looked at on Kavita's real truth map, desktop and 375px, light and
dark (D674), and read against `DESIGN.md` by a fresh reviewer. Not yet: `stangent design page --screens` with the
dashboard as the app (D672).

## Known gaps (D705)

- Save commits the whole `rulings.yaml`: a change Stangent made there and nobody committed (a review refresh) goes in
  with the PM's answers, as `/stangent:rule` does today. The page lists answers and FSD sentences, not those lines.
- An answer is per question; a ruled finding has no "change my answer" button yet, only Undo before Save.
- The paid draft needs Claude Code installed and signed in on the PM's machine, and the plugin's scripts beside this
  build or named by `STANGENT_PLUGIN_SCRIPTS`. Stopping the dashboard stops a draft still running (its process tree);
  what it spent so far stays spent.
- When `fsd check` moves trace entries, Save adds `specs/trace.yaml` whole, other uncommitted edits in it included.
- A finding with no question number grouped with numbered ones (D677) shows no answer for its own controls; rare.
- Tried by no real PM yet: that try comes next, before any other page (D705).

## Known gaps (D708)

- Save commits every page `tests map` rewrites: pages stale for other reasons (the app's code or coverage changed since
  they were last written) go into the same commit, as they would from `/stangent:tests`.
- `/stangent:tests` commits the pages it wrote before the commit, so those say "not committed yet" about the answers in it;
  the dashboard's Save writes them again after the commit and puts them in it. The skill isn't changed.
- A kind answered for a whole area (`3 E6`) can't be given or taken back on the page; Claude Code still does it.
- Home doesn't list the edge cases waiting yet; the Tests page's notice does.
- D709's risks can't tell a delete from a save, and see no money risk (the flow files hold no such fact). An app with access
  checks everywhere gets many Critical suggestions (Kavita 15 of 28).
- D710's screens are folder names, not the app's own page titles; Kavita's Customize still has 55 of them. A function
  named after an event reads oddly ("Dropped" for a file dropped on the page).

## Not built yet

Every other page in the sidebar (Releases, Settings), search (D712: it also finds a screen and lands on its sections),
a section's test area and releases on its section page (D712),
the theme switch, a project switcher, hosting beyond this machine (D665).
