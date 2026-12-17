# FSD sentences checked against the code: three trials on Kavita (D806)

Kavita's test FSD (ours, with planted mistakes), Sonnet 5.5 at medium effort, through `fsd-sentences-run.sh --trial`. Every answer was
checked against the code by the session that built the check, not by a fresh one.

| Trial | Lines | Calls | Cost | Per line | Right | Debatable | Wrong |
|---|---|---|---|---|---|---|---|
| 1 · one sentence per call | 10 | 10 | $0.61 | $0.061 | 10 | 0 | 0 |
| 2 · a section per call | 18 | 3 | $0.56 | $0.031 | 17 | 0 | 1 |
| 3 · a section per call, sharper instructions | 32 | 5 | $0.86 | $0.027 | 30 | 2 | 0 |

- **Wrong in 2:** "only … users with the Change Restriction role" answered *does*, its own note saying administrators can too. Right in 1 and 3.
- **Debatable in 3:** the current password (*different*, for an administrator resetting someone else's, on a page about one's own account);
  the reading list's Read button (*does*, its note saying the main button reads Continue).
- The FSD's rulings were wrong, or wrong in part, on three of the lines: the age restriction, the Account page, the current password.
- Trial 3 holds all 18 lines of trial 2 and sections 4.1 and 7.2, new to it.
