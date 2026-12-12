# D426 (5): features through the loop

| feature | tests (levels) | stand-in | slices | A | B | A tokens | B tokens | key on the parent |
|---|---|---|---|---|---|---|---|---|
| S2 FEAT-2 | 3 written (unit) | - | 0 | not run | not run | - | - | compile-error |
| S3 FEAT-3 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S4 FEAT-4 | 2 written (unit) | - | 0 | not run | not run | - | - | failed |
| S5 FEAT-5 | 2 written (unit) | - | 0 | not run | not run | - | - | failed |
| S6 FEAT-6 | 2 approved (unit) | 2 kept, 0 changed, 2 missing | 1 | check-failed, key compile-error | not run | 362987 | - | failed |
| S7 FEAT-7 | 6 approved (unit) | 4 kept, 0 changed, 2 missing | 1 | green, key compile-error (wrong tests) | not run | 96088 | - | compile-error |
| S8 FEAT-8 | 2 approved (unit) | 2 kept, 0 changed, 0 missing | 1 | green, key passed | not run | 163768 | - | failed |
| K1 FEAT-9 | 4 approved (integration) | 5 kept, 0 changed, 2 missing | 1 | green, key failed (wrong tests) | not run | 258781 | - | failed |
| S9 FEAT-10 | 2 approved (unit) | 1 kept, 1 changed, 0 missing | 1 | green, key passed | not run | 82966 | - | failed |
| S10 FEAT-11 | 0 none (-) | - | 0 | not run | not run | - | - | failed |

| arm | ran | green | right by the key | wrong tests | fixer cost |
|---|---|---|---|---|---|
| A | 5 | 4 | 2 | 2 | $0.88 |
| B | 0 | 0 | 0 | 0 | $0.00 |

- **Bar 1 (D426 works):** failed: arm A right by the key on 2 of 10 features (bar: at least 6 of 10).
- **Bar 2 (slicing stays):** pending: no feature ran both arms.
- **Reported:** the stand-in changed 1 tests and named 6 missing; wrong tests A 2, B 0; right by the key but not green A 0, B 0 (counted as right, as plan.md defines it); features whose tests span more than one target (arm B's fixer can run only the first) 0. A key that fails on the parent by a compile error needs names the ticket may not give.
