# The dashboard (Phase 8)

The PM's and developers' pages, on their own machine (D664, D665): a small web server inside the `stangent` CLI and pages
in React (D673). Since 2026-12-14 (D712–D730) it is one main page, Save and Settings: the FSD's sections and the app's
areas on the left, the picked one on the right. The PM rules there, writes the FSD's words, answers test priorities and
edge cases, sees the tickets linked to each section and, after Save, tells a ticket the ruling it asked for, all with no
Claude Code. Home, the separate Tests and FSD pages, Contents and Releases are gone (D712, D718, D719). How it looks is [`DESIGN.md`](../DESIGN.md);
its values are [`design/tokens.css`](../design/tokens.css) (D671, D672).

## Running it

```bash
cd <a repo with stangent.yaml>
stangent dashboard              # a free port; --port 5199 to pick one
```

It prints one envelope as soon as it answers, then serves until Ctrl+C:

```json
{"ok":true,"result":{"docs":["kavita-fsd"],"pagesBuilt":true,"stop":"Ctrl+C","url":"http://127.0.0.1:53124/","webhook":"http://127.0.0.1:53125/github"}}
```

Open the `url` in a browser. It listens on 127.0.0.1 only and refuses a request naming any other host (400), so nothing
off the machine, and no web page elsewhere, can reach it. A write (D705) must also be a POST of JSON carrying the
`X-Stangent` header, with an `Origin`, when the browser sends one, on 127.0.0.1 or localhost at this server's own port
(a page from another local server is refused too); anything else is 403, and a body value of the wrong type is 400. A page
on another site can't send that header or JSON without the browser asking this server first, and it never says yes. Warnings (pages not built, no truth map) go to stderr. A port
already taken is exit 2, `port_in_use`.

**GitHub's push webhook (D815, D816).** `webhook` is a second listener, on 127.0.0.1 too (`--webhook-port N`, else a free
port), that answers `POST /github` and nothing else (404), so a tunnel pointed at it reaches no page and no write. Set up once:

```bash
openssl rand -hex 32 | stangent github webhook-secret     # saved in the keychain for this project (origin's address, else the folder); never printed
# GitHub → Settings → Webhooks → Add: <the tunnel's address>/github, application/json, the same secret, just the push event
```

Each message's `X-Hub-Signature-256` is checked against that secret first (none saved: 503; wrong: 401). A `push` to an
environment's branch (`release.prod`, `release.environments`) is 202 and that branch is fetched into `origin/<branch>`; `ping`,
other events and other branches are 200 and nothing is done; a body that isn't JSON is 400. Only the branch name is read from
a message. On start the dashboard fetches every environment's branch, so a message missed while it was closed is caught up.
A fetch never asks for a password (`GIT_TERMINAL_PROMPT=0`). While developing, no tunnel is needed: GitHub's own `gh webhook forward
--repo=<owner/repo> --events=push --url=<webhook> --secret=<the same secret>` (`gh extension install cli/gh-webhook`) adds a webhook
that lives while it runs. Tried for real that way on 2026-12-18, on a private scratch repo: a pushed `PROJ-1` commit on the uat
branch was heard, fetched and found on uat only; an unsigned message got 401 and the pages' address on the webhook port 404.

## What it serves

| Address | What |
|---|---|
| `/api/docs` | the project's name (its folder's, "kavita" → "Kavita") and each FSD with a `specs/fsd/<doc>/truth-map.json` |
| `/api/truth-map/<doc>` | the truth map page's data (below), read from the file on every request; 404 for a doc the listing doesn't name |
| `/api/changes/<doc>` | D705, read only: answers not saved yet (from the truth map's `committed`), the files under `specs/fsd/<doc>/` a save would commit, the rulings still waiting to become FSD words (`own`, `toPlace` with each question's number, `toDraft`: the app is right and no new sentence yet, D760; `draftGuide`: the spending limit to suggest for those, D781), the branch, the git name a save would use, the AI draft's state |
| `POST /api/rule/<doc>` | D705: `{questions, answer, words, mapId}` (D760: and `takeOut`; D767: and `section`) → `PmAnswers.Apply` per question (as `fsd rule`, refused when `mapId` isn't the map's), then `fsd rulings-check` |
| `POST /api/words/<doc>` | D705: `fsd write` with no cost cap: the PM's own words; with `{section, item, mapId}`, words about code no section covers placed there; then `rulings-check` |
| `POST /api/draft/<doc>` | D705, paid: `{maxCost}` (a dollar figure above 0, at most 100) → `plugin/scripts/fsd-write-run.sh --max-cost` in the background; its state in `/api/changes` |
| `POST /api/review/<doc>` | D705: `fsd check` (gives a new heading its id, the only thing it writes), its list of section changes, and each changed line of the chapters against HEAD, before and after, with the heading above; D760: then each sentence Save itself will change or take out (`FsdWrite.Preview`, nothing written), and `notGoingIn`: the words that can't go in, with why |
| `POST /api/save/<doc>` | D705: `{mapId}` (D760: refused when the answers changed since the page showed them) → `fsd check`, the PM's sentences written into the chapters (`fsd write`, free) and checked again, then one commit of `rulings.yaml`, `chapters/` and `ids.json` (and `specs/trace.yaml` when the check moved its entries) under `git config user.name`; never a push; then `rulings-check`. If anything fails after the chapters were written, the files go back as they were |
| `POST /api/rule-on/<doc>` | D762: `{on, answer, mapId}` (the test map's id): `remove` or `clear` on a whole feature, `feature:<id>`, or one behaviour, `flow:<id>` (`fsd rule-on`); then `rulings-check` |
| `POST /api/place/<doc>` | D755: `{flow, section, words, mapId}` (the test map's id): the PM's sentence about a behaviour no sentence mentions, or a whole feature (D762, `flow` is then `feature:<id>`), at the end of the section, linked to it; then `rulings-check` |
| `/api/tests` | D708, read only (D754–D757: `sections`, each section something belongs to and its rank; D768: a feature's `rank` in `groups`; each behaviour's `fits`, `fitWhy`, `inherits`; D761: `groups`, and each behaviour's `group`, `grouped`, `groupWhy`; each area's `left`) (D713, D714: each behaviour also gives the FSD sections its sentences link, and its three parts once worded): `TestPages.Overview`, the test map as `tests map` builds it: each area and behaviour with its number, coverage word, priority, and edge cases proposed; which answers differ from the last commit (`saved`, `unsaved`); who and when from `git blame`; the map id; the git name and branch a save would use. 404 with how to make one when there are no flow files |
| `POST /api/tests/answer` | D708: `{number, call, note, mapId}` → `TestPages.Answer`, as `tests answer` (`5 critical`, `5.1 clear`, `7.1 E6 critical` with a note), refused when `mapId` isn't the map's |
| `POST /api/edge-cases/ticket` | D796: `{key}` → a ticket in the project's tracker under this person's sign-in, then one commit of `specs/tests/tickets.json`; refused when it has one, or its answer isn't saved |
| `/api/projects`, `POST /api/projects/open` | D795: the projects whose dashboard was opened on this machine (`~/.stangent/projects.json`, folders only; `STANGENT_PROJECTS` names another file), and `{path}` → `{url}`, one of them served on its own free port by this same process, so no answer can land in another project. A folder not in the list is refused. The sidebar shows the drop-down once there are two. The theme is kept in a cookie, which ports share |
| `POST /api/tests/save` | D708, D791: one commit of `specs/tests/answers.yaml` under `git config user.name`, with any test page written before D791 taken away, never one written by hand; refused when an answer names what the app no longer has; never a push |
| `/api/tickets/<doc>` | D721, read only: `TicketLinks.Build`, the tickets linked to the truth map: created from a ruling (`tickets.json`, D799), by a ruling's `jira:` line (both committed, every machine), or a ticket pulled here whose latest bug proof stopped on an entry (matched by the entry's section and sentence or link); each with its title (no status, D799), a link to the original (none for a replay's `.invalid` site), when it was pulled, Stangent's posted question, the latest comment after it (Stangent's own left out), whether the question still waits, and the rulings posted back |
| `POST /api/ticket-pull` | D721 (3), "Check for new comments": `{key}` → `ticket pull`'s code under this person's tracker sign-in, then its `Ruling:` replies read as the pull reads them (a reply drafted into `rulings.yaml`, uncommitted, the truth map rebuilt); free, no AI; refused while the AI drafts |
| `POST /api/ruling-ticket/<doc>` | D799: `{entry}` → a ticket in the project's tracker for a saved ruling that the app must change (`RulingTickets`), under this person's sign-in, then one commit of `specs/fsd/<doc>/tickets.json` alone; refused for any other ruling, one not saved, or a finding a ticket is linked to already |
| `POST /api/ticket-post/<doc>` | D722, "Post to KEY": `{key, entry}` → one comment on the ticket (`RulingPosts`): "Ruling: the app is right", who ruled and when, the section and sentence; refused unless the ticket is linked to that finding and its ruling is committed, and a second time (who posted it and when); kept in `.stangent/tickets/<KEY>/ruling-posted.json` and `.stangent/posted.jsonl`, and a later pull reads it as `already` |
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
- **A section's one status:** a finding waiting → Ruling needed; else a keep with no sentence (`needsWords`, D417), or a
  ruling that the app is right while the FSD still has the old words (`oldWords: owed`, D760) → Words needed; else any finding → Settled; else Not checked.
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
  D760: **"The app is right" changes the FSD's sentence too.** On a difference it opens the old sentence in a box to edit
  ("Record answer" stays off until it changes); on something the app doesn't do it first asks "Take it out of the FSD" or
  "Write a new sentence". "Leave the old words for now" records the ruling alone. Until the FSD changes the strip says so:
  "The FSD still has the old words." (`owed`: it counts in "Needs you", with "FSD still to change" at the box's top), or
  "… Saving puts the new ones in." (`on-save`). A sentence taken out stays listed as "Taken out of the FSD", with who ruled.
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

## The main page (D719, D723–D730)

The address `/truth-map` (and `/`, `/home`, `/tests`, `/fsd`, which land here). The sidebar has Truth map, with the number
of places that need the PM, and Settings. The page opens on the first place that needs the PM. The address keeps what is
picked (`?section=S-0019&tab=rulings`, `?area=5`), so Back and a shared link work.

- **The list on the left:** a search field ("Section, screen or ticket": a section by its number, title or words, or by
  a part of the app on its Tests tab (its name or a screen in it), a ticket by its key or title, landing on its section); one "Show" dropdown (D778): All, Needs
  you, Rulings to give, Sentences to write, Edge cases (to decide, or called a real problem and not handled yet), Nothing found (the review said nothing about the section). A number counts things, not sections, as the sidebar's and the lines' do (D797); All and Nothing found, which count nothing waiting, have none; under a kind of work each line's number counts only that, the first place
  that has some opens on the tab where it is done, and Previous and Next keep to it. The dropdown is the right end of the search box. Then one list (D765): the FSD's sections by chapter (a
  chapter with one section has no header of its own), each with a plain count, small and bold (D783), of what waits on the PM there (rulings
  waiting plus kept findings owing words; nothing when settled, or when the review said nothing, D766), and
  on from them the app's features no section is about, by screen ("Settings"; "Other parts of the app" for those on none), each counting one while its
  question waits; the app's own menu ("Account") is a small label inside a screen, never a fold. **A tree (D762):** a chapter or a screen is a heading that folds, its lines set in under it, no line beside them (D779); a folded one
  shows how much waits under it. The FSD's chapters start open, the screens folded, the one holding the picked line always open; a search or
  filter opens all. Last, "What belongs to no feature", its count in grey (never "Needs you"). The app's areas are not in the list (D734): each opens from a Tests tab. A section's count adds the
  edge cases waiting in the parts its Tests tab lists; the backlog's line shows those of the parts no sentence links to in
  the body colour (it then counts in "Needs you"), else its grey backlog count. Below 1024px the list folds under a "Contents" button
  naming the picked section.
- **A section on the right:** its number and title, and one sentence saying what waits in words ("A ruling and two things the FSD doesn't say yet
  wait on you. Of the six sentences, three are settled and two have no finding."). Text tabs: The text, Rulings, Tests,
  Tickets, a muted count only for what waits; arrow keys move between them. A "Show" dropdown at the bar's right narrows
  the tab (Needs you, Ruled, Agreed, … All), opening on Needs you when something waits, with a line saying how many it
  hides. Previous / Next follow the list's filter ("Next that needs you: …").
- **The text (D733):** the section's own text (the committed text, D380), clean, laid out as the FSD page lays it out:
  its sentences as bullets, its lists and tables as they are (`FsdReading.SectionBlocks`, the row's `blocks`). No dot, no
  word, no "Show" dropdown: a sentence's standing is in Rulings only.
- **Rulings:** each finding in DESIGN.md's Finding box, what waits first: its status at the top with the
  kind in words, "The FSD says" beside "The app does", then the strip (tinted while it waits) with the answers named by
  their outcome and, for two answers, one line saying what each changes (D735: never "a draft until saved", which the
  ruling line and save bar say); a kept finding owing words gets "Add it to the FSD". What the FSD doesn't mention is one list instead
  (D764, below); a ruled one says who and when, with "Change" (its answers again). A ticket whose posted question
  asks this finding shows inside the box: "Also asked in ticket KEY", the latest comment, "Check for new comments".
  Once its ruling is saved, "Post to KEY". A saved "the FSD is right" or "take it out of the app" has "Create YouTrack ticket", then only the ticket's link (D799).
- **Where a behaviour shows (D761):** where `stangent groups` put it (`docs/groups.md`); the page sorts nothing. The left list has
  the FSD's chapters, then the features no section is about under their screen (D765), then
  "What belongs to no feature". The rulings on code no section covers sit with their feature too (D762): `/api/truth-map`'s `features`, and on
  an FSD section the ones that belong there. With no flows to read, they are one list as before, "What the app does that no section says".
- **A feature the FSD has no section for (D762)** has Rulings and Tests. Rulings opens with one question, "The app has Email (Settings, under
  Server). The FSD says nothing about it. Should it?", with two answers: add it to the FSD (the sentence, and the section it goes in),
  or take it out of the app. The answer covers everything in it that has none of its own,
  listed under it as "Goes with the feature": only the question counts in "Needs you". One the project's `fsd.scope` leaves out isn't asked: nothing on its line in the list (D766), and its page says why.
- **Tests (D754, D757, D761):** on a section, the behaviours its own sentences link to, then apart, under **No
  sentence yet**, the others that belong to it. On "What belongs to no feature", what has no feature yet or
  belongs nowhere, by part of the app. **One priority per feature (D768):** on every section's and feature's
  page one box, for everything on it; what had an older rank from its part of the app says "As set earlier" until the feature has its own.
  A link the PM answered "no" to is none. A section's priority comes with code's suggestion; a behaviour's own wins. The tab opens on
  "Needs you" when an edge case waits (D729). An old `?area=N` link opens the line holding that area. A risk sentence all
  behaviours of a screen share is said once (D739).
- **Nothing is decided on Tests (D762):** it shows tests only. What a ruling means for them is said under a behaviour ("Tests to be removed", "Tests
  need updating", "Tests to check", `docs/groups.md`); a ruling on the whole feature is said once, on top.
- **What the FSD doesn't mention (D764):** one open list in Rulings, "The app does these; the FSD doesn't mention them" (`Gaps.tsx`): one row each with
  the same two answers as icons, said in words once above the list (D769), whether the FSD's review found it or only `stangent groups` did. What waits comes first ("The first one waits on you."), with no tag on any row (D767), then what can be answered, then what
  was; the "Show" filter narrows its rows (D790). One thing found both ways is listed once: `TruthMapPage` gives a finding `flows`, the behaviour it links to and those that
  start on a code line it cites. A page opening with no written name yet
  reads "Opening this page". "Add it to the FSD" starts from what the review says
  it does. Every row asks which section its sentence goes in, the
  page's own picked already (D767): it goes in at once for a behaviour, at the save for a finding. Save asks where only for words that came without one (a ticket's reply).
  Two controls the app names alike on one screen share one ruling, so one answer, and the row says so (Kavita: 6 rows).
  A behaviour's sentence: `POST /api/place/<doc>` writes it (`fsd write --flow`), the truth map is rebuilt and the behaviour moves under that section, "not
  saved yet" until Save. To take one back before Save, undo the chapter and `rulings.yaml` in git: the page has no undo for words already in the FSD. When the
  section has the sentence already (D759) none is added: the behaviour is linked to it, and the save bar says so until the PM opens another section.
- **One sentence (D803, D809):** `SentencePage.tsx`, over its section's page, at `?section=…&tab=…&sentence=<id>`; opened by "Open" on a finding or by the
  sentence in The text. `TruthMapPage` gives each of a row's `sentences` its `id` (`FsdSentences.ForPage`: the section's permanent id and a fingerprint of
  its words, so a reworded sentence is another page), `under` (what it stands under) and `check`, its own check from `sentences.json` with `codeChanged`
  (against prod's commit, D813); the map's `prodRef` and `prodBranch` say where prod's code was read from, or that there is no prod branch yet, under "Checked";
  each linked ticket's `where` (D816, from `/api/tickets/<doc>`): each environment whose branch is here, prod last, `on` when a commit on it names the key
  (`Environments.Where`, as releases find a ticket's commits, so a copy on a release branch counts): "On prod.", "On dev and uat, not on prod yet.", "No commit names it yet.";
  each finding has `sentences`, all it speaks of, and `evidence`, its code lines. No `id`: a title, a lead-in or a table's header nothing speaks of. The
  status: the finding's, but "Differs" once ruled that the app must change; with no finding "Not checked", "Can't tell" or "Nothing to check". Below: edge
  cases, tickets and tests of the behaviours linked to it, narrowed by "Show" above five things, opening on what is still open.
- **Tickets:** the tickets linked to the section, waiting ones first, each with what it is about and "Open in the
  tracker".
- **An area of the app:** inside a Tests tab (D738), no page of its own; what it shows is below.
- **Save:** a bar at the bottom while answers aren't saved, "Review and save" (D705's page). After a save, that page lists
  one "Post to KEY" per ticket whose question the saved rulings answer; nothing is posted by itself.
- **Settings:** the theme, Same as this computer, Light or Dark, kept in this browser.

## The FSD, to read and print (D706)

Its own page again since D733 (`/fsd`, "FSD" in the sidebar; D723 had folded it into a print link): `GET /api/fsd/<doc>` (`FsdReading.Build`). The FSD as last committed, so
never words nobody approved: its title, a version line ("Last changed on 18 November 2026 by Pat (commit f4abc65). Made on
13 December 2026."), a contents list linking to each section, then every section with each sentence a bullet, since each is a
requirement (the introduction before the first heading stays paragraphs; no numbers, which would move when a sentence is
added), the words unchanged (`FsdReading.Sentences`, tested word for word). "Save as PDF" opens the browser's own print
window: the contents on the first page, each chapter on a new page. No PDF library and nothing installed.

**On paper (D746).** The PDF looks the same whichever theme the screen shows: `design/tokens.css` keeps its dark values
inside `@media screen`, so print always gets the light ones (no script at print time; the `beforeprint` switch D706 had is
gone). No browser corner text (the page's title, its address, the date, "1 of 13"): `@page { margin: 0 }` leaves the browser
no room for them, Chrome and Firefox (Zen) then leave them out, and the page's own 18 mm × 16 mm margins are the printed
body's padding, repeated on every sheet by `box-decoration-break: clone`. So there are no page numbers. Checked 2026-12-14 on
Kavita's FSD (13 pages), printed headless in light and dark: Chromium with its own header and footer on and backgrounds on
(nothing in the corners, the same colours), and Firefox's engine through Zen (light paper in dark; before the change a dark
page). `FsdPage.test.tsx` holds the rules as written. **Gaps:** Safari is not checked: WebKit takes the light colours (checked
in a WebKit view), but it clones the margins only for inline text, so a chapter running onto a second sheet starts at the
paper's top edge there, and whether Safari leaves out its own corner text at a zero margin is untested. `stangent fsd export <doc> --read` writes the same copy
as Markdown, `<doc>.read.md`.

## An area of the app (D708, D714)

An area of the list opens on the right: its name in plain words, one sentence with its coverage word and the counts ("Tests:
Very low. This code can go 52 ways. Tests pass through 9 of them without checking the result, and never try 43.", D740), its priority (a select; Critical and
Important are worked on first), who set it, and code's suggestion with "Use Critical". Then its behaviours in one table,
Behaviour, Tests, Priority (D770): each one row (its screen beside its name, its risk and the FSD's sentence under it; D717: the writer's short name, "Select an image", else its name clamped to two lines; its rules tested
and not, the edge cases to decide and how many look serious, and those the PM called critical),
its coverage, and its own priority (a flag until it has one). A behaviour an AI wrote about opens to three parts, each named at the side, the start of every
sentence in bold (D774): **Edge cases** first (then in one line the kinds checked with no problem found), **What the app does** (the
usual way, with the behaviour's full sentence, and each case it handles), **Who may do it** (cases on a 🔒 path, role rules), each rule with Tested, Partly
tested, Read, not proven, Not tested, or Not measured (a guard in code included), with "Input check: …" before one that is (D715, D771: the others are
business rules, an access guard sits under Who may do it); each rule has a flag for its own priority (D773, `docs/tests.md`). A behaviour the writer hasn't worded opens to the code's rules, said from a fixed table
(`TestPages.Plain`), with no word on edge cases (D791). What isn't listed is counted under them.
One with an edge case waiting says so in bold and stays closed. Coverage words: None (no test runs any of it), Very low (tests run it,
check nothing), Low (under half checked), Medium (half or more), High (90% or more), Not measured, counted as `tests map`
counts them.

- **Suggested priority (D709):** while an area has none, its row says code's suggestion and why, without counts
  ("Suggested: Critical. Saves data and checks who's allowed."), and "Use Critical" under the select sets it in
  one click, as any priority. Code reads three risks per behaviour from the flow files: *checks who's allowed* (an access
  check or role rule of its own, not the shared sign-in check), *saves data* (a database save, a file written or
  deleted), *talks to services outside the app* (an outside call); the same words as the risk sentence (D740, D749).
  Critical when one behaviour saves data and checks who's allowed; Important when any behaviour has a risk; Not needed when the area only shows things; one step
  lower at High coverage; none for shared code. Nothing is written until the PM uses it. Kavita: 15 Critical, 3
  Important, 10 Not needed.
- **An opened area:** one sentence with the counts (D740: "This code can go 53 ways. Tests prove 2 of them work, pass through 9
  without checking the result, and never try 38. The other 4 couldn't be measured."), who set the priority, what code
  suggests with counts, then its behaviours in the order of their screens (D710): screens A–Z, "Opening a page" and "Background jobs" last;
  what is left of a part of the app, with more than ten behaviours, shows its screens folded ("Cbl manager, 6 behaviours"), one with an edge case
  waiting or an answer not saved open. A behaviour's name is the AI's sentence when `tests words` gave one; else, by code,
  the button's text when it reads as a label and no other button on its screen has it, else the function it calls in
  words ("Update filter"; two "Add"s become "Add filter to stream" and "Add external source to stream"); a page opening
  "Opens Reading Lists (/lists)"; a job its method in words ("Backup database"), or its own job name when two jobs share a method ("Kavita+ want to read
  sync"). One line says where unworded names come
  from. The screen is the folder its code starts in, in words, "modal" read as "dialog" ("Import cbl dialog"). Under each
  name, its risks in a sentence ("Worth testing: it saves data and checks who's allowed.", D740), left out where its edge cases
  name them one by one, the full sentence when the row shows a short name, and the FSD sentence a truth map links to
  it (never a review's note on code the FSD leaves out); its coverage word; its own priority, a flag unless set.
- **Edge cases** (D774), the first group of an opened behaviour, under "Found by an AI. You decide if each matters.": each a line like a rule's, its sentence, why it matters ("Looks serious. …" where the AI or,
  for E3 and E4, code says so, D742), its state (To decide, Not handled, Fine as it is) and the same flag: Critical, Important, or "Not needed: fine as it is". A real problem offers "Say what should happen instead"
  (the `--note`), kept when it is ranked again; below it, who decided and when, once saved. "Not decided" takes it back. One called critical or important, once saved, shows its ticket or "Create YouTrack ticket" (D796, D797) and the pulled tickets that touch its code, never how far the ticket or a fix is (D799); one whose code changed stays, marked so.
- **Save:** a bar at the bottom while answers differ from the last commit ("3 answers are not saved yet. They count once
  saved, as a commit by Planter PM on `main`. Nothing is pushed.") with Save; then "Saved as Planter PM on branch `main`
  (commit abc1234). Nothing was pushed." With no git name, Save stays off and the bar says how to set one. Separate from
  the FSD's Save page: a different file, a different commit.

## Save answers (D705)

The address `/save`. The subtitle names the branch and the git name the commit is made under, and says nothing is
pushed; with no git name it says how to set one, and Save stays off. Then, in order:

1. **Your answers:** each answer not saved yet, by section; changed or undone on the truth map.
2. **What saving approves:** how many rulings change a sentence (D760: no click of their own any more; Save writes every ruling waiting with its words, older saved ones too), then `fsd check`'s list (new section, removed, renamed, moved, words changed) and each changed
   sentence before and after, under its heading, with the ruling it came from (who and when, or "your answer, not
   saved yet"; "Drafted by AI from …" for a ruling that the app is right); what the check refused, with Save off; D760: the sentences Save will change or take out ("Removed."), not
   written yet, so an answer can still be undone, and any that can't go in, with why. Read again after each step.
3. **Save:** one commit, then "Saved as Pat on branch main (commit abc1234). Nothing was pushed."
4. **Not needed to save (D781),** only when there is some: each sentence with no section to go in (not picked, not found by the review, its feature under none: D782), in full, with a link to the place on the truth map where one is
   picked; and the rulings that the app is right with no new sentence yet: "Draft the sentences" stays off until there is a spending limit in dollars, typed or the one
   suggested ("Use $2"), with what that goes by: this FSD's last drafting run, else similar AI steps. The AI writer then runs in the background (the page looks again every
   3 seconds and says when it ends and how).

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
  `dark`), else the system's scheme; the switch in Settings comes with Settings. Dark is for screens only: print is light (D746).
- **Moving between pages (D747).** The dashboard's own links (the sidebar, "Review and save", Save's links back) change the
  page without reloading it: the sidebar and the truth map already read stay, and each followed link opens its page fresh.
  Back and Forward work as before. The browser follows the rest itself: a new tab (a modifier key, `target`), another site,
  a download, `/api/…`, and a jump within the page such as the FSD's contents (`App.tsx`, `inAppPath`).
- **The FSD opened again (D748).** The page keeps the last copy it read of each FSD while the tab is open and shows it at
  once; it still asks the server each time (reading the commit takes about 0.2 s on Kavita) and changes only if the words
  did. The first visit shows "Reading the FSD…" for that moment.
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
committed keep counted as unsaved, Save refused without a git name, D760's new sentence shown, undone, and saved in the ruling's own commit, a ruling with
none counted as waiting, a sentence taken out and asked again if the FSD says it again, a failed save put back, a limit required for the paid draft, writes from
other pages refused (no header, a form, another site's Origin). A ruling code moved (D676) stays its author's though its lines are new to git. Page tests for Home, Save and the answer
buttons. `DashboardTestsPageTests` (D708), on a small test map in git: the coverage words and the opened row's sentence, each
area and behaviour numbered as `tests answer` takes them, an answer written and shown not saved, Save committing only
`specs/tests/`'s answers and pages as the PM (a staged file elsewhere left alone, the pages naming who answered), a
priority taken back counted as unsaved, an answer against an older map or with no map refused, Save refused without a
git name, writes refused without the header or from another Origin, no test map answered 404; `TestCasesTests` for edge
cases on the page (numbers, an area's answer, saved once committed). Page tests for the Tests page. Tried on a copy of
Kavita's test map in a headless browser (2026-12-13): Reading Lists set Critical, a behaviour Important, the Want to Read
edge case answered as a real problem with a note, Save: one commit as the PM, the index naming the PM; desktop, 375px and
dark. A fresh reviewer read the commit (2026-12-13): five faults, each fixed with a test (a project in a subfolder of its
repo never counted anything saved; "Change answer" dropped the note; a behaviour's answer taken back showed saved; a huge
number gave a 500; Save could take a hand-written page in `specs/tests/`). A fresh reviewer (2026-12-13) read the commit: two real faults (a carried ruling read as a draft; Undo on new
words would clear the saved ruling), fixed with tests, and five small ones fixed (the commit message for words only,
the Origin's port, a wrongly typed body, a running draft on stop, "Check again" after a failed check). Tried
on a copy of Kavita in a headless browser (2026-12-13): Home → Open 7.2 → "The app is right" → Review and save → the PM's
own words written → Save, one commit as the PM; a control in a group answered on its own; phone width and dark. Looked at on Kavita's real truth map, desktop and 375px, light and
dark (D674), and read against `DESIGN.md` by a fresh reviewer. Not yet: `stangent design page --screens` with the
dashboard as the app (D672).

Built and checked 2026-12-14 (D730): `DashboardTests` gains the count per section, sentence marks (a short sentence
never taking a longer quote's mark) and the entry's identity; `RulingRepliesTests` gains the tickets on Kavita's shape: a
ticket asking an open ruling with its latest comment, a saved ruling posted once and read back by a later pull as
`already` (also on a machine with no record), and a ruling changed since saving refused. Page tests: `MainPage.test.tsx`
(the list, its filter and counts, Previous / Next, search, the tabs, Tests and Tickets, Post to KEY), `TruthMap.test.tsx`
and `TestsPage.test.tsx` moved to the new page. Tried on a copy of Kavita with its nine pulled tickets in a headless
browser: 7.2's three things waiting, the backlog's 55, desktop, dark and 375px, no console errors, nothing wider than the
window. `impeccable detect` on the rendered pages: only D730 (7)'s two hairlines. A fresh reviewer read the diff and the
screenshots: its faults fixed with tests, its design points fixed or kept with reasons (D730 (9)).

## Known gaps (D705)

- Save commits the whole `rulings.yaml`: a change Stangent made there and nobody committed (a review refresh) goes in
  with the PM's answers, as `/stangent:rule` does today. The page lists answers and FSD sentences, not those lines.
- D760: Save takes every ruling that has its words, not only today's: one can't be held back, only reworded first.
- D760: once a sentence is in the FSD, taking it back is a change in git, not on the page.
- The paid draft needs Claude Code installed and signed in on the PM's machine, and the plugin's scripts beside this
  build or named by `STANGENT_PLUGIN_SCRIPTS`. Stopping the dashboard stops a draft still running (its process tree);
  what it spent so far stays spent.
- When `fsd check` moves trace entries, Save adds `specs/trace.yaml` whole, other uncommitted edits in it included.
- A finding with no question number grouped with numbered ones (D677) shows no answer for its own controls; rare.
- Tried by no real PM yet: that try comes next, before any other page (D705).

## Known gaps (D708)

- Home doesn't list the edge cases waiting yet; the Tests page's notice does.
- D709's risks can't tell a delete from a save, and see no money risk (the flow files hold no such fact). An app with access
  checks everywhere gets many Critical suggestions (Kavita 15 of 28).
- D710's screens are folder names, not the app's own page titles; Kavita's Customize still has 55 of them. A function
  named after an event reads oddly ("Dropped" for a file dropped on the page).

## Known gaps (D730)

- "Leave it out of the FSD" isn't offered, by the owner's choice (D763): what stays in the app gets a sentence.
- A ticket question about nothing in the FSD is listed under "Not in any section" and answered in the tracker; there is no
  finding to answer on the page.
- A ticket pulled only on a developer's machine shows on that machine alone (D721's cost); "Check for new comments" needs
  the tracker sign-in (`stangent jira login` or `youtrack login`).
- Search finds a screen and lands on its area, not on the sections that describe it.
- Rule tags Input check and Business rule wait for D715; short behaviour names for D717.
- `impeccable detect` reports the list's 1px edge and the Finding box's middle line as side stripes (D730 (7)).

## One look, one wording (D785)

DESIGN.md's Components say how each control looks and its rule 9 which phrase each thing has. Every drop-down is `Select.tsx`, the page's own menu (D786; a page test
fails on any `<select>`), dates and the "Git doesn't know your name" words through `words.ts`. A status is its word on a tint on every page, its look picked by `Status.tsx` from what the word means (D808).

## Not built yet

Hosting beyond this machine (D665).
