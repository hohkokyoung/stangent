# D426 (5): features through the loop

| feature | tests (levels) | stand-in | slices | A | B | A tokens | B tokens | key on the parent |
|---|---|---|---|---|---|---|---|---|
| S2 FEAT-2 | 2 approved (unit) | 1 kept, 0 changed, 3 missing | 1 | green, key compile-error (wrong tests) | green, key compile-error (wrong tests) | 183421 | 136547 | compile-error |
| S3 FEAT-3 | 2 approved (unit) | 1 kept, 0 changed, 1 missing | 2 | green, key failed (wrong tests) | green, key failed (wrong tests) | 71044 | 45565 | failed |
| S4 FEAT-4 | 2 written (unit) | - | 0 | not run | not run | - | - | failed |
| S5 FEAT-5 | 1 approved (unit) | 1 kept, 0 changed, 0 missing | 1 | green, key failed (wrong tests) | green, key failed (wrong tests) | 136849 | 138224 | failed |
| S6 FEAT-6 | 1 approved (unit) | 1 kept, 0 changed, 0 missing | 1 | green, key passed | green, key passed | 150183 | 150389 | failed |
| S7 FEAT-7 | 0 none (-) | - | 0 | not run | not run | - | - | compile-error |
| S8 FEAT-8 | 1 approved (unit) | 1 kept, 0 changed, 0 missing | 1 | green, key passed | green, key passed | 72620 | 57768 | failed |
| K1 FEAT-9 | 0 none (-) | - | 0 | not run | not run | - | - | failed |
| S9 FEAT-10 | 1 approved (unit) | 1 kept, 0 changed, 0 missing | 1 | green, key passed | green, key passed | 218449 | 142853 | failed |
| S10 FEAT-11 | 4 written (unit) | - | 0 | not run | not run | - | - | failed |

| arm | ran | green | right by the key | wrong tests | fixer cost |
|---|---|---|---|---|---|
| A | 6 | 6 | 3 | 3 | $0.78 |
| B | 6 | 6 | 3 | 3 | $0.68 |

- **Bar 1 (D426 works):** failed: arm A right by the key on 3 of 10 features (bar: at least 6 of 10).
- **Bar 2 (slicing stays):** failed: A right on 3, B on 3; tokens A 832566, B 671346, over the 6 features both ran: the slicer's default becomes one slice per feature (D343).
- **Reported:** the stand-in changed 0 tests and named 4 missing; wrong tests A 3, B 3; right by the key but not green A 0, B 0 (counted as right, as plan.md defines it); features whose tests span more than one target (arm B's fixer can run only the first) 0. A key that fails on the parent by a compile error needs names the ticket may not give.
