The developer asked for these changes to the acceptance tests:
- No test shows this yet: A test that `KAOS *2024* [S01] ...` parses with Year 2024 (the ticket expects Year: 2024; no test asserts the year).
- No test shows this yet: A guard that existing formats still parse, e.g. a real `16x70`-style release still gives season 16 episode 70, and a plain `Show.Name.S01E01` title is unchanged, so the 1670 fix doesn't break normal parsing.
