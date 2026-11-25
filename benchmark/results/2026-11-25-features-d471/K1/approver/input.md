You stand in for the developer who approves a feature's acceptance tests before anything is built (D426). A test writer
wrote them from the ticket below; code has already checked that each one fails today on its own assertion, for the
reason it names. What code can't tell, and what you judge, is whether these tests capture what the ticket asks for.

For each test, answer **keep** or **change**:

- **keep** when the test checks behaviour the ticket asks for, in a way that would pass once the feature is built as
  the ticket describes it.
- **change** when it checks something the ticket doesn't ask for, asks for less or more than the ticket, or pins a
  detail the ticket leaves open (an exact message, a name or format nobody asked for). Say plainly what should change,
  in one or two sentences a test writer can act on, **in the `change` field** (`why` says why).

Under `missing`, list anything the ticket clearly asks for that no test shows (leave it empty when nothing is missing).

**Where the value goes (D458).** The tests come with a list of the places the code graph says the ticket's value
reaches, and the test writer's answer for each: the test that shows it, or why it's "not needed". Read the "not needed"
answers. A place the feature must also change for the ticket to work, waved off as not needed, is missing: list it under
`missing`, saying what should be shown there (example: the ticket says prices keep two decimals; a test shows the cart
total keeps them, but the place that writes the total onto the invoice is "not needed": list "a test that the invoice
total keeps two decimals"). A place that truly doesn't touch what the ticket asks for stays as it is.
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

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `Parser.MangaVolumeRegex` (`API/Parser/Parser.cs:71`): the data the starting point holds. **Answer:** test 1 `API.Tests.Parser.ChineseParserTests.ParseVolume_DiVolumeWithJuan`
- **V2** `Parser.ParseVolume` (`API/Parser/Parser.cs:636`): reads `Parser.MangaVolumeRegex`. **Answer:** test 2 `API.Tests.Parser.ChineseParserTests.ParseVolume_JuanPrefix`
- **V3** `Parser.FormatValue` (`API/Parser/Parser.cs:672`): `Parser.ParseVolume` calls it with the value. **Answer:** not needed: FormatValue only strips leading zeroes, which the 第01卷 volume test already covers.
- **V4** `DefaultParser.Parse` (`API/Parser/DefaultParser.cs:28`): calls `Parser.ParseVolume`, and gets what it returns. **Answer:** test 4 `API.Tests.Parser.ChineseParserTests.ParseSeries_DiVolume`
- **V5** `DefaultParser.ParseFromFallbackFolders` (`API/Parser/DefaultParser.cs:122`): calls `Parser.ParseVolume`, and gets what it returns. **Answer:** not needed: Fallback-folder parsing reuses ParseVolume, so the new regex is covered there.
- **V6** `ParseScannedFiles.ProcessFile` (`API/Services/Tasks/Scanner/ParseScannedFiles.cs:81`): calls `Parser.ParseVolume`, and gets what it returns. **Answer:** not needed: ProcessFile just calls ParseVolume and uses its result.
- **V7** `Parser.AddChapterPart` (`API/Parser/Parser.cs:706`): `Parser.FormatValue` calls it with the value. **Answer:** not needed: AddChapterPart only applies when a Part group exists, which these patterns don't have.
- **V8** `Parser.RemoveLeadingZeroes` (`API/Parser/Parser.cs:905`): `Parser.FormatValue` calls it with the value. **Answer:** not needed: RemoveLeadingZeroes is generic; 第01卷 giving 1 goes through it in the volume test.
- **V9** `Parser.CleanTitle` (`API/Parser/Parser.cs:827`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: CleanTitle is not changed by the new volume patterns.
- **V10** `Parser.HasSpecialMarker` (`API/Parser/Parser.cs:555`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: Special-marker detection is unrelated to Chinese volume patterns.
- **V11** `Parser.IsCoverImage` (`API/Parser/Parser.cs:1001`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: Cover image check is unrelated.
- **V12** `Parser.IsEpub` (`API/Parser/Parser.cs:1012`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: Epub check is unrelated.
- **V13** `Parser.IsImage` (`API/Parser/Parser.cs:924`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: Image extension check is unrelated.
- **V14** `Parser.IsPdf` (`API/Parser/Parser.cs:1017`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: Pdf check is unrelated.
- **V15** `Parser.ParseChapter` (`API/Parser/Parser.cs:687`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: The ticket's regexes cover only volumes; the 第2话 chapter form has no regex given, so I wrote no chapter test.

## 1. integration: `API.Tests.Parser.ChineseParserTests.ParseVolume_DiVolumeWithJuan`

- **Shows:** "We use "第01卷" or "卷1" for volume"
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 12: `Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));`
- **Why this level:** Parser.ParseVolume is a static function; the test calls the real parser, the lowest level this repo offers.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 12 Actual: 0 ↑ (pos 0)"

## 2. integration: `API.Tests.Parser.ChineseParserTests.ParseVolume_JuanPrefix`

- **Shows:** "We use "第01卷" or "卷1" for volume"
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 20: `Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));`
- **Why this level:** Shows the 卷N form on the real parser.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 1 Actual: 0 ↑ (pos 0)"

## 3. integration: `API.Tests.Parser.ChineseParserTests.ParseVolume_DiVolumeWithCe`

- **Shows:** "`(?<Series>.*)第(?<Volume>\d+)[卷册]`,`(?<Series>.*)卷(?<Volume>\d+)`"
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 26: `Assert.Equal("3", API.Parser.Parser.ParseVolume("海贼王第03册.zip"));`
- **Why this level:** Shows the 册 alternative in the suggested regex.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 3 Actual: 0 ↑ (pos 0)"

## 4. integration: `API.Tests.Parser.ChineseParserTests.ParseSeries_DiVolume`

- **Shows:** "`(?<Series>.*)第(?<Volume>\d+)[卷册]`,`(?<Series>.*)卷(?<Volume>\d+)`"
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 34: `Assert.Equal(expected, API.Parser.Parser.ParseSeries(filename));`
- **Why this level:** The Series group of the suggested regex must give the series name.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 海贼王 Actual: ↑ (pos 0)"

## 5. integration: `API.Tests.Parser.ChineseParserTests.ParseSeries_JuanPrefix`

- **Shows:** "`(?<Series>.*)第(?<Volume>\d+)[卷册]`,`(?<Series>.*)卷(?<Volume>\d+)`"
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 40: `Assert.Equal("海贼王", API.Parser.Parser.ParseSeries("海贼王卷1.zip"));`
- **Why this level:** The Series group of the 卷N regex must give the series name.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 海贼王 Actual: ↑ (pos 0)"


# Their code, as the test writer wrote it

````diff
diff --git a/API.Tests/Parser/ChineseParserTests.cs b/API.Tests/Parser/ChineseParserTests.cs
new file mode 100644
index 0000000..ec4e637
--- /dev/null
+++ b/API.Tests/Parser/ChineseParserTests.cs
@@ -0,0 +1,43 @@
+using Xunit;
+
+namespace API.Tests.Parser
+{
+    public class ChineseParserTests
+    {
+        [Theory]
+        [InlineData("海贼王第01卷.zip", "1")]
+        [InlineData("海贼王第12卷.zip", "12")]
+        public void ParseVolume_DiVolumeWithJuan(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));
+        }
+
+        [Theory]
+        [InlineData("海贼王卷1.zip", "1")]
+        [InlineData("海贼王卷12.zip", "12")]
+        public void ParseVolume_JuanPrefix(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));
+        }
+
+        [Fact]
+        public void ParseVolume_DiVolumeWithCe()
+        {
+            Assert.Equal("3", API.Parser.Parser.ParseVolume("海贼王第03册.zip"));
+        }
+
+        [Theory]
+        [InlineData("海贼王第01卷.zip", "海贼王")]
+        [InlineData("海贼王第03册.zip", "海贼王")]
+        public void ParseSeries_DiVolume(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseSeries(filename));
+        }
+
+        [Fact]
+        public void ParseSeries_JuanPrefix()
+        {
+            Assert.Equal("海贼王", API.Parser.Parser.ParseSeries("海贼王卷1.zip"));
+        }
+    }
+}
````
