---
phase: 8
name: dashboard
status: in progress
consumes: {}
provides: {}
---

# Phase 8: the dashboard

**Grill started 2026-12-11 (D22),** ahead of D660's order (G.1–G.3, then the audit gaps); which is built first is the owner's
call. The brief: `spec.md` item 8. Planned already: the PM edits the spec and answers rulings through it (D12, D371); release
records are kept for it (D612). Open since earlier: sign-in for the PM, company SSO or GitHub accounts (`questions.md`).

## Grill

1. **Who it serves first:** the PM and the developer, both from day one (D664).
2. **Where it runs:** on the user's own machine, `stangent dashboard` on localhost, hosted later without a rewrite (D665).
3. **The pages:** search bar, home, the truth map at the centre (map, section page, open questions), the app map bare, releases;
   no ticket page, the tracker is linked; agent runs later (D666). The app map, Questions and Words to write dropped (D707).
4. **Design tools first:** a palette from one colour (DS.1), designs in a Claude artifact (DS.2), reference-driven design
   (DS.3), taken up now and used on the dashboard itself (D667; the items on `roadmap.md`). Open: build them as `stangent`
   features first, or design the dashboard by hand with them first and build the features from what worked; their order;
   where Stangent's own `DESIGN.md` and tokens live.
   **Settled (D668):** by hand first; Claude picks the references and adapts them.
5. **The truth map's look, first round (2026-12-11, by hand, D668).** References looked at, and what each lends:
   - a code coverage report (Istanbul's HTML report): the document shown whole, each line marked in place in a gutter;
     here each FSD sentence is a line, marked by what the comparison found. Not taken: whole-row red and green fills.
   - a translation tool (Weblate's project overview and editor, from its docs; its live site has a bot check, skipped):
     one row per part with a bar of its states and counts; source beside target, one string at a time. Here: one row per
     section with a bar (agreed, differs, not in the app, not in the FSD); the FSD sentence beside what the app does.
   - GOV.UK's task list and Carbon's status-indicator rules: colour only what needs a person, plain text for the rest;
     colour plus shape plus a word; a group takes its highest-attention state. Here: only "Needs a ruling" is filled.
   Not used: a paid screen library (pixlpin; DS.3 says only on need). Two marks kept apart: the bar shows what the
   comparison found, the tile and the status column show what a person must do (rule, write words, nothing).
   Palette by hand (DS.1): ink blue made into OKLCH steps 50–950, neutrals of the same hue, orange, violet, teal and green
   for the four findings, each step's contrast with white worked out. Type: Inter for the interface, Source Serif 4 for
   the FSD's own words, JetBrains Mono for code. Mockups with Kavita's truth map, as a Claude artifact (DS.2 by hand):
   https://claude.ai/artifact/LoahFBzKqGLioYMMTnMPW9 (truth map, section 7.2, palette). Waiting on the owner's comments.
   **Second look (2026-12-11), on the owner's word** ("reading list hard to read ngl, truthmap feels very hard to read also, in
   overall it doesn't look modern"): kept the ideas, dropped the old-fashioned forms. Gone: the serif FSD text, the gutter
   marks with no words, struck-through text, thin coloured bars, the numbered tile strip, small grey 12–13 px text.
   Now: one typeface (Inter), a left sidebar, one blue banner for the one thing waiting, four big-number cards, filter
   chips (all, needs you, need words, differ or missing), chapters as cards with each section's findings in words and one
   pill for what to do; the section page is one column of cards, one per FSD sentence, the open one with the FSD and the
   app side by side (25 against 10) and the two ruling buttons in the card.
   **Third look (2026-12-11), the owner asking whether the section page overwhelms a PM** (my read: yes, nine equal
   cards for one decision and four jobs). Rule taken for every page: lead with the PM's jobs, findings second.
   Section page: tabs "To do" and "Read the section"; To do = Decide (the one question, 25 against 10, two buttons),
   Words to write (4, each with a draft on click), then Settled and Not compared folded away; code lines behind a
   "Show code lines" switch for developers. Truth map, kept as the owner liked it, four fixes: the number cards count
   jobs and progress (words to write 70, changed since ruled 0, sections settled 11 of 23) instead of findings; the
   findings drop to one line; "changed since ruled" back (D666 named it, the second look lost it); the 55 words for
   things in no section, the biggest job, get a proper card instead of a dashed footnote. **Open:** the mockup says
   Stangent suggests a section for each of those from its screen; not checked whether that exists, to grill.
   **Checked:** Stangent doesn't suggest a section for code no section covers; `fsd write` needs `--section` and never
   guesses (docs/spec.md). The mockup now says the PM picks; a suggestion by screen was DB.1, decided as D676 (pages inside one address).
6. **The other pages, first look (2026-12-11, owner "keep going"),** same style, the job-first rule:
   - Home (Kavita): search that filters as you type (sections, screens, flows, files); "Waiting on you" (1 decision, 70
     words); cards for the truth map's progress, the last comparison (comparing again is paid, a cap asked first), releases
     (none for Kavita).
   - Releases: real data from bar 3's run on the Sonarr fork (D640), since Kavita has none: one card per release, a
     five-step bar (built, MR opened, merged, deploy, tracker told) and the next step in words; the failed deploy is the
     one loud card. PRs #13, #15 and #16 shown as waiting for review, as at the run; not checked since.
   - App map (bare, D666): an area's flows on the left; a flow told in 7 plain steps and its early stops, from Remove Read's
     85; all steps and code lines behind a switch. The plain words are what D416's view writer makes (paid), not code.
7. **A release's own page and its reconciliation (D669, 2026-12-11, owner asked).** `fsd reconcile` was 2c's and is cut;
   `ci main`'s rulings-check already flags changed links. Drawn as a made-up release on Kavita's real truth map, labelled
   "not built": the progress steps end in Reconcile; each ruling whose linked code the release changed asks the PM
   "still right?" or, for a ticket made from an "FSD is right" ruling, "fixed?" (confirming needs a paid compare).
   **Settled after (D670):** a merge to main compares the touched sections again on its own, under a standing cap; the
   PM still confirms "Agreed". So the release page's "Fixed?" card becomes "Compared again: now agrees, confirm?".
8. **The PM's pages (2026-12-11, owner "pm pages"),** from Kavita's real truth map: **Questions** (tabs Waiting 1,
   Changed since ruled 0, Answered 19; answer in place) and **Words to write** (Ready 15 by section, each to write or
   draft, "Draft all" paid; Needs a section 55: 51 on `/settings`, picked per item since its tabs span sections, 4 on
   screens the FSD never mentions). Both under Truth map in the sidebar. Not drawn yet: tests and CI, a table of contents,
   FSD editing (D12, D58), settings and spend, agent runs (later, D666).
9. **Glance, then open (2026-12-11, owner: "easy to read, but also informative on first glance, but expandable if
   needed").** Rule for every page: a sentence under the title says where things stand in numbers and words; lists are
   one line per item; the detail opens in place under a chevron, never on another page first. Applied: truth map rows open
   to each finding in words with its ruling; releases are one line each (status pill), the one needing you open; words to
   write are folded groups, the first open; the settings list shows 4, then more; one sidebar everywhere with Questions
   and Words to write under Truth map. Each page's script was run under node: it parses and every shown value is defined.
   Not seen rendered.
10. **Tests (and CI) page (2026-12-11, owner "keep going"; brief item 8 asked for it, D666 hadn't).** Real data: Kavita's
   test map (`kavita-testmap`, map 9eb6022b): 28 areas, 1,329 paths, 11 tested, 143 partly, 946 not, 229 not measured;
   0 of 28 areas ranked. The PM's job leads: rank the areas (`tests answer`; fill and words start from critical, then
   important); 1 edge case to answer. Areas one line each with a bar and a rank picker, Reading Lists opened to its 9
   behaviours. CI: Kavita has none set up, said so. "Tests" added to every page's sidebar.
    **Reworked (owner: "i dont get the tests page supposed to be?").** Titled by its question, "If something breaks, will
    we know?", answered "Mostly not"; the PM's one job (rank each area) as the lead card; each area one line with a plain
    answer (Sometimes: a test would catch some breaks; Rarely: tests run it but check almost nothing; No: nothing tests it)
    and the rank picker beside it; opening an area gives one plain sentence, then developer numbers in small type; paths,
    partly and not measured only under "The numbers, for developers". The three Kavita.Services areas shown as one,
    "Background jobs" (26 rows, not 28): ranking that row would rank all three.
    **Reworked again (owner: "feels like a quiz page, not professional or working env").** Now a work tool: title
    "Test coverage", factual subtitle, two figures (0.8% caught, areas prioritized), one info line on what priority does,
    filter (All, Not set, Critical, Important), a table (Area · Caught by tests with a bar and "2 / 53 (4%)" · Paths ·
    Priority), rows opening to the breakdown and behaviours. No question titles, no "your job" boxes, no verdict words.
    **Fewer numbers (owner: "too much numbers, so hard to read").** The table is Area · Coverage · Priority; coverage is
    one word, Low (some breaks would fail a test), Very low (tests run it, check almost nothing), None; the only figure at
    the top is areas prioritized; counts appear only in one sentence when a row is opened.
    **Applied to every page (owner "Yes, all pages").** Truth map: the four number cards and the findings line gone, one
    header figure (11 / 23 sections settled), a slim "Ruling needed" notice, no count line under each section, statuses
    "Ruling needed" / "Words needed" / "Settled" / "Not checked". Home: "Open items" (ruling needed, FSD wording to
    update) with icons, not counts. Section 7.2, Words to write: headings without counts ("Ruling needed", "Wording to
    update", "Ready to write", "Needs a section"). Questions, Releases, the release page: neutral subtitles. Tab counts
    (Waiting 1, Answered 19) kept, as work tools show them.
    **Polished with the design skill (owner: "feels AI, i guess we havent use our skill yet"; impeccable 4.7.1, polish,
    its craft floor and detector).** Out: the coloured left border on cards (a banned AI tell; also on section 7.2's folded
    lists), the five heavy coloured step bars, the loud filled status pill and orange button. In: a pipeline of small
    icons on a hairline (done, failed, current, waiting), branch/tickets/kind as a small definition list, the next step in
    a quiet panel with one outlined button. Detector fixes on every page: grey text #7b8187 (3.9:1) → #646970 (5.5:1);
    Inter, flagged as the face of AI-made pages, → IBM Plex Sans with Plex Mono for code. Three "cramped padding" flags
    left: list cards whose rows carry their own padding. The skill has no PRODUCT.md or DESIGN.md for the dashboard yet.
    **All three stages of the ui-design pack run (owner: "use the front-end skills we have, the 3 thing … check
    extensively").** Before, UI UX Pro Max (pinned copy from a bench clone, `--design-system`): Minimalism & Swiss, IBM
    Plex Sans, dark by default for dev tools (not taken: the PM works in daylight; dark stays a later theme). During,
    frontend-design: its AI tells found and removed (the SaaS card kit with one radius and soft shadows on every block,
    "→" on links, middle-dot meta strings, ALL-CAPS labels). After, impeccable critique: a fresh Sonnet reviewer read all
    nine pages' source (degraded: the canvas can't be rendered here; ~104K tokens), verdict "Swiss restraint holds, but the
    structure is still the stock dashboard kit"; fixed: visible keyboard focus, one sidebar and one count style on every
    page, underlined tabs instead of pill-in-a-track, three button styles (teal outline gone), the ruling buttons equal,
    in card order and named by outcome ("The FSD is right: change the app to 25"), no big-number headers (Home is open
    items plus one status line), text at 13 px or more in #51565c, decision codes and "bar 3" out of the PM's copy, one
    verb "Open", "Not in the app" neutral. Detector: only the three padding false positives remain.
    **Two spots fixed from screenshots (owner: "looks very weird here", "too mesh together").** The release page's
    reconcile items: one bordered list with hairlines instead of blue-framed cards, status as a dot and word ("To
    confirm"), Ruling, Changed and Code as a small definition list with the code path on one line, smaller buttons with
    the hint beside them. Home's search results: a real dropdown over the page with a shadow, groups split by hairlines,
    each result two lines (name, then what it is), the first one highlighted, a key hint at the bottom.
11. **Settled into `DESIGN.md` (D671):** at the repo's root with `design/tokens.css`; answers item 4's "where Stangent's
    own DESIGN.md and tokens live".
12. **Three more pages (2026-12-11, owner "just continue here"), my calls, for the owner to look at:**
    - **Contents** (the brief's table of contents, `spec.md` item 8): every FSD section and where it leads, from Kavita's truth
      map: one line each with its screen address; open a line for what the app does there (its linked flows), its test area
      and coverage word, releases and its truth-map status. A second tab lists screens with the sections that describe them;
      a filter box. A page of its own, not the sidebar, because the sidebar holds jobs and Contents holds places. Sections
      join to test areas by name in the mockup; built, that needs DB.2.
    - **Editing a section** (D12, D58): from the section page's "Edit section"; the section's text editable, the words a
      ruling still needs beside it with a free draft to insert, the open ruling named; checks as you edit (heading kept, no
      ruled sentence changed); "Propose change" sends it as a change request (pull request) that touches only the FSD.
    - **Settings and spend:** each AI step's limit (comparing the FSD: $1.50 a run; after a merge, PR review and release
      help: not set, with what that means), what Kavita has spent ($15.24 since 7 Nov, from its telemetry, by step), the
      tracker, code host and CI (none connected on Kavita), and the AI model. A change goes for review as a change to
      `stangent.yaml`, like the FSD. **Open:** who may change a limit; sign-in is still open (`questions.md`).
    - "Contents" second and "Settings" at the bottom of every page's sidebar. Checked: each page's script run under node,
      tags balanced, the detector (one "cramped padding" false positive as before); a fresh Sonnet reviewer read the three
      pages' source against `DESIGN.md`. Fixed from it: typing in the editor counts as a change; one notice style;
      no internal ids or file paths; "Not set" as a tag; the AI model tab says it's for reference; visible labels and 44 px
      buttons. Kept: tabs as on Questions; "Releases: none yet" (true on Kavita). Agent runs: later (D666).
13. **A Chart view on the app map (2026-12-11, owner: "i thought we have a flow chart per area? didnt we show?", then "Yes,
    add Chart view").** The flowcharts exist on layer 4's area pages, parked (D323): one per click that changes something,
    drawn by code (D273, `PageChart`), labels in the code's own words. The app map now has two tabs, Steps (the plain words)
    and Chart, from Kavita's real Remove Read chart (`specs/areas/reading-lists/page.md`): every check that can stop it and
    every change it makes, top to bottom, each check's other outcome beside it (Refused, Skips the save, Ends with nothing
    changed, from the page's scenario table); "Show code lines" adds each file and line. Drawn as a ladder in HTML, not
    Mermaid, since the page can't load it and long code labels read better in rows. Built, the dashboard would take the chart
    from `PageChart` alone (code, free); layer 4's words stay parked. Checked: script run under node, tags balanced, detector
    0 findings. Also fixed on that board: the capsule pill for "Not in the FSD" is a tag.
14. **Two fixes from screenshots (owner: "this weird 2 bar thingy, and the release design here inconsistent").** Lists drew
    two lines at the top (the box's border and the first row's own top line, 4px apart on Releases): every list box now
    hides its first row's top line, on every board, and its border is `--rule`; DESIGN.md's List says so. The release page
    had the old coloured bars: it now uses the Releases list's step row (small icons on a hairline) and the same Branch,
    Merge request and Tickets details; the "example only" label is neutral, not orange; environment tags the same on both.
15. **DESIGN.md's open items settled (D672):** a dark theme in the tokens file (`[data-theme="dark"]`, `--on-accent`
    added), chosen in Settings; the tokens file served as it is at `/tokens.css`; Stangent's own `design page` read rendered
    in the browser pane (75 tokens, light and dark side by side, no problems). Building it is a roadmap row (phase 8).
16. **The stack (D673):** a C# server inside the CLI, pages in React (owner; I had recommended plain pages). First page to
    build: the truth map, read only, from Kavita's truth map.
17. **The truth map page built (D674, 2026-12-11), read only:** `stangent dashboard` serves it on 127.0.0.1 from
    `src/Stangent.Dashboard` (API `/api/docs`, `/api/truth-map/<doc>`, `/tokens.css`) with the pages from `tools/dashboard/`
    (Vite, React, TypeScript). The status rule is code: Kavita shows 23 sections, 11 settled, one ruling waiting in 7.2.
    Departures from the mockup, my calls: one column of chapter lists (an opened row was cramped in two), no search yet,
    the other pages "Not built", "Open" opens the row in place. Looked at on Kavita at desktop and 375px, light and dark;
    read against `DESIGN.md` by a fresh reviewer. How it works: `docs/dashboard.md`.
18. **On the built page (owner, 2026-12-11):** an opened row's findings start below the heading's hover band; the filter
    drops its grey baseline above a list (D675). 57 findings sat in no section: Kavita's settings pages share `/settings`, so
    the review couldn't place them by page; grilled into D676 (each control tagged with its page, placed by exact title,
    scope by page, old findings re-sorted by code), on `roadmap.md`, not built.
    Then "so hard to read" (the book reader's 14 left-out controls) and "when was the ruling made and was it final or
    outdated": D677, controls listed under their screen once, who answered and when after each ruling, a draft named as
    one, and the subtitle saying whether the app's code changed since the comparison (Kavita: unchanged, all committed).
19. Next: the owner's look at the built page; then the next page (Questions, so a ruling can be made from it, D371).
    Agent runs later (D666).
20. **What to build next, and ruling from the page (D705, 2026-12-13).** The owner picked the smallest set that lets a PM
    work in the browser with no Claude Code, then a try with one real PM on one real project before the rest ("Home +
    ruling"); a click is a draft and one Save commits ("Draft, then Save"); and the FSD's words come with it ("Include the
    words", against my recommendation of ruling only). Built the same day: Home (`/`), the answers as buttons on the truth
    map, Save (`/save`), and the write API through the CLI's own code (`docs/dashboard.md`). Found while building and
    fixed: a sentence given later to a committed keep counted as saved (`TruthMap.Who` now checks its line too); a group
    of controls shown as one (D677) is answered control by control, so each gets its own sentence; an answer just given
    stays under "Ruling needed" until saved. Departure: the "tell Claude" line (D693) is gone, its tests rewritten for
    the buttons. Next: the real PM's try.
21. **Three pages dropped (D707, 2026-12-13, owner: "questions and words to write page feels redundant when we have the
    truth map page", "yes, drop all three").** Questions, Words to write and the app map (items 6, 8, 13) won't be built.
    Their jobs on the truth map: the "Ruling needed" and "Words needed" filters, D705's buttons and review-and-save step,
    past rulings under each section (D677), a "changed since ruled" filter once per-ruling staleness is built; the section
    page's flow steps with code lines replace the app map. Sidebar: Home, FSD, Contents, Truth map, Tests, Releases;
    Settings at the bottom.
22. **Pages before the PM's try (D711, 2026-12-13, owner: "nah idw, i wanna develop first").** Reverses item 20's order:
    the other sidebar pages are built first, the try with one real PM on one real project after them, still owed.
    First built: the Tests page (D708), priorities suggested from each area's risks (D709), behaviours named from the
    app's own words and grouped by screen (D710); `docs/dashboard.md`. Next: Releases, Settings.
23. **Contents dropped (D712, 2026-12-13, owner "ok").** Item 12's Contents page won't be built: the truth map lists every
    section and Home has search. Its two extras move: a section's test area, coverage word and releases go on the section
    page (reached through the behaviours it links, D714), and search finds a screen and lands on its sections. Sidebar: Home, FSD, Truth map,
    Tests, Releases; Settings at the bottom.
24. **Tests reworked (D713, D714, 2026-12-13, owner: the Tests page "is just bad", "overwhelming").** Each behaviour's
    rules in three parts, tagged Access, Input check or Business rule by code (D713); `/tests` a short index, one page per
    area with behaviours as cards, a line from each truth-map section (D714). Tests don't move under the FSD: 22 of
    Kavita's 294 behaviours are linked to a section.
25. **Tests redesign drawn (D713, D714, D716; owner: "redesign it with UI UX in mind … use the front-end skills … run
    the check").** Three artboards with Kavita's real data on a new canvas, https://claude.ai/artifact/QEZGEsewKQc6r2ianoU9SS
    (the first canvas belongs to another Claude account): the Tests list, Want To Read's area page with 7.1 opened, and
    truth-map section 3.1 with test lines. Direction from DESIGN.md (UI UX Pro Max's earlier pick); frontend-design while
    building; impeccable after: detector (only the known padding false positive) and a fresh Sonnet critique from source,
    26/36. Fixed from it: the list without a select per row (priority set on the area page), no dead tabs, phone layouts,
    no counts in closed rows, the area page's own notice for the edge case, "To confirm" instead of an eyebrow, "Handled,
    not measured" as a tag, each rule's kind as a column, no repeated handled list or canned "no real risk" line, the
    unranked note said once. Kept against it: "A real problem" / "Fine as it is" (a gap means the app doesn't handle it, so
    "write a test" would be wrong). Owner: "yeah i think its pretty good". A short name per behaviour
    (the AI sentence wraps to three lines): D717, `tests words` writes one later with D715; until then the card clamps
    the sentence to two lines.
26. **The main page built (D730, 2026-12-14).** D712–D729 built from board B6-dd on Kavita's real data: the list with its
    counts, filter, search and folded app areas; a section in tabs with the Show dropdown; findings in DESIGN.md's box with
    answers named by outcome and "Change"; linked tickets, "Check for new comments" and "Post to KEY" (once, after Save,
    read back by a pull as `already`); areas with behaviours by screen and their three parts; Print the FSD; Settings with
    the theme. Home, the Tests table and the FSD page removed. Checked: `dotnet build`, page tests, targeted C# tests,
    a headless try (desktop, dark, 375px), `impeccable detect` (two hairlines named), a fresh review (29/36; faults fixed).
    Not built: "Leave it out of the FSD" (asked, D730 (1)). Not committed: waits on the owner's yes.
