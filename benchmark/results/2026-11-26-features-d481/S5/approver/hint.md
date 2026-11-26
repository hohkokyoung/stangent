The developer asked for these changes to the acceptance tests:
- No test shows this yet: A guard that a normal title with a closed year, e.g. 'Series Title (2024) S01E01 ...', still parses to the same series title (and year) as before.
- No test shows this yet: A guard that a title with no year parenthesis and slash-separated tags still parses unchanged.
