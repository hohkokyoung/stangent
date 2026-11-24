The developer asked for these changes to the acceptance tests:
- No test shows this yet: No test covers the case where the metadata title has no source marker. In that case the source should stay Unknown, so the HDTV/SDTV fallback still applies.
- No test shows this yet: No test shows that the metadata title goes through the same parsing as filenames and titles. A second source, such as a BluRay or HDTV marker in the metadata, would show this.
- No test shows this yet: No test covers a file with no title tag or empty metadata. Detection should not fail or change the result in that case.
