Simulated answers (D471: the answerer knew the developers' commit, biased toward the key), posted as a reply on the ticket:

Answer 1: Use a new string property MediaInfoModel.Title. Tests set Title directly on the model and call AugmentQuality. The video file reader fills it from ffprobe's format title tag. It isn't persisted with the stored media info (JSON-ignored), so tests shouldn't rely on RawStreamData.
Answer 2: Yes. If the trimmed title parses to a known source from the name, e.g. '720p WEB-DL' gives Web, the result has that source with Confidence.MediaInfo, and resolution still comes from the dimensions. If the title is null, blank or has no recognizable source, the source stays Unknown with default confidence, as today.
