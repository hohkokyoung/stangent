The developer asked for these changes to the acceptance tests:
- No test shows this yet: Guard: an ordinary dotted release such as `Show.Name.S01E02.720p.WEB-DL-GRP` still parses to the same title, season and episode.
- No test shows this yet: Guard: a real `16x70`-style episode form (e.g. `Show Name 16x70`) still parses as season 16, episode 70, so the 1670 fix doesn't break it.
- No test shows this yet: Guard: an existing title with a year in parentheses and an SxxExx tag (e.g. `Show Name (2020) S01E02`) still keeps its title and year.
- No test shows this yet: A test for a bracketed season pack `[S01]` with no year or asterisks (ticket case 2 lists `[S01]`). Test 7 only covers it together with `*2024*`.
