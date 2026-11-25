# D466 follow-up: does the second look leave the nine already-clean D345 fixes clean?

**Bar: passed.** B 9 clean and 9 green of 9 (A 9 and 9), tokens 128% of A's.

| side | runs | green | clean | symptom | unjudged | touches a fix file | tokens | cost |
|---|---|---|---|---|---|---|---|---|
| A · D435's run, before D458 | 9 | 9 | 9 | 0 | 0 | 9 | 572,221 | $0.61 |
| B · value path, second look with the ticket | 9 | 9 | 9 | 0 | 0 | 9 | 731,561 | $0.72 |

| bug | A | B |
|---|---|---|
| SONB-12 | fixed · clean · 1/1 files · 44,351 tok | fixed · clean · 1/1 files · 56,404 tok |
| SONB-13 | fixed · clean · 1/1 files · 67,121 tok | fixed · clean · 1/1 files · 73,129 tok |
| SONB-19 | fixed · clean · 1/1 files · 46,952 tok | fixed · clean · 1/1 files · 78,510 tok |
| SONB-20 | fixed · clean · 1/1 files · 41,530 tok | fixed · clean · 1/1 files · 56,659 tok |
| SONB-21 | fixed · clean · 1/2 files · 97,343 tok | fixed · clean · 1/2 files · 118,935 tok |
| SONB-22 | fixed · clean · 1/1 files · 88,223 tok | fixed · clean · 1/1 files · 126,956 tok |
| SONB-25 | fixed · clean · 1/2 files · 71,171 tok | fixed · clean · 1/2 files · 81,600 tok |
| SONB-26 | fixed · clean · 1/3 files · 47,929 tok | fixed · clean · 1/3 files · 52,345 tok |
| SONB-27 | fixed · clean · 1/1 files · 67,601 tok | fixed · clean · 1/1 files · 87,023 tok |
