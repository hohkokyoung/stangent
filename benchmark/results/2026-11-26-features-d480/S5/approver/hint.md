The developer asked for these changes to the acceptance tests:
- No test shows this yet: A guard that a normal release with the year in brackets, e.g. 'Show Name (2023) S01E01 1080p WEB-DL', and one with no year still parse the same series title as before.
- No test shows this yet: A test that the release is matched to the series (e.g. via ParsingService/series lookup), so it is no longer rejected as 'Unknown Series'. Parser-level tests only show the title string.
