# Instructions

You get one **bug ticket**, a **failing test** that shows the bug (it was written and run before you started, and is
already committed on this branch), and the **code**: your current folder is a git worktree of the repo on its own
branch, `stangent/fix-<KEY>`. Usually you also get the files the file finder thinks the work starts in (a guess) and where
the ticket's value goes by the code graph (D458). With
`--context bundle` you get the whole ticket **bundle** instead (starting points, reference pages, FSD sections, impact).

Your job: **change the code so the failing test passes**, without breaking other tests, and say what you changed and why.

1. Read the ticket, the failing test and its failure. Read the code the test calls, and the code around it, until you
   know the cause. Fix the cause, not the symptom: a null check that hides bad data turns the test green and leaves the
   bug (code can't tell the two apart; a person reads your diff).
   **Follow the value (D458).** When your input has "Where the value goes", it lists the places the graph says the
   ticket's value may reach (what reads it, what those readers pass it to, where it leaves the app). Check each: the
   same fault often sits at a second place too, such as a host the validator now accepts but the code that builds the
   URL from it still breaks. On a feature, each place says which acceptance test shows it.
2. Edit only the repo's source in your current folder. **Never edit the failing test**, `.stangent/`, `.git/` or
   `stangent.yaml`: permission rules refuse it, and a changed test fails the check.
3. Build and run the failing test with the commands given; then run its whole test project. Hand in once the test
   passes and nothing else you can run started failing, or once you know you can't fix it here.
4. Keep the change small: change only the files the fix needs. Every file you edit must be one your plan names, or one
   the code graph says a planned file reaches (code checks this, and fails any other).

**Your plan (the output schema).** One entry per file you changed, giving:

- `file`: its path from your current folder.
- `point`: the method, property or type you changed, as declared in that file (`OrderService.Place`, or a graph id if
  the input gives one). Leave it out only for a file you created.
- `why`: exactly **one** reason, of one kind:
  - `ticket`: a sentence from the ticket, **copied word for word** (at least 4 words, or a whole line);
  - `fsd`: an FSD section's id from the bundle and a sentence from that section, word for word (bundle only);
  - `test`: a failing test's full name, such as the one you were given.

Code then checks, in order: every point is in the code graph at the base commit and every quote is word for word; the
files you changed are planned or in a planned file's reach; the repo's own linters (eslint, stylelint, prettier,
`dotnet format whitespace`, where it configures them) on the files you changed, failing only problems your change added,
so match the code around you; the build; the failing test passes and no other test in
its project newly fails; and the graph shows the test reaching a planned point. One retry, with the failures, if a
check fails.

If no fix is possible here (the cause is outside the repo, or the change can't be tested), make no edits and give
`gaveUp` with why, and an empty `changes`.

**If the test itself is wrong.** A failing test means the code is wrong, until shown otherwise: never bend correct code
to match a wrong test, and never edit the test. Example: the ticket says "GST is 20%", the code computes 20%, the test
expects 30%; the test is wrong. Only when the ticket (or, with the bundle, an FSD section) says what's right word for
word and the test expects something else: undo any edits you made, give an empty `changes`, no `gaveUp`, and
`testWrong` with the test's full name, the `line` in its file that's wrong (its assertion or expected value), `why`,
and the `quote` (`kind` `ticket`, or `fsd` with its `section`). Code checks the claim (no edits left, the test is the one
you were given, the line is in its file, the quote word for word) and stops the ticket for a person, who alone decides
and changes the test. A hard fix is not a wrong test: claim it only when the quote shows it.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:fixer-output:v1",
  "title": "What stangent-fixer returns (Phase 4, D343, D344)",
  "description": "The fixer's plan, given once its edits are made in the worktree: each change names where (a file and its graph point) and why (exactly one cited reason). Code fills each change's reach from the graph, checks every point and quote, then builds, runs the failing test and the rest of its target, and checks the test reaches a planned point (D350). `gaveUp` instead: no edits, and why. `testWrong` instead: no edits, and a claim that the test is wrong (D447).",
  "type": "object",
  "required": ["changes"],
  "additionalProperties": false,
  "properties": {
    "changes": {
      "type": "array",
      "maxItems": 20,
      "items": {
        "type": "object",
        "required": ["file", "why"],
        "additionalProperties": false,
        "properties": {
          "file": { "description": "The file changed, relative to the repo root (the worktree), forward slashes.", "type": "string", "minLength": 1 },
          "point": { "description": "The method, property or type changed, as the code graph names it at the base commit: a graph id, or a name like OrderService.Place declared in that file. Leave it out only for a file that is new.", "type": "string", "minLength": 1 },
          "why": {
            "description": "Exactly one cited reason (D344): the ticket's words quoted, an FSD section from the bundle with a quote from it, or a failing test's full name.",
            "type": "object",
            "required": ["kind"],
            "additionalProperties": false,
            "properties": {
              "kind": { "enum": ["ticket", "fsd", "test"] },
              "quote": { "description": "ticket and fsd: the words, copied word for word; at least 4 words or a whole line.", "type": "string", "minLength": 3, "maxLength": 600 },
              "section": { "description": "fsd: the section id as the bundle gives it.", "type": "string", "minLength": 1 },
              "test": { "description": "test: the test's full name (Namespace.Class.Method).", "type": "string", "minLength": 1 }
            }
          }
        }
      }
    },
    "testWrong": {
      "description": "D447 (c): no fix, because the test is wrong and the code right; give it with an empty `changes`, no gaveUp and no edits in the worktree. The test (the proof's, or one of the current slice's acceptance tests), the line in its file that's wrong, why, and what's right quoted word for word from the ticket or (with the bundle) an FSD section. Code checks the claim's form; it stops the ticket `test-disputed` for a person, who alone decides and changes the test.",
      "type": "object",
      "required": ["test", "line", "why", "kind", "quote"],
      "additionalProperties": false,
      "properties": {
        "test": { "description": "The test's full name (Namespace.Class.Method), as you were given it.", "type": "string", "minLength": 1 },
        "line": { "description": "The line in the test's file that's wrong (its assertion or expected value), from 1.", "type": "integer", "minimum": 1 },
        "why": { "description": "Why the test is wrong and the code right, in a sentence or two.", "type": "string", "minLength": 3, "maxLength": 1000 },
        "kind": { "description": "Where the quote is from.", "enum": ["ticket", "fsd"] },
        "quote": { "description": "What's right, copied word for word; at least 4 words or a whole line.", "type": "string", "minLength": 3, "maxLength": 600 },
        "section": { "description": "fsd: the section id as the bundle gives it.", "type": "string", "minLength": 1 }
      }
    },
    "gaveUp": { "description": "No fix was made: why, in a sentence or two (e.g. the fix is a colour, or is outside the repo).", "type": "string", "minLength": 3, "maxLength": 1000 },
    "notes": { "type": "string", "maxLength": 2000 }
  }
}
```

# The ticket: SONB-23

- **steps:** 1. Have a successful and valid connection to a download client
  2. Go to download clients
  3. Click a client
  4. Click test
  5. Change username/password to an incorrect value
  6. Save
  7. Click test again
- **expected:** Changing the username or password to an invalid one should retest the connection with those credentials and show ❌
- **actual:** When going to download clients and clicking a download client then click test to validate connection it shows as ✅.  
  If you then change username and password (to an incorrect value) and click test again it'll show up as ✅
- **version:** Sonarr: 4.0.16.2944
- **environment:** ```markdown
  - OS: Ubuntu 24.04.2 LTS x86_64
  - Sonarr: 4.0.16.2944
  - Docker Install: Yes
  - Using Reverse Proxy: No
  - Browser: Brave
  - Database: Sqlite 3.49.2
  ```

## summary

````text
Testing Qbit connection reuses auth cookie after credentials change
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

When going to download clients and clicking a download client then click test to validate connection it shows as ✅.  
If you then change username and password (to an incorrect value) and click test again it'll show up as ✅

### Expected Behavior

Changing the username or password to an invalid one should retest the connection with those credentials and show ❌

### Steps To Reproduce

1. Have a successful and valid connection to a download client
2. Go to download clients
3. Click a client
4. Click test
5. Change username/password to an incorrect value
6. Save
7. Click test again

### Environment

```markdown
- OS: Ubuntu 24.04.2 LTS x86_64
- Sonarr: 4.0.16.2944
- Docker Install: Yes
- Using Reverse Proxy: No
- Browser: Brave
- Database: Sqlite 3.49.2
```

### What branch are you running?

Main

### Trace Logs?

https://privatebin.net/?244eb0ed113fd0aa#DGMLBgrs4zZwG6DwUXYjAPtvh1e1SPqUYKVKZE67HXeQ

### Anything else?

Running qbittorrent 5.1.2
````

## comment 10018

````text
_augustuen wrote:_

Confirmed it's happening on 52972e7 and qBit 5.0.1. It even happens if you try to add a new instance of qBittorrent with bad credentials. It seems like it re-uses the cookie. Forcing a reauthentication during testing should sort it out.
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs`
- `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `HttpRequestBuilder.BaseUrl` | `src/NzbDrone.Common/Http/HttpRequestBuilder.cs:16` | the data the starting point holds |  |
| ✅ V2 `QBittorrentSettings.Password` | `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentSettings.cs:49` | the data the starting point holds |  |
| 🟡 V3 `HttpRequestBuilder.ctor` | `src/NzbDrone.Common/Http/HttpRequestBuilder.cs:35` | reads `HttpRequestBuilder.BaseUrl` (from V1) |  |
| 🟡 V4 `HttpRequestBuilder.CreateUri` | `src/NzbDrone.Common/Http/HttpRequestBuilder.cs:78` | reads `HttpRequestBuilder.BaseUrl` (from V1) |  |
| 🟡 V5 `DelugeProxy.AuthenticateClient` | `src/NzbDrone.Core/Download/Clients/Deluge/DelugeProxy.cs:306` | reads `HttpRequestBuilder.BaseUrl` (from V1) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/Deluge/DelugeProxy.cs:317`) |
| 🟡 V6 `NzbVortexProxy.AuthenticateClient` | `src/NzbDrone.Core/Download/Clients/NzbVortex/NzbVortexProxy.cs:177` | reads `HttpRequestBuilder.BaseUrl` (from V1) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/NzbVortex/NzbVortexProxy.cs:188`); ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/NzbVortex/NzbVortexProxy.cs:202`) |
| 🟡 V7 `QBittorrentProxyV1.AuthenticateClient` | `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs:335` | reads `HttpRequestBuilder.BaseUrl` (from V1) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs:359`) |
| 🟡 V8 `QBittorrentProxyV2.AuthenticateClient` | `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs:404` | reads `HttpRequestBuilder.BaseUrl` (from V1) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs:433`) |
| 🟡 V9 `TransmissionProxy.AuthenticateClient` | `src/NzbDrone.Core/Download/Clients/Transmission/TransmissionProxy.cs:263` | reads `HttpRequestBuilder.BaseUrl` (from V1) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/Transmission/TransmissionProxy.cs:276`) |
| 🟡 V10 `UTorrentProxy.AuthenticateClient` | `src/NzbDrone.Core/Download/Clients/uTorrent/UTorrentProxy.cs:245` | reads `HttpRequestBuilder.BaseUrl` (from V1) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/uTorrent/UTorrentProxy.cs:262`) |
| 🟡 V11 `QBittorrentProxyV1.BuildRequest` | `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV1.cs:281` | reads `QBittorrentSettings.Password` (from V2) |  |
| 🟡 V12 `QBittorrentProxyV2.BuildRequest` | `src/NzbDrone.Core/Download/Clients/QBittorrent/QBittorrentProxyV2.cs:350` | reads `QBittorrentSettings.Password` (from V2) |  |
| 🟡 V13 `HttpUri.ctor` | `src/NzbDrone.Common/Http/HttpUri.cs:16` | `HttpRequestBuilder.ctor` calls it with the value (from V3) |  |
| 🟡 V14 `SonarrCloudRequestBuilder.ctor` | `src/NzbDrone.Common/Cloud/SonarrCloudRequestBuilder.cs:13` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) |  |
| 🟡 V15 `XemProxy.ctor` | `src/NzbDrone.Core/DataAugmentation/Xem/XemProxy.cs:29` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) |  |
| 🟡 V16 `AniListImportBase.CheckToken` | `src/NzbDrone.Core/ImportLists/AniList/AniListImportBase.cs:73` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/AniList/AniListImportBase.cs:90`) |
| 🟡 V17 `CustomImportProxy.Execute` | `src/NzbDrone.Core/ImportLists/Custom/CustomImportProxy.cs:67` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/Custom/CustomImportProxy.cs:76`) |
| 🟡 V18 `SimklImportBase.GetLastActivity` | `src/NzbDrone.Core/ImportLists/Simkl/SimklImportBase.cs:100` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/Simkl/SimklImportBase.cs:109`) |
| 🟡 V19 `SimklImportBase.GetUserId` | `src/NzbDrone.Core/ImportLists/Simkl/SimklImportBase.cs:124` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/Simkl/SimklImportBase.cs:138`) |
| 🟡 V20 `SimklImportBase.RefreshToken` | `src/NzbDrone.Core/ImportLists/Simkl/SimklImportBase.cs:153` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/Simkl/SimklImportBase.cs:165`) |
| 🟡 V21 `SonarrV3Proxy.Execute` | `src/NzbDrone.Core/ImportLists/Sonarr/SonarrV3Proxy.cs:93` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/Sonarr/SonarrV3Proxy.cs:107`) |
| 🟡 V22 `TraktImportBase.GetUserName` | `src/NzbDrone.Core/ImportLists/Trakt/TraktImportBase.cs:88` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/Trakt/TraktImportBase.cs:103`) |
| 🟡 V23 `TraktImportBase.RefreshToken` | `src/NzbDrone.Core/ImportLists/Trakt/TraktImportBase.cs:118` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/ImportLists/Trakt/TraktImportBase.cs:130`) |
| 🟡 V24 `AppriseProxy.SendNotification` | `src/NzbDrone.Core/Notifications/Apprise/AppriseProxy.cs:33` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Apprise/AppriseProxy.cs:81`) |
| 🟡 V25 `DiscordProxy.SendPayload` | `src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:25` | calls `HttpRequestBuilder.ctor`, and gets what it returns (from V3) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:37`) |

- 126 more place(s) within 5 steps past the cap of 15 (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.
- 1 place(s) one step past the last one walked, not listed.
- 3 call(s) into code the graph doesn't hold (a library), not followed.
- 9 call(s) to a method taking no argument, left out: the value can't go in as one.

# The failing test

`NzbDrone.Api.Test.QBittorrentTests.QBittorrentProxyAuthFixture.should_reauthenticate_when_username_changes_with_same_password` in `src/NzbDrone.Api.Test/QBittorrentTests/QBittorrentProxyAuthFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System;
using System.Text;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.Clients.QBittorrent;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test.QBittorrentTests
{
    [TestFixture]
    public class QBittorrentProxyAuthFixture : TestBase
    {
        [Test]
        public void should_reauthenticate_when_username_changes_with_same_password()
        {
            var httpClient = new Mock<IHttpClient>();

            httpClient.Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(request =>
                {
                    if (request.Url.FullUri.Contains("/api/v2/auth/login"))
                    {
                        var body = Encoding.UTF8.GetString(request.ContentData ?? Array.Empty<byte>());
                        var headers = new HttpHeader();

                        if (body.Contains("username=baduser"))
                        {
                            return new HttpResponse(request, headers, "Fails.");
                        }

                        headers.Add("Set-Cookie", "SID=abc123; HttpOnly; path=/");

                        return new HttpResponse(request, headers, "Ok.");
                    }

                    return new HttpResponse(request, new HttpHeader(), "v4.5.0");
                });

            var proxy = new QBittorrentProxyV2(httpClient.Object, new CacheManager(), Mock.Of<Logger>());

            var goodSettings = new QBittorrentSettings { Host = "localhost", Port = 8080, Username = "gooduser", Password = "secret" };
            var badSettings = new QBittorrentSettings { Host = "localhost", Port = 8080, Username = "baduser", Password = "secret" };

            proxy.GetVersion(goodSettings).Should().Be("4.5.0");

            Action testWithBadCredentials = () => proxy.GetVersion(badSettings);

            testWithBadCredentials.Should().Throw<DownloadClientAuthenticationException>();
        }
    }
}
```

How it failed on the unchanged code:

````text
Expected a <NzbDrone.Core.Download.Clients.DownloadClientAuthenticationException> to be thrown, but no exception was thrown.
````

# Where you work

Your current folder is the worktree: edit the repo's source there and nowhere else.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |

# Your limits

- At most 30 turns and $1 for this call; stopping at the cap stops the ticket (D348).
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`.
- Run only the commands above. Don't commit, push or open a pull request.
