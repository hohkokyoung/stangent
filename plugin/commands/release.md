---
description: Release chosen tickets from one branch to another (Phase 7b): the plan, the branch, the MR, the deploy's result, the tracker; the AI recommends at each choice, under a cost cap, and you decide.
argument-hint: "<KEY>... to <target> [from <source>] [cap <usd|none>]"
allowed-tools: Bash(stangent release:*), Bash(*release-run.sh:*), Read
---

Run a release with stangent (D611–D630; layer 5: D628, D629, D647). Code finds the commits, checks the tickets against each
other, cherry-picks, runs the suite, opens the MR and reads the deploy. The AI only recommends at a choice, writes the
words, and (if asked) rewrites a ticket's change, every time through the driver and checked by code. **You never pick for
the person, never run git yourself, never edit the release branch or its worktree, never merge, and never post to the
tracker without the person's yes to the exact list shown.** The person decides every choice.

`$ARGUMENTS`: ticket keys, `to <target>` (uat, main), optionally `from <source>` (default `dev`) and `cap <usd|none>`.

1. **The cap first (D126).** The AI steps cost money. Ask for the release's cap unless `$ARGUMENTS` gives one,
   `release.maxCost` is set in `stangent.yaml`, or `STANGENT_MAX_COST` is set. Say what it pays for: advice at each choice
   (at most $0.15 a call), the words for each ticket ($0.30 a ticket), a rewrite if one is asked for ($1 a try, one retry).
   `none` is a real answer: then no AI runs, no rewrite is offered, and the release check says "No AI ran". Use the cap as
   `--max-cost` on every command below.

2. **The plan (free).** `stangent release plan <KEYS> --source <source> --to <target> > plan.json`, then show
   `stangent release plan … --format md` as it is: each ticket's commits, what the target already has, the dependency
   findings (added or changed, ✅ or 🟡), migrations, what couldn't be placed, the blind spots.

3. **Each dependency finding needs the person's choice (D627).** With a cap, first run
   `${CLAUDE_PLUGIN_ROOT}/scripts/release-run.sh advise --plan plan.json --max-cost <cap>` and show each kept recommendation
   beside its finding as "AI recommends: <choice>, because <why> (<cites>)". A recommendation code dropped is said, and the
   choices are shown bare. Then ask the person, one finding at a time: add the left-out ticket (make the plan again with it),
   hold the ticket back (`--hold KEY=why`), release it without (`--without KEY=why`), or, only with a cap and for an "added"
   finding, have its change rewritten onto the target by AI (`--rewrite KEY=why`). Their words go in `why`.

4. **Build (free).** `stangent release build --plan plan.json --to <target> --max-cost <cap> [--hold …] [--without …]
   [--rewrite …] --format md`. It ends `built`, or stops:
   - **On a conflict:** show the summary as it is. With a cap, run `release-run.sh advise --max-cost <cap>` and show
     `stangent release show --format md` (what each side does and the recommendation, each checked by code). The person
     picks one of the choices shown: `release continue --take ticket`, `--take target`, `release drop <KEY>`, fix by hand in
     the worktree it names and `release continue`, or (with a cap) the rewrite.
   - **Before a ticket to rewrite, or the rewrite chosen at a conflict:** `release-run.sh rewrite --max-cost <cap>`, then
     `stangent release show --format md`: the rewrite's four checks (only its files, it builds, the full suite, its own
     tests). If it failed a check, it isn't offered: the person drops the ticket or picks another choice. If it passed, the
     person reads it beside the original (the commands the summary gives) and says accept (`release continue --rewrite`) or
     reject (`release drop <KEY> --why "…"`). Never accept for them.

   Repeat until `built`.

5. **The words (with a cap).** `release-run.sh explain --max-cost <cap>`: each ticket's before → after, every sentence tied
   to a changed line by code. Then show the release check (the record's `.md`, path in the build's result) as it is: the
   suite's result leads it. A failing suite stops nothing (D619): say so plainly and let the person decide.

6. **Open the MR, on the person's yes.** `stangent release open --format md`: it pushes only the `release/…` branch and
   opens or edits its one MR into the target, never merges. Give the MR's link.

7. **After the merge,** `stangent release status --format md` reads the deploy's result. Only on `passed`, show
   `stangent release tickets --branch <branch> --format md` and post with `--post` only on the person's yes to that exact list.

The record (`specs/releases/<target>/`) keeps every choice beside the AI's recommendation, what the AI spent, its words and
any rewrite. If a driver run stops on the cap (exit 5), say what was kept and that the same command resumes it.
