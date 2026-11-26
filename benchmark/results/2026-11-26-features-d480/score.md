# D426 (5): features through the loop

| feature | tests (levels) | stand-in | slices | A | B | A tokens | B tokens | key on the parent |
|---|---|---|---|---|---|---|---|---|
| S2 FEAT-2 | 0 none (-) | - | 0 | not run | not run | - | - | compile-error |
| S3 FEAT-3 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S4 FEAT-4 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S5 FEAT-5 | 2 written (unit) | - | 0 | not run | not run | - | - | failed |
| S6 FEAT-6 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S7 FEAT-7 | 0 none (-) | - | 0 | not run | not run | - | - | compile-error |
| S8 FEAT-8 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| K1 FEAT-9 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S9 FEAT-10 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S10 FEAT-11 | 7 approved (unit) | 6 kept, 1 changed, 1 missing | 1 | check-failed, key failed | not run | 749973 | - | failed |

| arm | ran | green | right by the key | wrong tests | fixer cost | right with simulated answers (biased, D471) |
|---|---|---|---|---|---|---|
| A | 1 | 0 | 0 | 0 | $0.56 | 0 |
| B | 0 | 0 | 0 | 0 | $0.00 | 0 |

- **Bar 1 (D426 works):** failed: arm A right by the key on 0 of 10 features (bar: at least 6 of 10).
- **Bar 2 (slicing stays):** pending: no feature ran both arms.
- **Reported:** the stand-in changed 1 tests and named 1 missing; wrong tests A 0, B 0; right by the key but not green A 0, B 0 (counted as right, as plan.md defines it); features whose tests span more than one target (arm B's fixer can run only the first) 0. A key that fails on the parent by a compile error needs names the ticket may not give.
