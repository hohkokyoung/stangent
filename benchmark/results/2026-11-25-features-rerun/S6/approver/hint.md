The developer asked for these changes to the acceptance tests:
- Test 1 (`NzbDrone.Core.Test.ParserTests.EpisodeRangeOfTotalParserFixture.should_treat_s1e1_8_of_8_as_full_season`): Keep the FullSeason true assertion and the season number check. Drop or loosen the SeriesTitle assertion if it is not essential. Do not assert anything about episode numbers.
- No test shows this yet: No negative test: a release like S1E1-4 of 8, where the range end differs from the total, should not be treated as a full season. The ticket says $3 must equal $4.
