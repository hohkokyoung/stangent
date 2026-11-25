The developer asked for these changes to the acceptance tests:
- No test shows this yet: No test shows the 'where the filename/title doesn't specify the quality' condition. For example, a filename that already states a source should not be overridden by the metadata, and the metadata should only fill the gap.
- No test shows this yet: No test covers metadata that has no source indication, or no title tag at all. The ticket implies the current behaviour should stay (unmarked media is still treated as HDTV/SDTV by resolution).
