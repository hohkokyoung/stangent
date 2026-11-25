# Instructions

Your fix passes every check: the failing test passes and nothing else broke. Before it's handed in, take **a second
look** (D461). You now know exactly what the flaw was. The same flaw often sits in a second place too: a sibling
validator with the same wrong rule, a second message builder that reads the same empty list, the code that builds a URL
from the host the validator now accepts. The code graph lists the places the ticket's value may reach that your change
didn't touch. Go through **each one**:

1. Open the place in the code (its file and lines are given) and read it.
2. If it has **the same flaw** you fixed, fix it the same way now, in your current folder, and answer `fixed` with one
   line saying what you changed.
3. If it doesn't, answer `not-same` with one line saying why, and copy into `line` **one line of that place's code,
   word for word**, that shows it (the line that already handles the case, or that never sees the value). Code checks
   the line is inside that place's lines.

Answer every place once; code refuses a place left out, a `fixed` place whose lines are unchanged, and a quoted line that
isn't in that place. List every file you edit now in `changes`, with the same fields as your fix's plan. Then build and
run the tests with the commands given: code runs every check again on your new edits, and if one fails they're put
back and your first fix stands. Don't change anything else, and never edit the failing test.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:second-look-output:v1",
  "title": "What the fixer returns on its second look (Phase 4, D461)",
  "description": "After every code check passed, the fixer is shown its own change and every place on the ticket's value path its change didn't touch (D458). For each place it answers `fixed` (it changed that place now, with the same fix) or `not-same` (the place doesn't have the flaw it fixed: why, and a line it quotes from that place's code). Code checks every place answered once, a `fixed` place's lines now changed, a `not-same` line found word for word inside that place's lines at the base; any file the look edits is listed in `changes`, and every code check runs again. Edits that fail a check are put back; the green fix stands.",
  "type": "object",
  "required": ["places"],
  "additionalProperties": false,
  "properties": {
    "places": {
      "type": "array", "maxItems": 40,
      "items": {
        "type": "object", "required": ["place", "answer", "why"], "additionalProperties": false,
        "properties": {
          "place": { "description": "The place's id, as your input lists it (V1, V2, …).", "type": "string", "pattern": "^V[0-9]+$" },
          "answer": { "description": "fixed: you changed this place now, because it had the same flaw; not-same: it doesn't have the flaw.", "enum": ["fixed", "not-same"] },
          "why": { "description": "One line: what you changed there, or why it doesn't have the flaw.", "type": "string", "minLength": 10, "maxLength": 400 },
          "line": { "description": "not-same, for a place with a file: one line of that place's code, copied word for word, that shows it doesn't have the flaw.", "type": "string", "minLength": 3, "maxLength": 400 }
        }
      }
    },
    "changes": {
      "description": "Every file you edited on this look, as in your fix's plan (the same fields); empty when you changed nothing.",
      "type": "array", "maxItems": 20,
      "items": {
        "type": "object", "required": ["file", "why"], "additionalProperties": false,
        "properties": {
          "file": { "description": "The file changed, relative to the repo root (the worktree), forward slashes.", "type": "string", "minLength": 1 },
          "point": { "description": "The method, property or type changed, as the code graph names it at the base commit: a graph id, or a name like OrderService.Place declared in that file.", "type": "string", "minLength": 1 },
          "why": {
            "description": "Exactly one cited reason (D344): the ticket's words quoted, an FSD section from the bundle with a quote from it, or a failing test's full name.",
            "type": "object", "required": ["kind"], "additionalProperties": false,
            "properties": {
              "kind": { "enum": ["ticket", "fsd", "test"] },
              "quote": { "type": "string", "minLength": 3, "maxLength": 600 },
              "section": { "type": "string", "minLength": 1 },
              "test": { "type": "string", "minLength": 1 }
            }
          }
        }
      }
    },
    "notes": { "type": "string", "maxLength": 2000 }
  }
}
```

# Your change (SONB-24)

Passing every check, uncommitted in your current folder:

```diff
diff --git a/src/NzbDrone.Core/Notifications/NotificationService.cs b/src/NzbDrone.Core/Notifications/NotificationService.cs
index 94741adc8d..f7de7a2943 100644
--- a/src/NzbDrone.Core/Notifications/NotificationService.cs
+++ b/src/NzbDrone.Core/Notifications/NotificationService.cs
@@ -342,7 +342,7 @@ public void Handle(ManualInteractionRequiredEvent message)
             var series = message.Episode?.Series;
             var mess = "";
 
-            if (series != null)
+            if (series != null && message.Episode.Episodes.Any())
             {
                 mess = GetMessage(series, message.Episode.Episodes, message.Episode.ParsedEpisodeInfo.Quality);
             }

```

# The places to look at

Where the ticket's value may go (🟡: the graph records calls, not which argument carries what) and your change didn't touch. Answer each.

| place | where | how the value gets there | leaves the app here |
|---|---|---|---|
| V1 `ManualInteractionRequiredEvent.Episode` | `src/NzbDrone.Core/Download/ManualInteractionRequiredEvent.cs` lines 9–9 | the data the starting point holds |  |
| V2 `ManualInteractionRequiredMessage.Episode` | `src/NzbDrone.Core/Notifications/ManualInteractionRequiredMessage.cs` lines 13–13 | the data the starting point holds |  |
| V3 `ManualInteractionRequiredMessage.Quality` | `src/NzbDrone.Core/Notifications/ManualInteractionRequiredMessage.cs` lines 15–15 | the data the starting point holds |  |
| V4 `ParsedEpisodeInfo.Quality` | `src/NzbDrone.Core/Parser/Model/ParsedEpisodeInfo.cs` lines 15–15 | the data the starting point holds |  |
| V5 `RemoteEpisode.Episodes` | `src/NzbDrone.Core/Parser/Model/RemoteEpisode.cs` lines 19–19 | the data the starting point holds |  |
| V6 `RemoteEpisode.ParsedEpisodeInfo` | `src/NzbDrone.Core/Parser/Model/RemoteEpisode.cs` lines 15–15 | the data the starting point holds |  |
| V7 `ManualInteractionRequiredEvent.ctor` | `src/NzbDrone.Core/Download/ManualInteractionRequiredEvent.cs` lines 13–18 | reads `ManualInteractionRequiredEvent.Episode` |  |
| V9 `Discord.OnManualInteractionRequired` | `src/NzbDrone.Core/Notifications/Discord/Discord.cs` lines 536–624 | reads `ManualInteractionRequiredMessage.Episode` |  |
| V10 `WebhookBase.BuildManualInteractionRequiredPayload` | `src/NzbDrone.Core/Notifications/Webhook/WebhookBase.cs` lines 197–218 | reads `ManualInteractionRequiredMessage.Episode` |  |
| V11 `ReleaseController.DownloadRelease` | `src/Sonarr.Api.V3/Indexers/ReleaseController.cs` lines 69–169 | reads `ParsedEpisodeInfo.Quality` |  |
| V12 `ReleaseResourceMapper.ToResource` | `src/Sonarr.Api.V3/Indexers/ReleaseResource.cs` lines 99–166 | reads `ParsedEpisodeInfo.Quality` |  |
| V13 `BlocklistService.Block` | `src/NzbDrone.Core/Blocklisting/BlocklistService.cs` lines 74–98 | reads `ParsedEpisodeInfo.Quality` | saves to the table `Blocklist` |
| V14 `CustomFormatCalculationService.ParseCustomFormat` | `src/NzbDrone.Core/CustomFormats/CustomFormatCalculationService.cs` lines 61–85 | reads `ParsedEpisodeInfo.Quality` |  |
| V15 `CustomFormatCalculationService.ParseCustomFormat` | `src/NzbDrone.Core/CustomFormats/CustomFormatCalculationService.cs` lines 87–115 | reads `ParsedEpisodeInfo.Quality` |  |
| V16 `HistoryService.Handle` | `src/NzbDrone.Core/History/HistoryService.cs` lines 138–188 | reads `ParsedEpisodeInfo.Quality` | saves to the table `History` |
| V17 `PendingReleaseService.AddMany` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs` lines 92–155 | reads `RemoteEpisode.Episodes` | saves to the table `PendingReleases` |
| V18 `Pneumatic.Download` | `src/NzbDrone.Core/Download/Clients/Pneumatic/Pneumatic.cs` lines 38–61 | reads `RemoteEpisode.ParsedEpisodeInfo` | ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Download/Clients/Pneumatic/Pneumatic.cs:54`) |
| V19 `PendingReleaseService.Insert` | `src/NzbDrone.Core/Download/Pending/PendingReleaseService.cs` lines 519–537 | reads `RemoteEpisode.ParsedEpisodeInfo` | saves to the table `PendingReleases` |
| V20 `HistoryService.Handle` | `src/NzbDrone.Core/History/HistoryService.cs` lines 233–259 | reads `RemoteEpisode.ParsedEpisodeInfo` | saves to the table `History` |
| V21 `HistoryService.Handle` | `src/NzbDrone.Core/History/HistoryService.cs` lines 330–360 | reads `RemoteEpisode.ParsedEpisodeInfo` | saves to the table `History` |
| V22 `DiscordProxy.SendPayload` | `src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs` lines 25–44 | `Discord.OnManualInteractionRequired` calls it with the value (through `IDiscordProxy.SendPayload`) | ❓ outside HTTP ANY through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/Discord/DiscordProxy.cs:37`) |
| V23 `EpisodeService.GetEpisode` | `src/NzbDrone.Core/Tv/EpisodeService.cs` lines 63–66 | `ReleaseController.DownloadRelease` calls it with the value (through `IEpisodeService.GetEpisode`) | reads the table `Episodes` (the value may be in the query) |
| V24 `EpisodeService.GetEpisodes` | `src/NzbDrone.Core/Tv/EpisodeService.cs` lines 68–71 | `ReleaseController.DownloadRelease` calls it with the value (through `IEpisodeService.GetEpisodes`) | reads the table `Episodes` (the value may be in the query) |
| V25 `SeriesService.GetSeries` | `src/NzbDrone.Core/Tv/SeriesService.cs` lines 62–65 | `ReleaseController.DownloadRelease` calls it with the value (through `ISeriesService.GetSeries`) | reads the table `Series` (the value may be in the query) |

# Where you work

Your current folder is the worktree, with your fix in it.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Core.Test/Sonarr.Core.Test.csproj' …` |

# Your limits

- At most 15 turns and $0.5 for this look.
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`. Don't commit.
