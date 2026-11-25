# D461: does the second look after green make the fixer fix the second place?

**Bar: failed.** B 1 of 3 clean and green (A 1), tokens 135% of A's: the second look doesn't make the fixer fix the second place on these bugs.

| side | runs | green | clean | symptom | unjudged | touches a fix file | tokens | cost |
|---|---|---|---|---|---|---|---|---|
| A · D435's run, before D458 | 3 | 3 | 1 | 2 | 0 | 3 | 164,311 | $0.17 |
| B · with the value path and the second look | 3 | 3 | 1 | 2 | 0 | 3 | 221,654 | $0.24 |

| bug | A | B |
|---|---|---|
| SONB-15 | fixed · symptom · 1/2 files · 39,639 tok | fixed · symptom · 1/2 files · 60,954 tok |
| SONB-23 | fixed · clean · 1/2 files · 53,398 tok | fixed · clean · 1/2 files · 96,100 tok |
| SONB-24 | fixed · symptom · 1/3 files · 71,274 tok | fixed · symptom · 1/3 files · 64,600 tok |
