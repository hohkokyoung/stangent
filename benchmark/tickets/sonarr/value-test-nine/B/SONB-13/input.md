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

# The ticket: SONB-13

- **steps:** 1. Docker compose stack with Jellyfin (image jellyfin/jellyfin:preview) and Sonarr
  2. Set up a connection in Sonarr to Jellyfin > Enable 'On File Import' and 'Update Library'
  3. Add and import media to a show in Sonarr
  4. Observe that the notification trigger does not complete successfully and no library rescan event occurs on jellyfin end.
- **expected:** The event in Settings > Connect > (Jellyfin) should correctly trigger and relay that to the Jellyfin server. For example 'On Import' being selected should initiate a Jellyfin library scan once the media has been imported. This behaviour worked correctly on Jellyfin 10.11.11.
  
  I cannot say what other notification triggers do not work, as im only testing the On Import one specifically.
- **actual:** When Sonarr runs a notification queue event on a series' File Import trigger and 'Update Library' enabled with Jellyfin 12+, it does not appear to reach the Jellyfin server and no library scan is initiated on the Jellyfin end. In looking at the logs, I can see there is an issue in authenticating with the Jellyfin API (as shown in the trace logs pasted)
  
  Aware we recently had some Jellyfin Auth API commits and they were backported to v4 and subsequently released in 4.0.19.2995, but this is still occurring despite the recent commits.
- **version:** Sonarr: 4.0.19.2995
- **environment:** ```markdown
  - OS: Docker
  - Sonarr: 4.0.19.2995
  - Docker Install: Yes
  - Using Reverse Proxy: No
  - Browser: Chrome
  - Database: Sqlite 3.53.2
  ```

## summary

````text
Import Notification queue on Jellyfin 12+ produces 401 Unauthorized
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

When Sonarr runs a notification queue event on a series' File Import trigger and 'Update Library' enabled with Jellyfin 12+, it does not appear to reach the Jellyfin server and no library scan is initiated on the Jellyfin end. In looking at the logs, I can see there is an issue in authenticating with the Jellyfin API (as shown in the trace logs pasted)

Aware we recently had some Jellyfin Auth API commits and they were backported to v4 and subsequently released in 4.0.19.2995, but this is still occurring despite the recent commits.

### Expected Behavior

The event in Settings > Connect > (Jellyfin) should correctly trigger and relay that to the Jellyfin server. For example 'On Import' being selected should initiate a Jellyfin library scan once the media has been imported. This behaviour worked correctly on Jellyfin 10.11.11.

I cannot say what other notification triggers do not work, as im only testing the On Import one specifically.

### Steps To Reproduce

1. Docker compose stack with Jellyfin (image jellyfin/jellyfin:preview) and Sonarr
2. Set up a connection in Sonarr to Jellyfin > Enable 'On File Import' and 'Update Library'
3. Add and import media to a show in Sonarr
4. Observe that the notification trigger does not complete successfully and no library rescan event occurs on jellyfin end.

### Environment

```markdown
- OS: Docker
- Sonarr: 4.0.19.2995
- Docker Install: Yes
- Using Reverse Proxy: No
- Browser: Chrome
- Database: Sqlite 3.53.2
```

### What branch are you running?

Develop

### Trace Logs

```
2026-08-03 03:21:25.6|Trace|HttpClient|Req: [GET] http://jellyfin:8096/Items?recursive=true&includeItemTypes=Series&fields=Path%2CProviderIds&years=2026
2026-08-03 03:21:25.6|Trace|ConfigService|Using default config value for 'proxyenabled' defaultValue:'False'
2026-08-03 03:21:25.6|Trace|HttpClient|Res: HTTP/1.1 [GET] http://jellyfin:8096/Items?recursive=true&includeItemTypes=Series&fields=Path%2CProviderIds&years=2026: 401.Unauthorized (0 bytes) (2 ms)
2026-08-03 03:21:25.6|Warn|HttpClient|HTTP Error - Res: HTTP/1.1 [GET] http://jellyfin:8096/Items?recursive=true&includeItemTypes=Series&fields=Path%2CProviderIds&years=2026: 401.Unauthorized (0 bytes)
2026-08-03 03:21:25.6|Warn|NotificationService|Unable to process notification queue for Emby / Jellyfin

[v4.0.19.2995] NzbDrone.Common.Http.HttpException: HTTP request failed: [401:Unauthorized] [GET] at [http://jellyfin:8096/Items?recursive=true&includeItemTypes=Series&fields=Path%2CProviderIds&years=2026]
   at NzbDrone.Common.Http.HttpClient.ExecuteAsync(HttpRequest request) in ./Sonarr.Common/Http/HttpClient.cs:line 119
   at NzbDrone.Common.Http.HttpClient.GetAsync[T](HttpRequest request) in ./Sonarr.Common/Http/HttpClient.cs:line 336
   at NzbDrone.Common.Http.HttpClient.Get[T](HttpRequest request)
   at NzbDrone.Core.Notifications.Emby.MediaBrowserProxy.ProcessGetRequest[T](HttpRequest request, MediaBrowserSettings settings) in ./Sonarr.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:line 146
   at NzbDrone.Core.Notifications.Emby.MediaBrowserProxy.GetPaths(MediaBrowserSettings settings, Series series) in ./Sonarr.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:line 66
   at NzbDrone.Core.Notifications.Emby.MediaBrowserService.Update(MediaBrowserSettings settings, Series series, String updateType) in ./Sonarr.Core/Notifications/MediaBrowser/MediaBrowserService.cs:line 43
   at NzbDrone.Core.Notifications.Emby.MediaBrowser.<ProcessQueue>b__21_1(UpdateQueueItem`1 item) in ./Sonarr.Core/Notifications/MediaBrowser/MediaBrowser.cs:line 132
   at System.Collections.Generic.List`1.ForEach(Action`1 action)
   at NzbDrone.Core.Notifications.Emby.MediaBrowser.<ProcessQueue>b__21_0(List`1 items) in ./Sonarr.Core/Notifications/MediaBrowser/MediaBrowser.cs:line 127
   at NzbDrone.Core.Notifications.MediaServerUpdateQueue`2.ProcessQueue(String identifier, Action`1 update) in ./Sonarr.Core/Notifications/MediaServerUpdateQueue.cs:line 79
   at NzbDrone.Core.Notifications.NotificationService.ProcessQueue() in ./Sonarr.Core/Notifications/NotificationService.cs:line 559
```

### Anything else

Testing the connection in the settings works with a green tick, and saving is successful for the connection, indicating no issue to the end user.
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs`

# The failing test

`NzbDrone.Core.Test.NotificationTests.MediaBrowserProxyFixture.get_paths_should_send_authorization_header` in `src/NzbDrone.Core.Test/NotificationTests/MediaBrowserProxyFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class MediaBrowserProxyFixture : CoreTest<MediaBrowserProxy>
    {
        [Test]
        public void get_paths_should_send_authorization_header()
        {
            var settings = new MediaBrowserSettings
            {
                Host = "jellyfin",
                Port = 8096,
                ApiKey = "abc123"
            };

            var series = new Series { Title = "Show", Year = 2026, TvdbId = 1 };

            HttpRequest captured = null;

            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Get<MediaBrowserItems>(It.IsAny<HttpRequest>()))
                  .Callback<HttpRequest>(r => captured = r)
                  .Returns<HttpRequest>(r => new HttpResponse<MediaBrowserItems>(new HttpResponse(r, new HttpHeader(), "{\"Items\":[]}")));

            Subject.GetPaths(settings, series);

            captured.Should().NotBeNull();
            captured.Headers.ContainsKey("Authorization").Should().BeTrue("Jellyfin 12+ requires the Authorization header, as TestConnection sends");
        }
    }
}
```

How it failed on the unchanged code:

````text
Expected boolean to be True because Jellyfin 12+ requires the Authorization header, as TestConnection sends, but found False.
````

# Where you work

Your current folder is the worktree: edit the repo's source there and nowhere else.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |

# Your limits

- At most 30 turns and $1 for this call; stopping at the cap stops the ticket (D348).
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`.
- Run only the commands above. Don't commit, push or open a pull request.
