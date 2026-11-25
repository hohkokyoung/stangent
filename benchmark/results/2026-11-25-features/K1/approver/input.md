You stand in for the developer who approves a feature's acceptance tests before anything is built (D426). A test writer
wrote them from the ticket below; code has already checked that each one fails today on its own assertion, for the
reason it names. What code can't tell, and what you judge, is whether these tests capture what the ticket asks for.

For each test, answer **keep** or **change**:

- **keep** when the test checks behaviour the ticket asks for, in a way that would pass once the feature is built as
  the ticket describes it.
- **change** when it checks something the ticket doesn't ask for, asks for less or more than the ticket, or pins a
  detail the ticket leaves open (an exact message, a name or format nobody asked for). Say plainly what should change,
  in one or two sentences a test writer can act on.

Under `missing`, list anything the ticket clearly asks for that no test shows (leave it empty when nothing is missing).
Judge from the ticket and the tests only: you have no tools, and nothing else is shown to you. Don't ask questions;
answer every test by its number, once. Return your answer as your structured output.

# The ticket: FEAT-9

## Summary

````text
support for Chinese language
````

## Description

````text
We use "第01卷" or "卷1" for volume and "第2话" for chapter or episode.
My suggest regex
`(?<Series>.*)第(?<Volume>\d+)[卷册]`,`(?<Series>.*)卷(?<Volume>\d+)`
````

# The acceptance tests

# Acceptance tests for FEAT-9 (written)

No unit or browser level here for this code.

## 1. integration: `API.Tests.Parser.ChineseParserTests.ParseVolume_ChineseVolumeMarkers`

- **Shows:** "We use "第01卷" or "卷1" for volume and "第2话" for chapter or episode."
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 14: `Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));`
- **Why this level:** Only API.Tests exists here; it calls the real Parser.ParseVolume with 第01卷, 第12册, 卷1 and 卷23.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 1 Actual: 0 ↑ (pos 0)"

## 2. integration: `API.Tests.Parser.ChineseParserTests.ParseSeries_ChineseVolumeMarkers`

- **Shows:** "We use "第01卷" or "卷1" for volume and "第2话" for chapter or episode."
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 22: `Assert.Equal(expected, API.Parser.Parser.ParseSeries(filename));`
- **Why this level:** The suggested regexes capture a Series group before the volume marker, and the real Parser.ParseSeries returns it.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 海贼王 Actual: ↑ (pos 0)"

## 3. integration: `API.Tests.Parser.ChineseParserTests.ParseChapter_ChineseChapterMarker`

- **Shows:** "We use "第01卷" or "卷1" for volume and "第2话" for chapter or episode."
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 30: `Assert.Equal(expected, API.Parser.Parser.ParseChapter(filename));`
- **Why this level:** The real Parser.ParseChapter is called with 第2话 and 第15话 in the same test project.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 2 Actual: 0 ↑ (pos 0)"


# Their code, as the test writer wrote it

````diff
diff --git a/API.Tests/Parser/ChineseParserTests.cs b/API.Tests/Parser/ChineseParserTests.cs
new file mode 100644
index 0000000..66b0c41
--- /dev/null
+++ b/API.Tests/Parser/ChineseParserTests.cs
@@ -0,0 +1,33 @@
+using Xunit;
+
+namespace API.Tests.Parser
+{
+    public class ChineseParserTests
+    {
+        [Theory]
+        [InlineData("海贼王 第01卷", "1")]
+        [InlineData("海贼王 第12册", "12")]
+        [InlineData("海贼王 卷1", "1")]
+        [InlineData("海贼王 卷23", "23")]
+        public void ParseVolume_ChineseVolumeMarkers(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));
+        }
+
+        [Theory]
+        [InlineData("海贼王 第01卷", "海贼王")]
+        [InlineData("海贼王 卷1", "海贼王")]
+        public void ParseSeries_ChineseVolumeMarkers(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseSeries(filename));
+        }
+
+        [Theory]
+        [InlineData("海贼王 第2话", "2")]
+        [InlineData("海贼王 第15话", "15")]
+        public void ParseChapter_ChineseChapterMarker(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseChapter(filename));
+        }
+    }
+}
````
