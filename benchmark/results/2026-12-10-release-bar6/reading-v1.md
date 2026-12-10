# Bar 6: the owner's read (Phase 7b, layer 6)

Five things Stangent wrote, in the order they happened, copied as written. Nothing is added but the one line above each saying where it comes from.

When you've read them, I'll ask three questions, one at a time: what is going out, what was held back and why, and what to do next.

---

## 1 · Release MR into uat: [PR #11](https://github.com/hohkokyoung/Sonarr/pull/11) (2026-12-09; GitHub shows it merged)

#### Release `release/bar3-uat-1` into `uat`

✅ **Tests:** Tests on `40bea858d4`: the full suite, passed in 0s.

Cut from `main` at `e9a50ae60e`; 2 commit(s) cherry-picked from `dev` with `-x` (D616). Built and tested locally by Stangent; nothing merged.

##### Tickets

- ✅ **REL-1**: 1 commit(s)
- ✅ **REL-2**: 1 commit(s)

##### Dependencies between tickets

No released ticket uses code a left-out one wrote.

##### Config and access

No config file changes, and no changed line looks like an access rule.

##### Services

- 🟡 **(the repo's root)** (``)

##### What the checks can't see

- Code reached by reflection or by a name in a string
- Configuration values and feature flags
- Data in the database (rows a left-out ticket's code or migration writes)
- Calls between services

No AI ran: the release's cost cap comes with the AI steps (layer 5).

##### Stangent review

**Nothing found worth checking (the change wasn't read by AI).**

###### What changed

Not explained: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).

###### What could break

No risk named: the change wasn't read by AI.

###### Tests

Added: none.

<details><summary>How this review was made</summary>

- ⚠ Unsure: no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` on the base makes it): which tests run the changed code is a guess from the code map
- No truth map: the repo has no PM rulings to compare against.
- Other open PRs not checked: only when posting to a PR (--pr N --post).
- Code map: nothing outside this change calls the changed code directly.
- Tests to run: not known. No test coverage is recorded and the code map links no test class to the changed code.
- Not ranked: no critical behaviours known (the PM ranks areas and flows with `stangent tests answer`).
- rules not checked by AI: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).
- Reviewed against `uat` at e9a50ae60e.

</details>

---

_Stangent points at risk; it never says whether the code is right and never blocks._

<!-- stangent-release: release/bar3-uat-1 -> uat -->


---

## 2 · Release MR into prod (`main`): [PR #15](https://github.com/hohkokyoung/Sonarr/pull/15) (2026-12-09; GitHub shows it open)

#### Release `release/bar3-main-sep` into `main`

✅ **Tests:** Tests on `3c593d5db1`: the full suite, passed in 0s.

Cut from `main` at `99e226f0c2`; 1 commit(s) cherry-picked from `release/bar3-uat-sep` with `-x` (D616). Built and tested locally by Stangent; nothing merged.

##### Against what was tested

Same changes as tested on `release/bar3-uat-sep`.

Tested release: `specs/releases/uat/2026-12-09-14.json`.

##### Tickets

- ✅ **REL-4**: 1 commit(s)

##### Config and access

No config file changes, and no changed line looks like an access rule.

##### On `main`, not on `release/bar3-uat-sep` (D621)

- `99e226f0c2` bar 3: does Actions start the stand-in deploy?

Bring them back into `release/bar3-uat-sep` with `stangent release back-merge --from main --into release/bar3-uat-sep`, its own branch and MR (D621).

##### Services

- 🟡 **(the repo's root)** (``)

##### What the checks can't see

- Code reached by reflection or by a name in a string
- Configuration values and feature flags
- Data in the database (rows a left-out ticket's code or migration writes)
- Calls between services

No AI ran: the release's cost cap comes with the AI steps (layer 5).

##### Stangent review

**Nothing found worth checking (the change wasn't read by AI).**

###### What changed

Not explained: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).

###### What could break

No risk named: the change wasn't read by AI.

###### Tests

Added: none.

<details><summary>How this review was made</summary>

- ⚠ Unsure: no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` on the base makes it): which tests run the changed code is a guess from the code map
- No truth map: the repo has no PM rulings to compare against.
- Other open PRs not checked: only when posting to a PR (--pr N --post).
- Code map: nothing outside this change calls the changed code directly.
- Tests to run: not known. No test coverage is recorded and the code map links no test class to the changed code. CI runs all of them, since no test could be tied to the change.
- Not ranked: no critical behaviours known (the PM ranks areas and flows with `stangent tests answer`).
- rules not checked by AI: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).
- Reviewed against `main` at 99e226f0c2.

</details>

---

_Stangent points at risk; it never says whether the code is right and never blocks._

<!-- stangent-release: release/bar3-main-sep -> main -->


---

## 3 · A record: `specs/releases/uat/2026-12-09-18.md` on the fork's `stangent/releases` branch (2026-12-09)

#### Release release/bar3-uat-fail into uat

<!-- Made by Stangent from the JSON beside it (contract release-record v1). -->

| | |
|---|---|
| Kind | release |
| Target | `uat` at `396c6d965f` |
| Source | `dev` at `3def666549` |
| Branch | `release/bar3-uat-fail`, `396c6d965f` → `e20755fb88` |
| MR | [!18](https://github.com/hohkokyoung/Sonarr/pull/18) |
| Tickets | REL-3 in; none out |
| Services | 🟡 (the repo's root) |
| Tests | passed |
| Built | 2026-12-09T02:50:51Z |
| Merged | 2026-12-09T02:51:09Z by hohkokyoung |
| Deploy | failed |

#### Release `release/bar3-uat-fail` into `uat`

✅ **Tests:** Tests on `e20755fb88`: the full suite, passed in 0s.

Cut from `uat` at `396c6d965f`; 1 commit(s) cherry-picked from `dev` with `-x` (D616). Built and tested locally by Stangent; nothing merged.

##### Tickets

- ✅ **REL-3**: 1 commit(s)

##### Dependencies between tickets

No released ticket uses code a left-out one wrote.

##### Config and access

No config file changes, and no changed line looks like an access rule.

##### On `uat`, not on `dev` (D621)

- `396c6d965f` Hotfix REL-30: bar 3 hotfix on uat (REL-30)

Bring them back into `dev` with `stangent release back-merge --from uat --into dev`, its own branch and MR (D621).

##### Services

- 🟡 **(the repo's root)** (``)

##### What the checks can't see

- Code reached by reflection or by a name in a string
- Configuration values and feature flags
- Data in the database (rows a left-out ticket's code or migration writes)
- Calls between services

No AI ran: the release's cost cap comes with the AI steps (layer 5).

##### Stangent review

**Nothing found worth checking (the change wasn't read by AI).**

###### What changed

Not explained: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).

###### What could break

No risk named: the change wasn't read by AI.

###### Tests

Added: none.

<details><summary>How this review was made</summary>

- ⚠ Unsure: no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` on the base makes it): which tests run the changed code is a guess from the code map
- No truth map: the repo has no PM rulings to compare against.
- Other open PRs not checked: only when posting to a PR (--pr N --post).
- Code map: nothing outside this change calls the changed code directly.
- Tests to run: not known. No test coverage is recorded and the code map links no test class to the changed code. CI runs all of them, since no test could be tied to the change.
- Not ranked: no critical behaviours known (the PM ranks areas and flows with `stangent tests answer`).
- rules not checked by AI: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).
- Reviewed against `uat` at 396c6d965f.

</details>

---

_Stangent points at risk; it never says whether the code is right and never blocks._

---

## 4 · A record, with a recommendation: the record `release build` wrote, `2026-12-10-local.md` (built 2026-12-09 18:29 UTC; not pushed)

#### Release release/bar5-1 into uat

<!-- Made by Stangent from the JSON beside it (contract release-record v1). -->

| | |
|---|---|
| Kind | release |
| Target | `uat` at `193b57d79f` |
| Source | `dev` at `c2d9108105` |
| Branch | `release/bar5-1`, `bb1d62176d` → `3429460aa9` |
| MR | not opened yet |
| Tickets | REL-9 in; REL-7 out |
| Services | 🟡 (the repo's root) |
| Tests | passed |
| Built | 2026-12-09T18:29:25Z |
| Merged | not yet |
| Deploy | unknown |

#### Release `release/bar5-1` into `uat`

✅ **Tests:** Tests on `3429460aa9`: the full suite, passed in 0s.

Cut from `main` at `bb1d62176d`; 1 commit(s) cherry-picked from `dev` with `-x` (D616). Built and tested locally by Stangent; nothing merged.

##### Tickets

- ✅ **REL-9**: 1 commit(s)
- ⏸ **REL-7** is left out: held back: bar 5: waits for REL-6

##### What each ticket changes (by AI, every sentence tied to a changed line)

###### REL-9

- Before: There was no helper for building a goodbye message. After: A new shared helper returns "goodbye " followed by the given name. Nothing in the diff calls it yet. (`src/NzbDrone.Common/Bar5Farewell.cs:5`, `src/NzbDrone.Common/Bar5Farewell.cs:7`)

##### Dependencies between tickets

- **REL-7 needs REL-6** (added): held back, because bar 5: waits for REL-6. AI recommended: add REL-6 to the release, because REL-6 is a tiny four-line helper that only adds ShoutBar5; REL-7 calls it and won't build without it, so adding it ships little. (`src/NzbDrone.Common/Extensions/StringExtensions.cs:23`, `src/NzbDrone.Common/Extensions/StringExtensions.cs:25`, `src/NzbDrone.Common/Bar5Greeter.cs:9`).

##### Config and access

No config file changes, and no changed line looks like an access rule.

##### On `uat`, not on `dev` (D621)

- `396c6d965f` Hotfix REL-30: bar 3 hotfix on uat (REL-30)
- `193b57d79f` Hotfix REL-31: bar 5, the README's title on uat (REL-31)

Bring them back into `dev` with `stangent release back-merge --from uat --into dev`, its own branch and MR (D621).

##### Services

- 🟡 **(the repo's root)** (``)

##### What the checks can't see

- Code reached by reflection or by a name in a string
- Configuration values and feature flags
- Data in the database (rows a left-out ticket's code or migration writes)
- Calls between services

AI steps under a cap of $0.95: $0.04 spent.

##### Stangent review

**Nothing found worth checking (the change wasn't read by AI).**

⚠ `uat` changed `README.md` since this PR started, so **Where it runs**, **What could break** and **Tests** may be off: rebase and the review reruns.

###### What changed

Not explained: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).

###### What could break

No risk named: the change wasn't read by AI.

###### Tests

Added: none.

<details><summary>How this review was made</summary>

- ⚠ Unsure: `uat` changed `README.md` since this PR started (the code map and the app's flows are of `uat` at 193b57d79f): who calls the changed code and which tests run it and where it runs may be off until the PR is rebased; rebase and the review reruns
- ⚠ Unsure: no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` on the base makes it): which tests run the changed code is a guess from the code map
- No truth map: the repo has no PM rulings to compare against.
- Other open PRs not checked: only when posting to a PR (--pr N --post).
- Code map: nothing outside this change calls the changed code directly.
- Tests to run: not known. No test coverage is recorded and the code map links no test class to the changed code. CI runs all of them, since no test could be tied to the change.
- Not ranked: no critical behaviours known (the PM ranks areas and flows with `stangent tests answer`).
- rules not checked by AI: the free review: no AI step (CI with no Claude login, `--free`, or a re-review after a merge).
- Reviewed against `uat` at 193b57d79f.

</details>

---

_Stangent points at risk; it never says whether the code is right and never blocks._

---

## 5 · A conflict summary, with a recommendation: what `release build` printed when it stopped (2026-12-09 18:31 UTC)

##### Stopped: a conflict on `e88efa207b` (REL-8)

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
