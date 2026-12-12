Yes to all your proposed answers:
1. Parse the title from the ffprobe JSON in RawStreamData (format.tags.title), so tests can set RawStreamData on today's model and call AugmentQualityFromMediaInfo.AugmentQuality.
2. Yes: the result carries QualitySource.Web, and the final quality for a 1280x720 file named '[HDTV-720p]' becomes WEBDL-720p.
3. Yes, unchanged: ResolutionOnly with no source.
