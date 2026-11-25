# D458: does "Where the value goes" make the fixer fix the second place?

**Bar: failed.** B 1 of 3 clean and green (A 1), tokens 113% of A's: the list alone doesn't make the fixer fix the second place on these bugs.

| side | runs | green | clean | symptom | unjudged | touches a fix file | tokens | cost |
|---|---|---|---|---|---|---|---|---|
| A · D435's run, before D458 | 3 | 3 | 1 | 2 | 0 | 3 | 164,311 | $0.17 |
| B · with the value path | 3 | 3 | 1 | 2 | 0 | 3 | 184,924 | $0.20 |

| bug | A | B |
|---|---|---|
| SONB-15 | fixed · symptom · 1/2 files · 39,639 tok | fixed · symptom · 1/2 files · 45,778 tok |
| SONB-23 | fixed · clean · 1/2 files · 53,398 tok | fixed · clean · 1/2 files · 75,287 tok |
| SONB-24 | fixed · symptom · 1/3 files · 71,274 tok | fixed · symptom · 1/3 files · 63,859 tok |
