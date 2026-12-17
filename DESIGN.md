---
# Read by stangent (D429): this repo's own token files, and values new code may not use.
tokens:
  - design/tokens.css
legacy: []
---

# Stangent's design system

For every page Stangent draws for itself: first the dashboard (Phase 8), later anything else. Decided by the owner, round by
round, on the mockups of 2026-12-11 (D667, D668, D671), and checked with the three stages of the `ui-design` pack (UI UX
Pro Max, frontend-design, impeccable). The values live in [`design/tokens.css`](design/tokens.css); this page says when to
use them and why. The mockups: <https://claude.ai/artifact/LoahFBzKqGLioYMMTnMPW9>; the Tests pages reworked (D714):
<https://claude.ai/artifact/QEZGEsewKQc6r2ianoU9SS>.

This is not the design system of a project Stangent works on. Those keep their own `DESIGN.md`, pulled from their CSS
(`docs/design.md`).

## Who it's for

A PM and developers, at work, in daylight, with a task to finish. The PM rules on differences between the FSD and the app
and gets words written; developers follow tests and releases. So it is a work tool: calm, exact, familiar.
Nothing on a page is there to impress.

## The rules, and why

Each rule comes from something the owner rejected. The quote is the reason.

1. **Lead with the person's job; what Stangent found comes second.** A page opens on what waits for someone (a ruling,
   words to write, a priority to set), then the findings. *"from ur perspective, based on what the PM needs to do … is it
   good or overwhelming"*: nine equal cards for one decision was overwhelming.
2. **First glance, then open.** A line under the title says where things stand. A list is one line per item. Detail opens
   in place under a chevron; a separate page only when the person asks for it. *"easy to read, but also informative on
   first glance, but expandable if needed."*
3. **Few numbers.** At most one figure in a page's header, and usually none: put it in the subtitle as words ("11 of 23
   sections are settled"). A row shows one status word; counts appear only inside an opened row, in a sentence. *"too much
   numbers, so hard to read??"* One exception (D725): the main page's list of sections shows each section's count of
   things waiting on the PM, a plain number, small and bold (D783), nothing when settled or when the review said nothing (D766).
4. **A work tool, not a quiz.** Titles are nouns ("Test coverage", "Truth map"), never questions; no verdict words
   ("Mostly not."); no "Your job" boxes. Guidance is one plain line. *"feels like a quiz page, not professional or working
   env."*
5. **Status is a word.** Colour backs the word up, never replaces it: a tinted tag. Shape alone, a
   coloured bar alone, or struck-through text never carry meaning. *"reading list hard to read"*: the first mockup's tiny
   marks and struck text.
6. **One loud thing per page, or none.** Only what needs a person gets the accent: the current page, a primary button,
   "To confirm". Everything settled is plain text.
7. **None of the marks of a generated page** (frontend-design's list and impeccable's bans; the owner: *"feels AI"*):
   - no identical rounded cards as the page's structure, no soft grey shadow under every block, no one radius on
     everything;
   - no coloured border on one side of a card, row or notice;
   - no capsules (999px pills) for status: tags have small corners;
   - no ALL-CAPS labels, no eyebrow above a heading;
   - no "→" or "←" added to link text, no "A · B · C" strings of facts;
   - no big number with a small label as a page's hero;
   - no Inter; no emoji or text glyphs as icons;
   - monospace only for code (paths, branches, commits, routes), never as a "technical" costume.
8. **Decisions are fair.** When the PM chooses between the FSD and the app, both buttons look the same, sit in the order of
   the cards above them, and name what happens: "The FSD is right: change the app to 25", "The app is right: change the
   FSD to 10". Neither side is tinted as wrong.
9. **Plain words, the PM's words.** Sentence case. No decision numbers (D669), benchmark names or internal codes in the
   UI. One verb per action across pages: "Open" to go somewhere. One phrase per thing (D785): what waits "waits on you" and its
   status is "Needs your ruling"; an answer is recorded with "Record answer"; the FSD "doesn't mention" what it leaves out; code
   is "a part of the app", never "an area"; a date is "18 Nov 2026"; apostrophes are straight, as the FSD's own words come, and
   quotation marks curly.

## Tokens

All in [`design/tokens.css`](design/tokens.css): light in `:root`, dark in `[data-theme="dark"]` with the same names
(D672). A page uses only `var(--…)`; a colour or size written into a component is a bug.

| Group | Tokens | When |
|---|---|---|
| Text | `--ink`, `--ink-body`, `--ink-muted` | names and headings; body and values; notes, labels, and any text under 14px |
| Icons | `--ink-icon` | chevrons and icons only; 3.9:1 is too faint for text |
| Surfaces | `--surface`, `--canvas`, `--subtle` | content; the page behind it and quiet panels; hover and neutral tags |
| Lines | `--rule`, `--rule-soft`, `--control-border` | outer borders; lines between rows; outlines of controls (3:1) |
| Accent | `--accent`, `--accent-strong`, `--accent-soft`, `--accent-line`, `--on-accent` | primary action, links, current page, focus; link hover; current page and notices; a notice's border; text on an accent fill |
| Status | `--ok-*`, `--warn-*`, `--info-*`, `--low-*`, `--neutral-*` | see Status words |
| Type | `--font-sans` (IBM Plex Sans), `--font-mono` (IBM Plex Mono), `--text-*` | 13 / 14 / 15 / 16 / 18 / 28 px; 13px is the floor, but for a count beside a word: 12px, `--text-count` (D783) |
| Space | `--space-1` … `--space-10` | 4px steps; tight inside a group, generous between groups |
| Shape | `--radius-tag` 4, `--radius-control` 6, `--radius-container` 8 | radius follows the thing's role, not one value everywhere |
| Shadow | `--shadow-popover` | the only shadow: things that float over the page |

Every text colour pair is 6.5:1 or better, light and dark (checked 2026-12-11; the numbers are beside each token).

**Dark theme (D672).** The same roles, for developers who work in dark mode; the PM's daylight look stays the default.
Near-black surfaces (`--surface` #16181c on `--canvas` #0e1013), light text, a lighter blue accent (#7ab8ff) with
dark text on it (`--on-accent`), and each status pair turned round: a light word on a deep tint. The page sets
`data-theme` on `<html>` from the person's own choice, else from the system's colour scheme; there is one copy of each
dark value, no `prefers-color-scheme` block repeating it. Dark is for screens only (`@media screen`): paper is always
light, so a printed page or PDF looks the same whatever the screen's theme (D746).

## Status words

The same word means the same thing on every page.

The look follows what the word means, never a colour picked beside it (D808): `Status.tsx` holds the list, and a word not in it is neutral.

| Word | Tokens | Meaning |
|---|---|---|
| Needs your ruling, To confirm, To decide (an edge case, D774) | `--accent` on `--accent-soft` | waits on a person's decision |
| Words needed, FSD still to change (D760) | `--info-*` | decided, but the FSD doesn't say it yet |
| Differs, Not tested, None and Very low (test coverage), Needs a test, Tests to check, Tests need updating, Tests to be removed, Not handled (an edge case), Deploy failed | `--warn-*` | a real problem, or a gap someone has to close |
| Low, Partly tested, Read, not proven | `--low-*` | covered in part |
| Agreed, Tested, High, Passing, Settled, Done, Confirmed, Fine as it is | `--ok-*` | nothing left to do |
| Medium, Not measured, Not in the app, Taken out of the FSD, Ruled: …, Out of scope, Not a match, Not checked, Can't tell, Nothing to check (D809), In progress, In review, Not set, Not saved | `--neutral-*` | facts with no action from this person; "Not saved" (D705) waits only on Save, which the page's one primary button already offers |

## Components

What the mockups settled; the dashboard's code reuses one of each.

- **Sidebar.** Wordmark, a project switcher (the name with a small chevron and no frame, a ground only under the pointer; the plain name while there is one project), then the pages: Truth map, FSD (D733: the whole
  document to read and print, never a mark), with Settings at the bottom (D719: one main page holding the FSD's sections,
  rulings, tests and tickets; no Home D718, Releases D719, Contents D712; no Tests page D734: a part of the app opens from a
  section's Tests tab). The same on every page, same hrefs. The current page: `--accent` on `--accent-soft`.
  A count beside a page name is a plain number, 12px and bold, wherever it stands (D783; one weight for every count, D767): `--accent` when it needs action, `--ink-muted` otherwise.
- **Page margin (D789).** One for every page, set once on `.shell`: 40px at the sides on a desktop, 24px below 1024px, 16px on a phone. A page never sets its own.
- **Page header.** `h1` at 28px, then one subtitle line in `--ink-muted`: where things stand, in words.
- **Notice.** One line on `--accent-soft` with a 1px `--accent-line` border and an icon, for the one thing that
  waits ("Ruling needed in 7.2 …"), with "Open". Never a big coloured banner.
- **List.** One `--surface` container with a `--rule` border and `--radius-container`; rows split by `--rule-soft`, the first row
  with no top line (the container's border is the only line there). A row: name on the left, one status tag on the right,
  and under the name one `--ink-muted` line saying why it has that tag ("2 findings, both answered by Planter PM on 18 Nov
  2026", D680). Not a grid of cards, and lists stacked in one column: the owner tried the truth map's chapters two to a
  row and rejected it (D680).
- **Row that opens.** A chevron (`--ink-icon`) that turns 90° when open; `aria-expanded`; the detail indented under the
  name.
- **No loose lines (D787).** A grey line only splits things inside a box. Nothing on the page itself has one: space and a heading do it (the
  owner, on the line over Previous and Next: "lets remove these lines across"; D675 said so for tabs).
- **The list on a narrow screen (D788).** Below 1024px the Contents list is one slim bar, no box in it: an icon, "Contents", an arrow. It stays at
  the top of the screen and takes the section's name once its title has scrolled away. It opens the list over the page, the search in sight,
  at the section picked; lines are 44px for a finger. "Pages" on a phone has the same plain shape.
- **Tabs.** Text tabs; the current one has a 2px `--accent` underline. No baseline under the tabs (D675, owner: "the
  lines here feels redundant"; 2026-12-14: "and the grey horizontal lines"). Counts on tabs are fine ("Waiting 1"), in `--ink-muted`. Not pills in a grey track. A hovered tab takes a `--control-border`
  underline (no background, no box edges; owner: "i dont like these verical lines"), so it reads as clickable; the
  focus ring shows only for the keyboard. To narrow a tab, one "Show" dropdown at the tab bar's right
  (D785's drop-down, its menu on `--shadow-popover`), and a line under the bar saying how many it hides (D729); the list on the left has the same dropdown inside its search box, after a `--rule` line, its button saying only what is shown (D778);
  never a second row of chips under the tabs.
- **Buttons.** Three kinds only: primary (`--accent` fill, `--on-accent` text), secondary (`--surface` with `--control-border`),
  link (`--accent` text, no padding of its own). `--radius-control`, at least 44px for a primary action that stands alone, 40px for everything in one row (buttons, fields, drop-downs; D785), 36px in a table. D705: a finding's
  answers are secondary buttons of equal weight in the ruling strip (rule 8), "In my own words" a link after them; a
  sentence the answer needs opens in place under them, with "Record answer" as its primary. Save is the page's one primary.
- **Drop-down (D785).** One look: bold words and a small arrow, no frame (D798); a `--subtle` ground under the pointer and while open, when the arrow turns; its menu
  (`--shadow-popover`, 36px lines, the chosen one in `--accent`). Every one is `Select.tsx`, drawn by the page, never the browser's
  own list, which looks different in each browser (D786); arrows, Home, End, a letter, Enter and Escape work in it. "All" is the first
  choice, and a count in a menu counts things, as the tab's number does.
- **Quiet text (D785).** Every line that explains or adds is `.note`: 14px, 1.5, `--ink-muted`. A field's label is 14px, medium,
  `--ink`; the name a row starts with is bold.
- **Save bar (D705).** When answers aren't saved, one bar floats at the bottom of the truth map (`--surface`, `--rule`
  border, `--shadow-popover`, since it floats): how many in bold, then "Review and save" as the primary button. When the tests' answers wait too, their bar stands at the end of the Tests tab, never under it (D785).
- **Status (D808).** The word on a light tint of its own colour, 13px, medium, `--radius-tag` corners, no dot and no icon, one shape on every
  page. In a list the tags start at one place down the column, never pushed to the right edge. Replaces the dot and word of D724, D729 and D785 (the owner, 2026-12-17: "looks very ugly").
- **Finding (D681).** One closed box (`--surface`, `--rule` border, `--radius-container`, as every box is, D785): two sides, "The FSD says" and "The app
  does", each a label in `--ink-muted` over the words, split by a `--rule-soft` line; a side with nothing says so in
  `--ink-muted` ("Says nothing about this."). Its top line is its status: the tag and the kind in plain words in
  `--ink-muted` ("Differs  The FSD and the app say different things."). At the bottom, with no gap, the ruling in a strip on
  `--subtle` (on `--accent-soft` under an `--accent-line` while it waits). On a phone the sides stack, the FSD first. An
  opened row's findings are a numbered list: 1, 2, 3 in `--ink-muted` in the margin under the row's chevron, level with
  each box's top line. A line under answers says only what it adds: what each of two answers changes, once per box; never that an
  answer is a draft (the ruling line and the save bar say it). On Tests, a behaviour with nothing to open has no chevron.
- **One sentence's page (D809).** The sentence is the title, and nowhere repeated whole: a part is quoted only where it differs, and the parts that agree
  fold into one row. One Finding box with the answer, the code behind it folded (path in `--ink-muted`, the line in `--font-mono`), the ruling strip; then one
  Definition list: edge cases, tickets, tests, checked. A "Show" drop-down only above five things. In The text a sentence is a link that looks like text until pointed at.
- **What the FSD doesn't mention (D764).** One List per page, always open, titled "The app does these; the FSD doesn't mention them":
  one row per thing, its name in `--ink` and what it does in `--ink-body`, the same two answers at the row's right as two icon buttons of equal
  weight in `--ink-icon` (D769: a page with a plus, a bin; what each means is said on it on hover and
  keyboard focus, since the same words on every row were noise; no key or column titles above, D777), a sentence field opening under the row. However Stangent found it, it looks the same; nothing in it folds, and the "Show" filter narrows its rows as it does everything else (D790)
  (the owner: "why not everything just show like the bare bone … same idea but different design is confusing"; this replaces D736's
  "Show answers" toggle and D737's check and pencil icons). What waits on the PM has its status under the name and comes
  first; a row that only can be answered has none. Its page's address is said only when the list spans several.
- **Table (D708).** For a page whose rows compare the same few facts (the Tests page: Area · Coverage · Priority): one
  List container holding a `<table>` with column headers in `--ink-muted` at 13px, fixed columns so opening a row never
  moves them, rows split by `--rule-soft`. The name cell is the row's opening button (chevron, name, the why line); a
  status tag and a select sit in their own cells, never inside the button. The opened detail spans the row's width.
  Behaviours on Tests (D770) follow it as grid rows (Behaviour · Tests · Priority): a row opens only onto more than fits on it, never onto one sentence;
  a select that would say "same as the section" on every row is a flag icon until it has a value of its own. No boxes inside an opened row: hairlines.
  What opens under a row keeps the table's columns (D773), with each group's name at the side in `--ink` (D774), above its lines below 1440px (D791), the start of each
  sentence bold so the eye runs down the starts, and what waits on the PM first. The arrow's room is kept in every such table, arrows or not, and
  what a ruling means for a row's tests is a group of the same shape, always in sight (D776). The flag is the one way to rank anything in it.
- **Definition list.** Label in `--ink-muted` and value in `--ink-body`, two columns, for facts like Ruling, Changed, Code,
  Branch, Tickets.
- **Steps (a release's pipeline).** Small round icons on a hairline: done (check on `--ok-bg`), failed (cross on
  `--warn-bg`), current (filled ring in `--accent`), waiting (dashed ring). Not coloured bars.
- **Search dropdown.** Floats under the field with `--shadow-popover`; groups split by `--rule-soft`; each result on two
  lines (name, then what it is); the first highlighted on `--subtle`; a key hint at the bottom.
- **Focus.** Every interactive thing shows `outline: 2px solid var(--accent); outline-offset: 2px` on `:focus-visible`;
  a field's frame takes `--accent` on `:focus-within`. Never `outline: none` without a replacement.

## How a page is made

The three stages of the `ui-design` pack, in order (D429 (6), D667):

1. **Before:** UI UX Pro Max for direction. For Stangent it gave Minimalism & Swiss style and IBM Plex Sans; it also
   advised dark by default for developer tools, not taken for a PM in daylight.
2. **During:** frontend-design's plan, then build; its list of generated-page marks is rule 7.
3. **After:** impeccable (D728: on every option before the owner sees it, not only when asked) (it reads `PRODUCT.md` first and refuses without it, D692): `impeccable detect` on every page, and its critique by a separate reviewer with a fresh context
   (D61). For Stangent's own pages it runs when the owner asks (D695); impeccable's plugin still scans each edited file
   on its own. Real projects get it in their PR pipeline (D695).

Real data from a bench project, never invented; anything not built is labelled so on the page.

## How the dashboard uses these (D672)

- **One file, served as it is.** The build copies `design/tokens.css` beside the `stangent` assemblies, as it does the
  TypeScript and Python extractors, and `stangent dashboard` serves it at `/tokens.css`. Every page links it before its
  own styles. No second copy, no values pasted into component code; a test fails on a colour written anywhere else in the
  dashboard's files.
- **The theme switch** sits in Settings: System (the default), Light, Dark. The choice is kept in the browser.
- **Checked rendered.** `stangent design page` shows every token light and dark with its contrast; read rendered on
  2026-12-11 (75 tokens, no problems, the dark selector found). Each built page is then checked the way Stangent checks any
  app: `stangent design page --screens` with the dashboard as the app, every screen light and dark, plus a look at phone
  width (375px). The canvas mockups were checked by code and source review only; they use the light set.
