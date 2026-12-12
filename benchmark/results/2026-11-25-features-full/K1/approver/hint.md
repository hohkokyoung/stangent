The developer asked for these changes to the acceptance tests:
- No test shows this yet: A test that a Chinese-named file with no volume marker still returns the default volume (no false match from the new patterns), e.g. via an existing non-Chinese filename still parsing as before.
- No test shows this yet: A test through DefaultParser.Parse (or ProcessFile) that a full Chinese filename like 某系列第01卷.cbz yields series 某系列 and volume 1 together, since that is the path scanning actually uses; ParseVolume/ParseSeries alone don't show the scanner picks it up.
