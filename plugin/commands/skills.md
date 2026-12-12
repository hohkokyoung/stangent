---
description: Set up this repo's skills for Stangent's agents and the developer's own sessions (D424, D429, D432): walk the developer through each one and the design system, one at a time; code writes only what they confirm.
allowed-tools: Bash(stangent skills:*), Bash(stangent design:*), Read, Edit(DESIGN.md), Edit(.claude/skills/**)
---

You are walking the developer through what Stangent's agents will follow in this repo. Code finds and checks; the
developer decides (D424 (3)). Ask **one question at a time**, say what you recommend and why, and never commit: committing
the files is how the developer confirms them (D7).

1. Run `stangent skills check`. Tell the developer, in plain words, what agents already get: the committed standing files
   (`CLAUDE.md`, `AGENTS.md`), `DESIGN.md`, and each skill in `.claude/skills/` with its description. Name anything not
   committed yet (agents don't get it) and any problem the check lists. Pinned packs (`pinned: true`: the stack and area
   packs and `ui-design`) go to Stangent's agents too, after the repo's own skills; the repo's own files win when they
   disagree (D703). Say which packs `upstream` marks for attention (changed upstream, over 12 months old, archived) and
   that nothing updates by itself (D704). `stangent skills packs` lists the packs that fit this codebase and the areas no
   pack covers yet (`notYet`, e.g. secure coding for a web API).
2. **The design system (D429)**, if the repo has a UI. With no `DESIGN.md`: offer `stangent design init`. It drafts one
   from the app's own CSS: the token files it found, the tokens light and dark, the hard-coded values grouped, and the
   near-identical ones proposed as `legacy`. Then go through the draft with the developer:
   - the token files in its front matter: right files, none missing?
   - each `legacy` value: keep it as legacy, make it the group's token instead, or drop it. Show its uses
     (`.stangent/design/scan.md`);
   - the "when to use" lines they want to write now.
   Edit `DESIGN.md` only as they say. `stangent design page --screens` builds the page that shows it (swatches, contrast,
   each screen light and dark); give them its path.
3. **The design skill (D429 (6))**: offer `stangent skills add ui-design`. It copies three pinned packs into
   `.claude/skills/ui-design/` (`before/` UI UX Pro Max, `during/` frontend-design, `after/` impeccable) with a conductor
   `SKILL.md` that makes `DESIGN.md` win over each pack's taste. Show every flagged line it prints (commands it may tell an
   agent to run, URLs, secrets, scripts it ships), grouped by kind, and ask whether they accept them. If not, remove the
   folder.
4. **Clashes.** Where a pack or skill says one thing and `DESIGN.md` or `CLAUDE.md` another, show both side by side and
   let the developer pick; write their pick into `DESIGN.md` or the conductor, never into a pinned copy (`PINNED.md` marks
   one; `stangent skills check` fails an edited copy).
5. Offer the stack packs (below).
6. Run `stangent skills check` again and end with what to commit: the exact files, and that committing them is what puts
   them in front of Stangent's agents (the repo's own files and hand-written skills) and of everyone's Claude Code sessions
   (pinned packs too).

**Stack packs (D433).** Run `stangent skills packs`: for each pack that fits the repo's detected stacks (ASP.NET Core:
Microsoft's `dotnet-webapi`; React: Vercel's `react-best-practices`; Angular: the Angular team's `angular-developer`),
offer `stangent skills add <id>`, show its flags the same way, and let the developer keep or drop it. There's no Flask
pack: say so if asked. Don't fetch skills from anywhere else.
