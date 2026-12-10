# Release to uat: REL-9

✅ **Tests passed** on the release branch at `3429460aa9` (the full suite).

## Summary

| | |
|---|---|
| **Going out** | REL-9 (1 commit) |
| **Not going** | REL-7, held back: it needs REL-6, which wasn't asked for. Both stay on dev. |

## What to do next

1. **Read and merge this MR into `uat`.** It carries REL-9 only. Your pipeline deploys uat after the merge.
2. **After the deploy,** `stangent release status` reads its result. If it passed, `stangent release jira` shows the
   ticket updates and posts them on your yes.
3. **To ship REL-7 later,** release it together with REL-6: `stangent release plan REL-6 REL-7 --to uat`.

⚠ `uat` changed `README.md` after this branch was built. Who calls the changed code and which tests run it may be off
until the branch is rebuilt.

## What each ticket changes

### REL-9

**Before:** there was no helper for building a goodbye message.
**After:** a shared helper returns "goodbye " followed by the name. Nothing calls it yet.
(`src/NzbDrone.Common/Bar5Farewell.cs:5`, `:7`)

## Held back

### REL-7 (stays on dev)

- **Why:** it calls a helper that REL-6 adds. Without REL-6 it won't build.
- **Decided when the release was built:** held back, with the note "waits for REL-6". Settled; nothing to answer.
- **AI's other suggestion (not taken):** also release REL-6, so REL-7 could go. REL-6 is a 4-line helper that only adds
  `ShoutBar5`. (`src/NzbDrone.Common/Extensions/StringExtensions.cs:23`, `src/NzbDrone.Common/Bar5Greeter.cs:9`)

## Optional, not part of this release: uat → dev

dev is missing 2 fixes that are already on uat: REL-30, REL-31. They were made straight on uat, and this release doesn't
move them. Until dev gets them, a later ticket that touches the same lines will clash on its way to uat. To copy them
uat → dev: `stangent release back-merge --from uat --into dev` (a separate MR into dev).

## Details

<details><summary>Not reviewed by AI: no cost limit was set for the code review</summary>

The AI wrote only the before → after above. Nobody's AI read the change for risks.

</details>

<details><summary>Checked, nothing found: config and access changes</summary>

- No config file changes, and no changed line looks like an access rule.

</details>

<details><summary>What Stangent can't see (check these yourself if the change could touch them)</summary>

- Code reached by reflection or by a name in a string
- Configuration values and feature flags
- Data in the database
- Calls between services

</details>

<details><summary>How this release was built</summary>

- Cut from `main` at `bb1d62176d`; 1 commit cherry-picked from `dev`, each naming the commit it came from.
- AI: $0.04 of a $0.95 cap, for the before → after words.

</details>
