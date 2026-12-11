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
   no ticket page, the tracker is linked; agent runs later (D666).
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
   guesses (docs/spec.md). The mockup now says the PM picks; a suggestion by screen is DB.1 in `improvements.md`.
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
8. Next: the owner's comments; then settle the look into `DESIGN.md` for Stangent's own UI (D667).
