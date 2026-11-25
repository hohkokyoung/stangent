# D463: with the look's retry covering its re-check, does the fixer fix the second place?

**Bar: failed.** B 1 of 3 clean and green (A 1), tokens 146% of A's: the second look with its retry still doesn't make the fixer fix the second place on these bugs.

| side | runs | green | clean | symptom | unjudged | touches a fix file | tokens | cost |
|---|---|---|---|---|---|---|---|---|
| A · D435's run, before D458 | 3 | 3 | 1 | 2 | 0 | 3 | 164,311 | $0.17 |
| B · value path, second look, D463's retry | 3 | 3 | 1 | 2 | 0 | 3 | 240,467 | $0.23 |

| bug | A | B |
|---|---|---|
| SONB-15 | fixed · symptom · 1/2 files · 39,639 tok | fixed · symptom · 1/2 files · 79,906 tok |
| SONB-23 | fixed · clean · 1/2 files · 53,398 tok | fixed · clean · 1/2 files · 95,009 tok |
| SONB-24 | fixed · symptom · 1/3 files · 71,274 tok | fixed · symptom · 1/3 files · 65,552 tok |
