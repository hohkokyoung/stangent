The developer asked for these changes to the acceptance tests:
- No test shows this yet: A test that a chapter or episode written as 第2话 (for example 海贼王第2话.zip) is parsed as chapter 2 by Parser.ParseChapter. The ticket names this form explicitly, and the 'not needed' answer for V15 skips it only because no regex was supplied.
- No test shows this yet: A test through DefaultParser.Parse (not just Parser.ParseVolume and ParseSeries) that a Chinese file such as 海贼王第01卷.zip gives Series 海贼王 and Volume 1. V4 points at a ParseSeries test, which doesn't exercise DefaultParser.Parse.
