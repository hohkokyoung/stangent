## Stopped: a conflict on `e88efa207b` (REL-8)

Building `release/bar5-2` for `uat`: cherry-picking `e88efa207b` "REL-8: bar 5, reword the README's title" clashed with work already on `uat`. Nothing is pushed; the branch waits in `.stangent/releases/release-bar5-2/worktree`.

- **`README.md`**, line 1 on the branch, line 1 in the commit: with work already on `uat`. The branch's lines were last changed by `bb1d62176d` "Hotfix REL-31: bar 5, the README's title on main" (REL-31).

**What each side does (by AI, each tied to a changed line):**

- On the branch: The branch's README title already reads "Sonarr (hotfixed on main)", from the REL-31 hotfix. (`README.md:1`)
- In the commit: REL-8 would change the README title to "Sonarr (dev's wording, REL-8)", replacing the hotfix wording. (`README.md:1`)

AI recommended: keep the branch's (the target's) version of each clash, because Both commits only reword README line 1; uat already has the hotfix title, so keeping it changes least and avoids overwriting a hotfix. (`README.md:1`). You decide.

**Your choice:**

- Take the ticket's version of each clash: `stangent release continue --take ticket --branch release/bar5-2`
- Keep the branch's (the target's) version of each clash: `stangent release continue --take target --branch release/bar5-2`
- Drop REL-8 from the release: `stangent release drop REL-8 --branch release/bar5-2`
- Fix the files by hand in .stangent/releases/release-bar5-2/worktree, then carry on: `stangent release continue --branch release/bar5-2`
- Rewrite REL-8's change onto `uat`'s code by AI on a scratch copy (paid, under the cap), checked by code; then accept it with `stangent release continue --rewrite --branch release/bar5-2`: `plugin/scripts/release-run.sh rewrite --branch release/bar5-2`
