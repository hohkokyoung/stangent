# The design system and project skills (D424, D429–D432)

What Stangent's agents follow in a target repo, beyond the ticket and the code: the repo's own instructions and skills,
its design system, and allow-listed online packs. Code finds and checks; a developer confirms by committing (D7, D424 (3)).

## What agents get (D430)

The fixer and the feature test writer get, in their input, the repo's **committed** standing files (`CLAUDE.md`,
`.claude/CLAUDE.md`, `AGENTS.md`, each whole up to 16,000 characters) and a list of its committed skills
(`.claude/skills/<folder>/SKILL.md`, and `DESIGN.md` as "design system"), with "read each that fits before you edit". The
fixer may not edit any of them. Untracked or malformed ones are left out and `stangent skills check` names them. **Pinned
packs go in too (D703, reversing D435):** a skill folder with a `PINNED.md` anywhere in it (the stack and area packs, and
`ui-design`, whose stages are pinned) is listed after the repo's own skills, marked "(online pack)", with the order that
wins when two disagree: the repo's own files (`CLAUDE.md`, `AGENTS.md`, `DESIGN.md`), then its own skills, then the packs.
`skills check` gives each skill `agents` and `pinned`.

Not through Claude Code's own skill loader. Its init event (free to read: it comes before any model call) shows
`--disable-slash-commands` loads no skill, and dropping it hands a locked-down step Claude Code's own ~20 skills. A skill's
id is its folder name; a skill nested one folder deep isn't loaded on its own.

## The style check (D431)

A fix-loop check after `files`: the repo's linters on the edited files, failing only problems the fix added (`docs/fix.md`).
A file the fix moved or renamed has no base text, so its old problems count as added (not handled yet).
With a `DESIGN.md`, it also fails a **new use of a `legacy` value** (D429 (3)) in a style or script file; old uses stay.

## The design system (D429)

The target app's own, pulled from its CSS by code, never designed fresh.

| file | in git | what |
|---|---|---|
| `DESIGN.md` | yes | front matter code reads (`tokens`: the app's own central files; `legacy`: values new code may not use); body: rules and reasons for people and agents |
| the app's token files | yes | Sonarr `frontend/src/Styles/Themes/themes.css`, `Variables/variables.css`, `dimensions.ts`; never a second copy |
| `.stangent/design/` | no | `scan.json`, `scan.md`, `index.html`, `shots/` |

```bash
stangent design scan            # hard-coded colours and lengths, counts, file:line, near-identical colours grouped
stangent design init            # drafts DESIGN.md (never over an existing one); read, edit, commit
stangent design page --screens  # .stangent/design/index.html; --screens starts the app and screenshots each screen light and dark
```

**Tokens** are read from CSS custom properties (`:root` is light; a selector or media query naming `dark` is dark), SCSS
variables, and number or string members of a TS/JS object. References (`var(--x)`, `$x`) resolve in the same mode first;
a token set once as `var(--paper)` follows `--paper` into dark mode. Kinds by value, then name: colour, font, font-size,
spacing, radius, shadow, breakpoint, size, other.

**The scan** reads every tracked style file but the token files (`node_modules`, `dist`, `vendor`, `_output` skipped):
colour literals (hex, `rgb()`, `hsl()`, `oklch()`) and lengths (`px`, `rem`, `em`, zero left out). Colours closer than
0.02 in OKLab are one group, its most-used value proposed; the rest become `legacy` in the draft. Lengths group only when
equal, and "a token with this value" is a hint, not a match: Sonarr's `12px` equals `--toolbarSeparatorMargin` by chance.

**The page** shows each colour token light and dark with WCAG contrast against white and black, the type ramp, spacing
and radius scales, the other tokens, the hard-coded colours with legacy marked, and with `--screens` every screen the code
graph knows with a plain route (at most 40), light and dark. Screens come from the app started as Playwright proofs start
it (`tickets.app`); dark mode is the browser's colour scheme plus the token file's dark selector applied to `<html>`
(`[data-theme=dark]` an attribute, `.dark` a class). Sonarr: 469 tokens, 68 screenshots in 1 min 40 s, none failed.

## Skills and packs (D432)

```bash
stangent skills check           # what agents get; each skill's format; pinned copies unchanged; flagged lines
stangent skills packs           # the allow-list
stangent skills add ui-design   # the design skill, uncommitted; --update replaces the copies, keeps the conductor
```

**`.claude/skills/ui-design/`** (D429 (6), D430 (3)): a conductor `SKILL.md`, the only description Claude sees, and three
packs copied unchanged: `before/` UI UX Pro Max (MIT), `during/` Anthropic's frontend-design (Apache-2.0), `after/`
impeccable (Apache-2.0), each with its licence and a `PINNED.md` (repo, commit, hash). The conductor makes `DESIGN.md`
win over each pack's taste and maps the paths packs write for their own plugin (`${CLAUDE_PLUGIN_ROOT}/.claude/skills/ui-ux-pro-max/`
is `before/`). About 6 MB. Checked free: only `ui-design` loads; the packs inside don't trigger on their own.

**The allow-list** is code (`SkillPacks.AllowList`): each pack's repo, commit, path, licence and reason. Fetched once,
shallow, at that commit, into `.stangent/skills/cache/`; never at run time. **Flags**, for a person to read, never
judged by code: lines that run a command, fetch a URL (licence links aside) or name a secret (API keys, passwords, auth
tokens, `.env`; "design token" isn't one), and every script a pack ships.

**Stack packs (D433)**: the framework's own team where it publishes one. `stangent skills add <id>` copies one into
`.claude/skills/<id>/`, unchanged, pinned, flagged; `stangent skills packs` shows which fit the stacks detected from
tracked files (an ASP.NET Core project, React or Angular in a `package.json`, Flask in requirements).

| stack | pack | from | licence |
|---|---|---|---|
| ASP.NET Core | `dotnet-webapi` | Microsoft, `dotnet/skills` | MIT |
| React | `react-best-practices` | Vercel Engineering, `vercel-labs/agent-skills` | MIT (front matter) |
| Angular | `angular-developer` | the Angular team, `angular/skills` | MIT (front matter) |
| Flask | none | no official pack; the best community one is under the bar | |

**Area packs (D703, D704)**: offered where a .NET project's package references (or `Directory.Packages.props`, `Directory.Build.props`) show the
area, all from Microsoft's `dotnet/skills` (MIT, pinned `11b7f5f`, each one's own files changed within 12 months):

| area | detected from | pack |
|---|---|---|
| `efcore` | `Microsoft.EntityFrameworkCore*` | `optimizing-ef-core-queries` |
| `dotnet-ai` | `Microsoft.ML*`, `Microsoft.Extensions.AI*`, `Microsoft.SemanticKernel*`, `Microsoft.Agents.AI*`, `OllamaSharp*` | `technology-selection` |
| `dotnet-simd` | `System.Numerics.Tensors*`, `Microsoft.ML*` | `vectorization` |
| `dotnet-tests` | `Microsoft.NET.Test.Sdk` | `test-authoring` |

Not taken: `csharp-expert` (it routes to plugins to install). **Gaps, said rather than filled** (`skills packs`'
`notYet`, each with `fits`): secure coding for a web API, on an ASP.NET Core repo (no standards body publishes a pack;
Trail of Bits' are for reviewing, not writing); Flask.

**Reputable and current (D704).** A pack joins the allow-list on D433's order (the framework's own team, then a known
security firm or standards body, then a well-used repo; stars alone never), its own files changed within 12 months, and a
licence that allows copying, read per pack. `stangent skills check` (`upstream`, each pinned copy) and `skills packs`
(`upstream`, each allow-list pin) read GitHub's API, free, three calls a pin (`GITHUB_TOKEN`/`GH_TOKEN` sent when set,
never stored): `current`, `changed` (N upstream commits touched the pack's own files since the pin), `old` (no change in
12 months), `archived` (either one becomes `kept` with a `- kept: <why>` line in PINNED.md), or `unreachable` (nothing assumed; `ci main` says how many couldn't be read, and a token lifts GitHub's 60-calls-an-hour limit). A copy older than
the allow-list's pin says so. Nothing updates by itself: someone reads an upstream change and moves the pin in
`SkillPacks.AllowList`, then a developer runs `skills add <id> --update`, reads the flagged diff and commits. `ci main`
lists every pinned copy needing attention under "Went stale" in its saved-files PR.

**The pin's hash (D436)** is SHA-256 over each file's path and content, first 16 hex. A text file is read with CRLF as LF, so
git's line-ending normalisation (`* text=auto`) isn't an edit; a file with a NUL byte in its first 8000 bytes is binary
(git's rule) and read as raw bytes. An older pin's raw-bytes hash (D432) is still accepted; `skills add … --update` writes
the new one, and is the fix for an old pin on a copy git has already normalised.

**The confirm walk** is `/stangent:skills` in the developer's session: what agents get, the design system draft, the
design skill and its flags, clashes side by side; code writes only what the developer picks, and they commit.

**The D320 gate (D434, D435):** `benchmark/tickets/skills_test.sh` ran Sonarr's 12 D345 bugs with its full set against none: 9 clean of 12 on both sides, the set 21% dearer, no skill read. So pinned packs are for the developer's session: they stay out of the agents' input, listed as left out (built 2026-11-22). **D703 (2026-12-13) reversed this:** pinned packs go back to the agents, after the repo's own (above).

**Not built:** a Flask pack and a secure-coding pack (none meets the bar); learned-from-code skills (paid, with their own gate).

## Skills learned from the code (D439, D424 (4))

```bash
stangent skills learn                              # free: the folders and families waiting, and the command to run
plugin/scripts/skills-learn-run.sh --max-cost 2    # paid: learn → stangent-skill-learner → learn-check; then read, edit, commit
```

**First form, test-only until its gate passes.** `skills learn` reads the code graph at HEAD (refused if the graph is from
another commit) and lists the repo's main folders (by the first three path parts, biggest first, at most 40, the rest
counted) and, in each, its families: a type with 3 or more non-test types inheriting or implementing it, each with
`path:line`. `stangent-skill-learner` (Read, Grep, Glob, in a throwaway worktree of HEAD: no `.stangent/`, nothing
untracked) writes at most 8 skills, one per area, at most 5 rules each; every rule cites at least 2 distinct lines as
`path:line` with the line's text. `skills learn-check` reads each cited line at the prepared commit: the file must be in
it, the line must exist and hold the quote (whitespace aside, at least 12 characters); it says when the quote is a line or
two off. A rule with any failing citation is dropped, listed (D111). One retry; then the passing rules are written as
plain skills (`.claude/skills/<folder>/SKILL.md`, no `PINNED.md`, so agents get them, D437), never over an existing
folder, uncommitted: committing is the developer's confirmation (D430). The record is `.stangent/skills/learn/learned.json`.

**The gate (D439, replaced by D443's below; its learn phase stays the way to learn the set):** `skills_test.sh --set learned` learns once at the oldest bug's parent (no developer fix in its
history, no tickets in sight), keeps every rule that passes (no hand-picking), and runs A none against B the learned
skills only; `fix_score.py --test skills-learned` counts a B fix toward the gain only if that run read a learned skill.

## Checking a change against the rules (D442, D443)

```bash
stangent skills review --diff change.diff                                   # free: the rule files and added lines, and the command
plugin/scripts/skills-review-run.sh --diff change.diff --max-cost 0.3       # paid: review → stangent-skill-reviewer → review-check
```

**D443's gate passed (D445), so it's the fix loop's `standards` check (D446, `docs/fix.md`): after every code check passes,
the same reviewer and the same code check run on the fixer's change in its worktree, and a kept finding goes back to the
fixer naming the rule and `path:line`; a repo with no committed rule files skips it.** It also serves Phase 6's review
(D438; `pr review --max-cost`, D557; bar 3 met, D559), where findings go to a senior and never block. `skills review` takes a git unified diff (at most 60,000 characters, at least one added line) and the repo's committed rule
files: the standing files, every skill's `SKILL.md` (pinned packs included, since the reviewer writes no code) and
`DESIGN.md`, tracked only. `stangent-skill-reviewer` (Read, Grep, Glob, 20 turns, in a throwaway worktree of HEAD, so the
change must be committed) reports each added line that breaks a rule: the rule's words, `path:line` on the diff's new side,
that line's text, and why. `skills review-check` keeps a finding only if the rule is quoted word for word (whitespace,
backticks and asterisks aside, at least 20 characters) from one rule file and the line is one the diff adds and holds the
quoted code (at least 12 characters); it says when the code is on another added line. The rest are dropped and listed
(D111). One retry; no findings is a normal answer. The record is `.stangent/skills/review/findings.json`.

**The gate (D443):** `benchmark/standards/standards_test.py <skills clone> <tickets dir> plant items review judge score
--max-cost 4`, after `skills_test.sh ... learn --set learned --max-cost 2` (STANGENT pointed at a build with these
commands). A planter writes one break per learned rule (at most 15) as exact edits that code applies at the set commit;
the 17 saved green fixes (D435's and D441's side A) and the plants are reviewed one per call, shuffled under neutral ids;
one blind judge marks each kept finding true or false. Bar: caught at least 80% of the plants and at most 10% of the
findings on the saved fixes false.

