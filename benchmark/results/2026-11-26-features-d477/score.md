# D426 (5): features through the loop

| feature | tests (levels) | stand-in | slices | A | B | A tokens | B tokens | key on the parent |
|---|---|---|---|---|---|---|---|---|
| S2 FEAT-2 | 0 none (-) | - | 0 | not run | not run | - | - | compile-error |
| S3 FEAT-3 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S4 FEAT-4 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S5 FEAT-5 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S6 FEAT-6 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S7 FEAT-7 (answers: simulated, biased) | 8 approved (unit) | 5 kept, 0 changed, 4 missing | 1 | green, key compile-error; names adapted: passed (wrong tests) | not run | 158388 | - | compile-error |
| S8 FEAT-8 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| K1 FEAT-9 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S9 FEAT-10 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S10 FEAT-11 | 0 none (-) | - | 0 | not run | not run | - | - | failed |

| arm | ran | green | right by the key | wrong tests | fixer cost | right with simulated answers (biased, D471) |
|---|---|---|---|---|---|---|
| A | 1 | 1 | 0 | 1 | $0.18 | 0 |
| B | 0 | 0 | 0 | 0 | $0.00 | 0 |

**Names adapted (D479):** a key that failed only to compile was run again with its names changed to the arm's, code checking that no literal, test case or assertion changed. Right with names adapted: S7 (counted apart, no bar).

**Answers simulated (D471):** S7. Their tests were written from answers by a stand-in who saw the developers' commit, so a right result there is biased toward the key: "right by the key" and the bars leave them out. Right by the key, arm A: 0 of 10 unbiased; 0 of 10 with simulated answers.

- **Bar 1 (D426 works):** failed: arm A right by the key on 0 of 10 features (bar: at least 6 of 10); with simulated answers 0 of 10 (biased toward the key, no bar).
- **Bar 2 (slicing stays):** pending: no feature ran both arms.
- **Reported:** the stand-in changed 0 tests and named 4 missing; wrong tests A 1, B 0; right by the key but not green A 0, B 0 (counted as right, as plan.md defines it); features whose tests span more than one target (arm B's fixer can run only the first) 0. A key that fails on the parent by a compile error needs names the ticket may not give.
