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

# The ticket: FEAT-8

## Summary

````text
Replace HTML Encoded values in release titles
````

## Description

````text

````

## Comments

### approver stand-in (benchmark/features, D471) (comment bench-q1)

````text
**Before acceptance tests can be written for FEAT-8, the test writer needs these answered.** The ticket doesn't say, so each question has a proposed answer.

1. Which HTML encoded values should be replaced in release titles: only named/numeric entities such as &amp;, &lt;, &gt;, &quot;, &#39; and &#x27;, or every entity WebUtility.HtmlDecode understands?
   - Proposed: Decode every entity WebUtility.HtmlDecode understands (e.g. 'Show &amp; Co' becomes 'Show & Co', 'It&#39;s' becomes 'It's').
   - About: “Replace HTML Encoded values in release titles”
2. Should decoding apply to titles of every indexer feed parsed by RssParser (torrent and usenet), or only to specific indexers?
   - Proposed: Apply to all releases parsed through RssParser.GetTitle, so ReleaseInfo.Title holds the decoded text.
   - About: “Replace HTML Encoded values in release titles”
3. How should a title that is double-encoded (e.g. '&amp;amp;') or contains a literal ampersand that is not an entity be handled?
   - Proposed: Decode once only: '&amp;amp;' becomes '&amp;', and a bare '&' or 'AT&T' stays unchanged.
   - About: “Replace HTML Encoded values in release titles”

Reply in a comment, one line per answer: `Answer 1: yes` takes the proposed answer, `Answer 1: <your answer>` gives your own, and `Answers: yes to all` takes every proposal. Any other reply is read as your answer in your own words.

````

### Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (comment bench-a1)

````text
Answer 1: Proposed answer is right. The title goes through WebUtility.HtmlDecode, so every entity it understands is decoded, named or numeric. 'Show &amp; Co' becomes 'Show & Co', 'It&#39;s' becomes 'It's'. There is no restricted list of entities.
Answer 2: Right. The change is in RssParser's default GetTitle, so it covers every indexer parsed through RssParser, torrent and usenet, and ReleaseInfo.Title holds the decoded text. The exception is a parser subclass that overrides GetTitle. Those would not get the decoding unless they call the base method. Not certain how many do.
Answer 3: Right, with a caveat. HtmlDecode runs once, so '&amp;amp;' becomes '&amp;'. A bare '&' or 'AT&T' stays unchanged. Be careful with strings like '&copy' that lack a semicolon: HtmlDecode may convert some of these. The developer did not handle these cases specially, so don't test them as intended behaviour.

````

# The acceptance tests

# Acceptance tests for FEAT-8 (written)

Written from the answers in the ticket's Jira comments bench-a1, by Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (D471).

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `ReleaseInfo.Title` (`src/NzbDrone.Core/Parser/Model/ReleaseInfo.cs:19`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.IndexerTests.RssParserHtmlTitleFixture.should_decode_named_html_entities_in_title`
- **V2** `ReleasePushController.ResolveIndexer` (`src/Sonarr.Api.V3/Indexers/ReleasePushController.cs:84`): reads `ReleaseInfo.Title`. **Answer:** not needed: Only reads the already-decoded ReleaseInfo.Title; the change is made at parse time.
- **V3** `ReleaseResourceMapper.ToModel` (`src/Sonarr.Api.V3/Indexers/ReleaseResource.cs:167`): reads `ReleaseInfo.Title`. **Answer:** not needed: Maps the already-decoded title; no change of its own.
- **V4** `ReleaseResourceMapper.ToResource` (`src/Sonarr.Api.V3/Indexers/ReleaseResource.cs:99`): reads `ReleaseInfo.Title`. **Answer:** not needed: Maps the already-decoded title; no change of its own.
- **V5** `ReleaseController.AddHistory` (`src/Sonarr.Api.V5/Release/ReleaseController.cs:283`): reads `ReleaseInfo.Title`. **Answer:** not needed: Reads the title after parsing; no change of its own.
- **V6** `ReleaseInfoResourceMapper.ToResource` (`src/Sonarr.Api.V5/Release/ReleaseInfoResource.cs:34`): reads `ReleaseInfo.Title`. **Answer:** not needed: Maps the already-decoded title; no change of its own.
- **V7** `ReleasePushController.ResolveIndexer` (`src/Sonarr.Api.V5/Release/ReleasePushController.cs:86`): reads `ReleaseInfo.Title`. **Answer:** not needed: Reads the title after parsing; no change of its own.
- **V8** `ReleasePushResourceMapper.ToModel` (`src/Sonarr.Api.V5/Release/ReleasePushResource.cs:34`): reads `ReleaseInfo.Title`. **Answer:** not needed: Maps the title; no change of its own.
- **V9** `BlocklistService.Block` (`src/NzbDrone.Core/Blocklisting/BlocklistService.cs:75`): reads `ReleaseInfo.Title`; leaves the app here: saves to the table `Blocklist`. **Answer:** not needed: Stores whatever title the parser gives; no change of its own.
- **V10** `BlocklistService.Blocklisted` (`src/NzbDrone.Core/Blocklisting/BlocklistService.cs:38`): reads `ReleaseInfo.Title`. **Answer:** not needed: Compares the title it is given; no change of its own.
- **V11** `DownloadDecisionMaker.EvaluateSpec` (`src/NzbDrone.Core/DecisionEngine/DownloadDecisionMaker.cs:199`): reads `ReleaseInfo.Title`. **Answer:** not needed: Only passes the release through the specs; no change of its own.
- **V12** `DownloadDecisionMaker.GetDecisions` (`src/NzbDrone.Core/DecisionEngine/DownloadDecisionMaker.cs:58`): reads `ReleaseInfo.Title`. **Answer:** not needed: Only passes the release through the specs; no change of its own.
- **V13** `AlreadyImportedSpecification.IsSatisfiedBy` (`src/NzbDrone.Core/DecisionEngine/Specifications/AlreadyImportedSpecification.cs:29`): reads `ReleaseInfo.Title`. **Answer:** not needed: Reads the already-decoded title; no change of its own.
- **V14** `BlocklistSpecification.IsSatisfiedBy` (`src/NzbDrone.Core/DecisionEngine/Specifications/BlocklistSpecification.cs:21`): reads `ReleaseInfo.Title`. **Answer:** not needed: Reads the already-decoded title; no change of its own.
- **V15** `FullSeasonSpecification.IsSatisfiedBy` (`src/NzbDrone.Core/DecisionEngine/Specifications/FullSeasonSpecification.cs:21`): reads `ReleaseInfo.Title`. **Answer:** not needed: Reads the already-decoded title; no change of its own.
- **V16** `Pneumatic.Download` (`src/NzbDrone.Core/Download/Clients/Pneumatic/Pneumatic.cs:38`): reads `ReleaseInfo.Title`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/Pneumatic/Pneumatic.cs:54`). **Answer:** not needed: Uses the title downstream of parsing; no change of its own.
- **V17** `DownloadHistoryService.Handle` (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:95`): reads `ReleaseInfo.Title`; leaves the app here: saves to the table `DownloadHistory`. **Answer:** not needed: Saves the title it is given; no change of its own.
- **V18** `PendingReleaseService.AddMany` (`src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs:102`): reads `ReleaseInfo.Title`; leaves the app here: saves to the table `PendingReleases`. **Answer:** not needed: Saves the title it is given; no change of its own.
- **V19** `PendingReleaseService.Insert` (`src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs:530`): reads `ReleaseInfo.Title`; leaves the app here: saves to the table `PendingReleases`. **Answer:** not needed: Saves the title it is given; no change of its own.
- **V20** `TorrentClientBase.DownloadFromWebUrl` (`src/NzbDrone.Core/Download/TorrentClientBase.cs:131`): reads `ReleaseInfo.Title`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/TorrentClientBase.cs:143`). **Answer:** not needed: Uses the title downstream of parsing; no change of its own.
- **V21** `UsenetClientBase.Download` (`src/NzbDrone.Core/Download/UsenetClientBase.cs:40`): reads `ReleaseInfo.Title`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/UsenetClientBase.cs:54`). **Answer:** not needed: Uses the title downstream of parsing; no change of its own.
- **V22** `HistoryService.Handle` (`src/NzbDrone.Core/History/HistoryService.cs:144`): reads `ReleaseInfo.Title`; leaves the app here: saves to the table `History`. **Answer:** not needed: Saves the title it is given; no change of its own.
- **V23** `BlocklistRepository.BlocklistedByTitle` (`src/NzbDrone.Core/Blocklisting/BlocklistRepository.cs:23`): `BlocklistService.Blocklisted` calls it with the value (through `IBlocklistRepository.BlocklistedByTitle`); leaves the app here: reads the table `Blocklist` (the value may be in the query). **Answer:** not needed: Queries by the title it is given; no change of its own.
- **V24** `BlocklistRepository.BlocklistedByTorrentInfoHash` (`src/NzbDrone.Core/Blocklisting/BlocklistRepository.cs:28`): `BlocklistService.Blocklisted` calls it with the value (through `IBlocklistRepository.BlocklistedByTorrentInfoHash`); leaves the app here: reads the table `Blocklist` (the value may be in the query). **Answer:** not needed: Queries by info hash, not the title.
- **V25** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:67`): `PendingReleaseService.IncludeRemoteEpisodes` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Looks up a series; not affected by title decoding.

## 1. unit: `NzbDrone.Core.Test.IndexerTests.RssParserHtmlTitleFixture.should_decode_named_html_entities_in_title`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/RssParserHtmlTitleFixture.cs` line 35: `ParseTitle(encoded).Should().Be(expected);`
- **Why this level:** RssParser.ParseResponse decides the title text; a unit test on the real parser shows it without any service.
- **Fails today with:** "Expected string to be "Show & Co S01E01 720p" with a length of 21, but "Show &#38; Co S01E01 720p" has a length of 25, differs near "#38" (index 6)."

## 2. unit: `NzbDrone.Core.Test.IndexerTests.RssParserHtmlTitleFixture.should_decode_numeric_html_entities_in_title`

- **Shows:** "Replace HTML Encoded values in release titles"
- **Where:** `src/NzbDrone.Core.Test/IndexerTests/RssParserHtmlTitleFixture.cs` line 42: `ParseTitle(encoded).Should().Be(expected);`
- **Why this level:** Numeric entities are the other form WebUtility.HtmlDecode handles, decided in the same parser.
- **Fails today with:** "Expected string to be "It's Show S01E01" with a length of 16, but "It&#39;s Show S01E01" has a length of 20, differs near "&#3" (index 2)."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/IndexerTests/RssParserHtmlTitleFixture.cs b/src/NzbDrone.Core.Test/IndexerTests/RssParserHtmlTitleFixture.cs
new file mode 100644
index 0000000..ebead3f
--- /dev/null
+++ b/src/NzbDrone.Core.Test/IndexerTests/RssParserHtmlTitleFixture.cs
@@ -0,0 +1,58 @@
+using System.Linq;
+using System.Text;
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Http;
+using NzbDrone.Core.Indexers;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.IndexerTests
+{
+    public class RssParserHtmlTitleFixture : CoreTest<RssParser>
+    {
+        private string ParseTitle(string title)
+        {
+            var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><rss version=\"2.0\"><channel><title>Indexer</title>" +
+                      "<item><title><![CDATA[" + title + "]]></title><guid>abc123</guid>" +
+                      "<link>http://my.indexer.com/getnzb/123.nzb</link>" +
+                      "<pubDate>Mon, 01 Jan 2024 10:00:00 +0000</pubDate></item></channel></rss>";
+
+            var httpRequest = new HttpRequest("http://my.indexer.com/api?q=test");
+            var httpResponse = new HttpResponse(httpRequest, new HttpHeader(), Encoding.UTF8.GetBytes(xml));
+
+            var result = Subject.ParseResponse(new IndexerResponse(new IndexerRequest(httpRequest), httpResponse));
+
+            result.Should().HaveCount(1);
+
+            return result.First().Title;
+        }
+
+        [TestCase("Show &amp; Co S01E01 720p", "Show & Co S01E01 720p")]
+        [TestCase("Show &lt;Name&gt; S01E01", "Show <Name> S01E01")]
+        [TestCase("Show &quot;Name&quot; S01E01", "Show \"Name\" S01E01")]
+        public void should_decode_named_html_entities_in_title(string encoded, string expected)
+        {
+            ParseTitle(encoded).Should().Be(expected);
+        }
+
+        [TestCase("It&#39;s Show S01E01", "It's Show S01E01")]
+        [TestCase("It&#x27;s Show S01E01", "It's Show S01E01")]
+        public void should_decode_numeric_html_entities_in_title(string encoded, string expected)
+        {
+            ParseTitle(encoded).Should().Be(expected);
+        }
+
+        [Test]
+        public void should_decode_only_once()
+        {
+            ParseTitle("Show &amp;amp; Co S01E01").Should().Be("Show &amp; Co S01E01");
+        }
+
+        [TestCase("Show & Co S01E01")]
+        [TestCase("AT&T Show S01E01")]
+        public void should_not_change_title_without_entities(string title)
+        {
+            ParseTitle(title).Should().Be(title);
+        }
+    }
+}
````
