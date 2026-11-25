# D426 (5): features through the loop

| feature | tests (levels) | stand-in | slices | A | B | A tokens | B tokens | key on the parent |
|---|---|---|---|---|---|---|---|---|
| S2 FEAT-2 | 0 none (-) | - | 0 | not run | not run | - | - | compile-error |
| S3 FEAT-3 | 2 approved (unit) | 2 kept, 0 changed, 0 missing | 1 | green, key failed (wrong tests) | not run | 44130 | - | failed |
| S4 FEAT-4 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S5 FEAT-5 | 2 approved (unit) | 2 kept, 0 changed, 0 missing | 1 | green, key failed (wrong tests) | not run | 161207 | - | failed |
| S6 FEAT-6 | 2 approved (unit) | 1 kept, 1 changed, 1 missing | 1 | green, key passed | not run | 126468 | - | failed |
| S7 FEAT-7 | 9 approved (unit) | 4 kept, 0 changed, 3 missing | 1 | green, key compile-error (wrong tests) | not run | 94440 | - | compile-error |
| S8 FEAT-8 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| K1 FEAT-9 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S9 FEAT-10 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S10 FEAT-11 | 0 none (-) | - | 0 | not run | not run | - | - | failed |

| arm | ran | green | right by the key | wrong tests | fixer cost |
|---|---|---|---|---|---|
| A | 4 | 4 | 1 | 3 | $0.41 |
| B | 0 | 0 | 0 | 0 | $0.00 |

- **Bar 1 (D426 works):** failed: arm A right by the key on 1 of 10 features (bar: at least 6 of 10).
- **Bar 2 (slicing stays):** pending: no feature ran both arms.
- **Reported:** the stand-in changed 1 tests and named 4 missing; wrong tests A 3, B 0; right by the key but not green A 0, B 0 (counted as right, as plan.md defines it); features whose tests span more than one target (arm B's fixer can run only the first) 0. A key that fails on the parent by a compile error needs names the ticket may not give.
