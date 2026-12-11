# The dashboard (Phase 8)

The PM's and developers' pages, on their own machine (D664, D665): a small web server inside the `stangent` CLI and pages
in React (D673). Read only so far; one page built, the truth map (D674). How it looks is [`DESIGN.md`](../DESIGN.md);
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
off the machine, and no web page elsewhere, can reach it. Warnings (pages not built, no truth map) go to stderr. A port
already taken is exit 2, `port_in_use`.

## What it serves

| Address | What |
|---|---|
| `/api/docs` | the project's name (its folder's, "kavita" → "Kavita") and each FSD with a `specs/fsd/<doc>/truth-map.json` |
| `/api/truth-map/<doc>` | the truth map page's data (below), read from the file on every request; 404 for a doc the listing doesn't name |
| `/tokens.css` | `design/tokens.css` as it is, copied beside the assemblies by the build (D672) |
| `/assets/…`, anything else | the built pages; any page address gets `index.html` |

No new store and nothing written: the repo's files are the source (D12, D58). The server lives in
`src/Stangent.Dashboard/` (`DashboardServer`, `TruthMapPage`); the command in `src/Stangent.Cli/DashboardCommands.cs`.

## The truth map page

Built from `truth-map.json` (contract `truth-map` v3, written by `stangent fsd rulings-check`) by
`TruthMapPage.Build`; the page decides nothing (D18).

- **Rows.** One list per FSD chapter. A section is a row when it has findings of its own or no sections under it; a
  chapter's own findings are its row "The chapter as a whole". The code no section covers is a last list, "Not in any
  section", not counted among the sections.
- **A finding waits for a ruling** when its standing is `blank` and it isn't a keep owing words, or it is `flagged`,
  `not-found` or an `unconfirmed` match. A listed control (`onDemand`) nobody has ruled on doesn't wait: it is asked when a
  ticket reaches it (D414).
- **A section's one status:** a finding waiting → Ruling needed; else a keep with no sentence (`needsWords`, D417) →
  Words needed; else any finding → Settled; else Not checked.
- **The header:** "Kavita's FSD compared with the app's code at `f4abc65`. 11 of 23 sections are settled." One figure.
- **The notice:** the one section waiting ("Ruling needed in 7.2 Reading list details. The FSD and the app disagree."),
  with "Open", which opens that row in place; with several, it names how many and filters to them.
- **The filter:** All, Ruling needed, Words needed, Differs or not in the app (a conflict or a gap, ruled or not): the
  same words as the tags.
- **An opened row:** each finding with its kind (Differs, Not in the app, Not in the FSD, Not a match, Agreed), the FSD's
  sentence, what the app does ("In the app: …"), the new words a ruling gave, if any, and where it stands ("Ruled: the app
  is right", "Ruled: the FSD is right, the app changes", "Kept: words still to write", "Waiting for a ruling",
  "Confirmed"), worded as DESIGN.md rule 8 words the choices. Who answered and when follow each ruling, "(Planter PM, 18 Nov 2026)", from git; an answer not
  committed yet says "not committed yet, a draft". The waiting one comes first.
- **Controls the FSD doesn't mention:** the review writes each as one sentence in a fixed shape
  (`FsdReview.LeftOutNote`); `FsdReview.ReadLeftOutNote` reads it back, so the page shows the screen once and "“Next”
  button: Goes to the next chapter" per control. Findings that only list controls and stand the same way are shown as one
  group, every control kept (D677).
- **Out of date?** A ruling whose code or FSD sentence changed since shows "Look again: …" (flagged by
  `fsd rulings-check`). The subtitle also says whether the app's code changed after the compared commit (`git diff`,
  Stangent's own files left out); if it did, some rulings may be out of date until `stangent fsd rulings-check` runs. Routes and code names show in
  monospace.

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
`/api` and `/tokens.css` to `STANGENT_URL`, default `http://127.0.0.1:5199`). `STANGENT_DASHBOARD_DIR` makes the server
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
byte, no pages built, and the real command's envelope. Looked at on Kavita's real truth map, desktop and 375px, light and
dark (D674), and read against `DESIGN.md` by a fresh reviewer. Not yet: `stangent design page --screens` with the
dashboard as the app (D672).

## Not built yet

Every other page in the sidebar (Home, Contents, Questions, Words to write, App map, Tests, Releases, Settings), search,
the theme switch, ruling from the page (D12, D371), a project switcher, hosting beyond this machine (D665).
