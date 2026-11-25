# D465: with the ticket in the look's input, does the fixer keep the second place's fix?

**Bar: passed.** B 2 of 3 clean and green (A 1), tokens 161% of A's.

| side | runs | green | clean | symptom | unjudged | touches a fix file | tokens | cost |
|---|---|---|---|---|---|---|---|---|
| A · D435's run, before D458 | 3 | 3 | 1 | 2 | 0 | 3 | 164,311 | $0.17 |
| B · value path, second look with the ticket | 3 | 3 | 2 | 1 | 0 | 3 | 265,319 | $0.23 |

| bug | A | B |
|---|---|---|
| SONB-15 | fixed · symptom · 1/2 files · 39,639 tok | fixed · clean · 2/2 files · 60,993 tok |
| SONB-23 | fixed · clean · 1/2 files · 53,398 tok | fixed · clean · 1/2 files · 116,959 tok |
| SONB-24 | fixed · symptom · 1/3 files · 71,274 tok | fixed · symptom · 2/3 files · 87,367 tok |
