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

- **V1** `Parser.MangaVolumeRegex` (`API/Parser/Parser.cs:71`): the data the starting point holds. **Answer:** test 1 `API.Tests.Parser.ChineseParserTests.ParseVolume_DiYuanJuan`
- **V2** `Parser.ParseVolume` (`API/Parser/Parser.cs:636`): reads `Parser.MangaVolumeRegex`. **Answer:** test 2 `API.Tests.Parser.ChineseParserTests.ParseVolume_JuanNumber`
- **V3** `Parser.FormatValue` (`API/Parser/Parser.cs:672`): `Parser.ParseVolume` calls it with the value. **Answer:** not needed: FormatValue only strips leading zeroes, which the 第01卷 case already covers through ParseVolume.
- **V4** `DefaultParser.Parse` (`API/Parser/DefaultParser.cs:28`): calls `Parser.ParseVolume`, and gets what it returns. **Answer:** not needed: DefaultParser.Parse only forwards what ParseVolume and ParseSeries return.
- **V5** `DefaultParser.ParseFromFallbackFolders` (`API/Parser/DefaultParser.cs:122`): calls `Parser.ParseVolume`, and gets what it returns. **Answer:** not needed: The fallback-folder path only forwards what ParseVolume returns.
- **V6** `ParseScannedFiles.ProcessFile` (`API/Services/Tasks/Scanner/ParseScannedFiles.cs:81`): calls `Parser.ParseVolume`, and gets what it returns. **Answer:** not needed: ProcessFile only forwards what ParseVolume returns.
- **V7** `Parser.AddChapterPart` (`API/Parser/Parser.cs:706`): `Parser.FormatValue` calls it with the value. **Answer:** not needed: AddChapterPart only applies when a Part group matches, and the Chinese patterns have none.
- **V8** `Parser.RemoveLeadingZeroes` (`API/Parser/Parser.cs:905`): `Parser.FormatValue` calls it with the value. **Answer:** test 1 `API.Tests.Parser.ChineseParserTests.ParseVolume_DiYuanJuan`
- **V9** `Parser.CleanTitle` (`API/Parser/Parser.cs:827`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: CleanTitle handles the series string and the ticket sets no rule for it.
- **V10** `Parser.HasSpecialMarker` (`API/Parser/Parser.cs:555`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: The special marker check isn't touched by the ticket.
- **V11** `Parser.IsCoverImage` (`API/Parser/Parser.cs:1001`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: The cover image check isn't touched by the ticket.
- **V12** `Parser.IsEpub` (`API/Parser/Parser.cs:1012`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: The epub check isn't touched by the ticket.
- **V13** `Parser.IsImage` (`API/Parser/Parser.cs:924`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: The image check isn't touched by the ticket.
- **V14** `Parser.IsPdf` (`API/Parser/Parser.cs:1017`): `DefaultParser.Parse` calls it with the value. **Answer:** not needed: The pdf check isn't touched by the ticket.
- **V15** `Parser.ParseChapter` (`API/Parser/Parser.cs:687`): `DefaultParser.Parse` calls it with the value. **Answer:** test 5 `API.Tests.Parser.ChineseParserTests.ParseChapter_Hua`

## 1. integration: `API.Tests.Parser.ChineseParserTests.ParseVolume_DiYuanJuan`

- **Shows:** "We use "第01卷" or "卷1" for volume and "第2话" for chapter or episode."
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 12: `Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));`
- **Why this level:** Parser is a pure function called directly by the existing test project; no lower level exists.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 1 Actual: 0 ↑ (pos 0)"

## 2. integration: `API.Tests.Parser.ChineseParserTests.ParseVolume_JuanNumber`

- **Shows:** "We use "第01卷" or "卷1" for volume and "第2话" for chapter or episode."
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 27: `Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));`
- **Why this level:** Same parser, the 卷1 form.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 12 Actual: 0 ↑ (pos 0)"

## 3. integration: `API.Tests.Parser.ChineseParserTests.ParseVolume_DiCe`

- **Shows:** "`(?<Series>.*)第(?<Volume>\d+)[卷册]`,`(?<Series>.*)卷(?<Volume>\d+)`"
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 19: `Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));`
- **Why this level:** The suggested regex also allows 册 in place of 卷.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 3 Actual: 0 ↑ (pos 0)"

## 4. integration: `API.Tests.Parser.ChineseParserTests.ParseSeries_Chinese`

- **Shows:** "`(?<Series>.*)第(?<Volume>\d+)[卷册]`,`(?<Series>.*)卷(?<Volume>\d+)`"
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 35: `Assert.Equal(expected, API.Parser.Parser.ParseSeries(filename));`
- **Why this level:** The Series group in the suggested regexes must give the series name.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 某系列 Actual: ↑ (pos 0)"

## 5. integration: `API.Tests.Parser.ChineseParserTests.ParseChapter_Hua`

- **Shows:** "We use "第01卷" or "卷1" for volume and "第2话" for chapter or episode."
- **Where:** `API.Tests/Parser/ChineseParserTests.cs` line 43: `Assert.Equal(expected, API.Parser.Parser.ParseChapter(filename));`
- **Why this level:** Chapter 第2话 is parsed by ParseChapter, again directly.
- **Fails today with:** "Assert.Equal() Failure ↓ (pos 0) Expected: 2 Actual: 0 ↑ (pos 0)"


# Their code, as the test writer wrote it

````diff
diff --git a/API.Tests/Parser/ChineseParserTests.cs b/API.Tests/Parser/ChineseParserTests.cs
new file mode 100644
index 0000000..1715ea1
--- /dev/null
+++ b/API.Tests/Parser/ChineseParserTests.cs
@@ -0,0 +1,46 @@
+using Xunit;
+
+namespace API.Tests.Parser
+{
+    public class ChineseParserTests
+    {
+        [Theory]
+        [InlineData("某系列第01卷", "1")]
+        [InlineData("某系列第12卷.cbz", "12")]
+        public void ParseVolume_DiYuanJuan(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));
+        }
+
+        [Theory]
+        [InlineData("某系列第3册", "3")]
+        public void ParseVolume_DiCe(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));
+        }
+
+        [Theory]
+        [InlineData("某系列卷1", "1")]
+        [InlineData("某系列卷12.cbz", "12")]
+        public void ParseVolume_JuanNumber(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseVolume(filename));
+        }
+
+        [Theory]
+        [InlineData("某系列第01卷", "某系列")]
+        [InlineData("某系列卷1", "某系列")]
+        public void ParseSeries_Chinese(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseSeries(filename));
+        }
+
+        [Theory]
+        [InlineData("某系列第2话", "2")]
+        [InlineData("某系列第02话", "2")]
+        public void ParseChapter_Hua(string filename, string expected)
+        {
+            Assert.Equal(expected, API.Parser.Parser.ParseChapter(filename));
+        }
+    }
+}
````
