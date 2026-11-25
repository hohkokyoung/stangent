Yes to all your proposed answers:
1. Yes. Add `public string Title { get; set; }` to MediaInfoModel, filled from the container's 'Movie name' tag. The tests will set it on LocalEpisode.MediaInfo and use AugmentQualityFromMediaInfo.
2. Yes. Parse the title with the same logic as filenames. The ticket's example gives WEB-DL, so the result is Source=Web with Confidence.MediaInfo and the resolution still comes from the video size. A title with no quality marker gives a resolution-only result, as today.
3. Both. One unit test on AugmentQualityFromMediaInfo for the source. One AggregateQuality test with real augmenters showing WEBDL-720p for the ticket's example.
