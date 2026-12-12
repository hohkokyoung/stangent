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

# The ticket: FEAT-10

## Summary

````text
WEB Release with EAC3 Audio Not Parsed Correctly
````

## Description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

`Trying.S01.AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW` is parsed as HDTV instead of WEB-DL

```json
{
  "releaseTitle": "Trying.S01.AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW",
  "seriesTitle": "Trying",
  "seriesTitleInfo": {
    "title": "Trying",
    "titleWithoutYear": "Trying",
    "year": 0
  },
  "quality": {
    "quality": {
      "id": 16,
      "name": "HDTV-2160p",
      "source": "television",
      "resolution": 2160
    },
    "revision": {
      "version": 1,
      "real": 0,
      "isRepack": false
    }
  },
  "seasonNumber": 1,
  "episodeNumbers": [],
  "absoluteEpisodeNumbers": [],
  "specialAbsoluteEpisodeNumbers": [],
  "languages": [
    {
      "id": 2,
      "name": "French"
    }
  ],
  "fullSeason": true,
  "isPartialSeason": false,
  "isMultiSeason": false,
  "isSeasonExtra": false,
  "isSplitEpisode": false,
  "isMiniSeries": false,
  "special": false,
  "releaseGroup": "FW",
  "releaseHash": "",
  "seasonPart": 0,
  "releaseTokens": ".AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW",
  "isDaily": false,
  "isAbsoluteNumbering": false,
  "isPossibleSpecialEpisode": false,
  "isPossibleSceneSeasonSpecial": false,
  "releaseType": "seasonPack"
}
```

### Expected Behavior

Should be parsed as WEB-DL.

### Steps To Reproduce

1. On current v5-develop
2. Run sonarr with config
```xml
 <Config> 
        <LogLevel>trace</LogLevel> 
        <EnableSsl>False</EnableSsl> 
        <Port>8989</Port> 
        <BindAddress>0.0.0.0</BindAddress> # needed for running this into docker with port-forward, skip otherwise.
        <ApiKey>00000000000000000000000000000000</ApiKey> 
        <AuthenticationMethod>None</AuthenticationMethod> 
        <AuthenticationRequired>DisabledForLocalAddresses</AuthenticationRequired> 
        <LaunchBrowser>False</LaunchBrowser> 
 </Config>
```

3. Run
```sh
curl -s -H "X-Api-Key: 00000000000000000000000000000000" --get \
--data-urlencode "title=Trying.S01.AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW" \
"http://localhost:8989/api/v3/parse" | jq --exit-status '.parsedEpisodeInfo.quality.quality.name == "WEBDL-2160p"'
# exit of 0 means success, 1 means failure
```

### Environment

```markdown
- OS: Archlinux
- Sonarr: 10.0.0.17179 # from `/api/v3/system/status | jq .version` (== commit b84a621e991747360b63e074d06fc7d8b534ef63)
- Docker Install: Yes, with custom image build see below
- Using Reverse Proxy: No
- Browser: None
- Database: 3.45.1-1ubuntu2.7 (libsqlite3-0 version)
```

### What branch are you running?

Develop

### Trace Logs

2026-08-31 11:37:19.5|Trace|Http|Req: 9 [GET] /api/v3/parse?title=Trying.S01.MULTi.2160p.DV.HDR.WEB.DDP.5.1.Atmos.H265 (from 192.168.72.191 curl/8.21.0)
2026-08-31 11:37:19.5|Debug|Parser|Parsing string 'Trying.S01.MULTi.2160p.DV.HDR.WEB.DDP.5.1.Atmos.H265'
2026-08-31 11:37:19.5|Trace|Parser|^(?<title>.+?)[-_. ]+?(?:S|Season|Saison|Series|Stagione)[-_. ]?(?<season>\d{1,2}(?![-_. ]?\d+))(?:[-_. ]|$)+(?<extras>EXTRAS|SUBPACK)?(?!\\)
2026-08-31 11:37:19.5|Debug|Parser|Episode Parsed. Trying - Season 01 
2026-08-31 11:37:19.5|Debug|Parser|Languages parsed: Unknown
2026-08-31 11:37:19.5|Debug|QualityParser|Trying to parse quality for 'Trying.S01.MULTi.2160p.DV.HDR.WEB.DDP.5.1.Atmos.H265'
2026-08-31 11:37:19.5|Debug|Parser|Quality parsed: WEBDL-2160p v1
2026-08-31 11:37:19.5|Debug|Parser|Release Group parsed: 
2026-08-31 11:37:19.5|Debug|ParsingService|No matching series Trying
2026-08-31 11:37:19.5|Debug|AggregateLanguages|Unable to aggregate languages, using parsed values: Unknown
2026-08-31 11:37:19.5|Trace|Http|Res: 9 [GET] /api/v3/parse?title=Trying.S01.MULTi.2160p.DV.HDR.WEB.DDP.5.1.Atmos.H265: 200.OK (2 ms)
2026-08-31 11:37:19.5|Debug|Api|[GET] /api/v3/parse?title=Trying.S01.MULTi.2160p.DV.HDR.WEB.DDP.5.1.Atmos.H265: 200.OK (2 ms)
2026-08-31 11:37:26.6|Trace|Scheduler|Pending Tasks: 0
2026-08-31 11:37:56.6|Trace|Scheduler|Pending Tasks: 0
2026-08-31 11:38:01.8|Trace|Http|Req: 10 [GET] /api/v3/system/status?title=Trying.S01.AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW (from 192.168.72.191 curl/8.21.0)
2026-08-31 11:38:01.8|Trace|Http|Res: 10 [GET] /api/v3/system/status?title=Trying.S01.AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW: 200.OK (2 ms)
2026-08-31 11:38:01.8|Debug|Api|[GET] /api/v3/system/status?title=Trying.S01.AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW: 200.OK (2 ms)

### Anything else

This also happens in the Custom Formats > Test parsing.

Same on v4.* 

I don't know if 'AD' is the actual cause but similar releases without it are parsed correctly (on v5 at least).

Containerfile used (I'm using this as part of a bisect script, hence the build-arg for sdk version).

Containerfile used to build the image:
```Dockerfile
ARG SDK_VERSION
FROM mcr.microsoft.com/dotnet/sdk:${SDK_VERSION}

ARG MINOR

RUN apt-get update \
    && apt-get install -y --no-install-recommends libsqlite3-0 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /src

COPY . .

RUN dotnet build src/Sonarr.sln -c Release \
    -p:SentryUploadSymbols=false \
    -p:SentryUploadSources=false \
    -p:NugetAudit=false


RUN mkdir -p /root/.config/Sonarr && \
    printf '%s\n' \
      '<Config>' \
      '  <LogLevel>trace</LogLevel>' \
      '  <EnableSsl>False</EnableSsl>' \
      '  <Port>8989</Port>' \
      '  <BindAddress>0.0.0.0</BindAddress>' \
      '  <ApiKey>00000000000000000000000000000000</ApiKey>' \
      '  <AuthenticationMethod>None</AuthenticationMethod>' \
      '  <AuthenticationRequired>DisabledForLocalAddresses</AuthenticationRequired>' \
      '  <LaunchBrowser>False</LaunchBrowser>' \
      '</Config>' \
      > /root/.config/Sonarr/config.xml

EXPOSE 8989
ENV SDK_VERSION=${MINOR}

ENTRYPOINT /src/_output/net$SDK_VERSION/Sonarr
```
(I'm using the Containerfile as part of a bisect script hence the variables on SDK version and entrypoint)
`
````

# The acceptance tests

# Acceptance tests for FEAT-10 (written)

No browser level here for this code.

## 1. unit: `NzbDrone.Core.Test.ParserTests.QualityParserWebEac3Fixture.should_parse_web_eac3_2160p_season_pack_as_webdl`

- **Shows:** "Should be parsed as WEB-DL."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/QualityParserWebEac3Fixture.cs` line 17: `result.Quality.Should().Be(Quality.WEBDL2160p);`
- **Why this level:** Quality parsing is a rule decided by QualityParser.ParseQuality alone.
- **Fails today with:** "Expected object to be WEBDL-2160p, but found HDTV-2160p."

## 2. unit: `NzbDrone.Core.Test.ParserTests.QualityParserWebEac3Fixture.should_parse_web_eac3_1080p_as_webdl`

- **Shows:** "Should be parsed as WEB-DL."
- **Where:** `src/NzbDrone.Core.Test/ParserTests/QualityParserWebEac3Fixture.cs` line 25: `result.Quality.Should().Be(Quality.WEBDL1080p);`
- **Why this level:** Same parsing rule on a neighbouring resolution, decided by QualityParser alone.
- **Fails today with:** "Expected object to be WEBDL-1080p, but found HDTV-1080p."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ParserTests/QualityParserWebEac3Fixture.cs b/src/NzbDrone.Core.Test/ParserTests/QualityParserWebEac3Fixture.cs
new file mode 100644
index 0000000..3be5ff0
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ParserTests/QualityParserWebEac3Fixture.cs
@@ -0,0 +1,28 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Parser;
+using NzbDrone.Core.Qualities;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ParserTests
+{
+    [TestFixture]
+    public class QualityParserWebEac3Fixture : CoreTest
+    {
+        [Test]
+        public void should_parse_web_eac3_2160p_season_pack_as_webdl()
+        {
+            var result = QualityParser.ParseQuality("Trying.S01.AD.MULTi.VFF.2160p.HDR.DV.WEB.EAC3.5.1.H265-FW");
+
+            result.Quality.Should().Be(Quality.WEBDL2160p);
+        }
+
+        [Test]
+        public void should_parse_web_eac3_1080p_as_webdl()
+        {
+            var result = QualityParser.ParseQuality("Trying.S01.MULTi.1080p.HDR.WEB.EAC3.5.1.H264-FW");
+
+            result.Quality.Should().Be(Quality.WEBDL1080p);
+        }
+    }
+}
````
