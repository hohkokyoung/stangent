# D512 fresh check: Kavita 7 Want to Read, Sonarr 2 Series › Add New

Read only. Every claim was checked against the source. I did not count the fixed template lines ("the usual way, start to finish", "and N checks shared…", "Nothing found: this behaviour saves nothing…") or the spec quote. Where one "Already handled" bullet joins several sentences, each sentence counts as one line.

## Numbers

| Area | Worded lines true | Proposals valid |
|---|---|---|
| Kavita 7 Want to Read | 23 of 24 (95.8%) | 1 of 1 |
| Sonarr 2 Series › Add New (2.1–2.5) | 39 of 42 (92.9%) | 1 of 1 |
| **Together** | **62 of 66 (93.9%)** | **2 of 2 (100%)** |

**Bar (proposals 80% or more valid, lines 90% or more true): met.** The Sonarr result depends on one repeated phrase: its three false lines are the same wording ("in the background"), counted once for each place it appears. If you think that phrase is too harsh to count, Sonarr scores 42 of 42. If you make the borderline Kavita line true, Kavita scores 24 of 24.

## False lines

1. **Kavita 7.3 "Started by: The user themself, or anyone viewing a user who shares their profile."** The Want to Read page never sends a `userId`. `loadPage` calls `getWantToRead(undefined, undefined, this.filter)` (`UI/Web/src/app/want-to-read/_components/want-to-read/want-to-read.component.ts:171`), and `userId` defaults to null (`UI/Web/src/app/_services/series.service.ts:136-144`). Only the profile page passes a member id, and it sends no filter (`profile-overview.component.ts:87,90`). So nobody can filter another user's list from this page. The endpoint rule is real (`ProfilePrivacyAttribute.cs:44-51`), which is why I counted the 7.3 "Only the list's owner… may filter that list" guard lines as true. This one is borderline.
2. **Sonarr 2.3 "Started by: The app itself, in the background, when a show is added."** `SceneMappingService` is an `IHandle<SeriesAddedEvent>` (`src/NzbDrone.Core/DataAugmentation/Scene/SceneMappingService.cs:26`). Sync handlers run inline in the publishing thread (EventAggregator, "call synchronous handlers first", `handler.Handle(@event)`). The event is published inside the add request (`src/NzbDrone.Core/Tv/SeriesService.cs:85`). So the first add after startup waits while the alternate names download (`SceneMappingService.cs:321-323`, `:142`). None of this runs in the background.
3. **Sonarr 2.4, the same Started-by line.** `SeriesAddedHandler` is also a sync `IHandle<SeriesAddedEvent>`, so the queueing happens inside the add request. The refresh it queues does run in the background, so the heading is true.
4. **Sonarr 2.5, the same Started-by line.** `TrackedDownloadService` is a sync `IHandle<SeriesAddedEvent>` (`src/NzbDrone.Core/Download/TrackedDownloads/TrackedDownloadService.cs:33,331-345`) and runs inside the add request.

### True lines worth a note (counted true)
- Kavita 7.3 heading, "the first page of matching series is loaded again": the client sends no paging, so `UserParams` uses page 1 with page size `int.MaxValue` (`Kavita.Common/Helpers/UserParams.cs:12-14`). "First page" is therefore the whole list. That is technically true, but a PM could read it as paging.
- Kavita "When adding, if the user may not see any of the chosen series… not found": the code is stricter than the line. It answers NotFound unless the user can see *every* chosen series (`Kavita.Database/Repositories/UserRepository.cs:218-224`), and the line holds either way.
- Kavita "If saving the list change fails, the user gets a message…": the 400 text "There was an issue updating the reading list" is toasted (`error.interceptor.ts:24-25`, `Kavita.Server/I18N/en.json:111`). It appears only when `CommitAsync` returns false. A save that throws gives the generic 500 message instead (`Kavita.Database/UnitOfWork.cs:95-100`).
- Sonarr 2.2 "can't be added without a valid folder path and root folder": the API takes either one (`src/Sonarr.Api.V5/Series/SeriesController.cs:87-96`). The computed path is always validated (`src/NzbDrone.Core/Tv/AddSeriesService.cs:144-163`, AddSeriesValidator), so the line holds for the app's real flow.

## Proposals

Both are valid.

- **Kavita 7.1 E6, rapid star clicks finishing out of order: valid.** The button has no disabled or busy binding (`series-preview-drawer.component.html:101-102`). `toggleWantToRead` flips the local signal without waiting for the request (`series-preview-drawer.component.ts:115-123`). On the server, `RemoveSeries` reads the list before `AddSeries` has committed, sees no change and returns Ok without saving (`WantToReadController.cs:113-125`). The add then commits, so the list holds the series while the star shows it removed. Nothing guards this: the serializable transaction covers only the commit (`UnitOfWork.cs:97`), not the earlier read.
- **Sonarr 2.3 E6, two adds just after startup saving the same alternate names twice: valid, though the stated trigger is narrow.** The flag check at `SceneMappingService.cs:321` and the set at `:136` have no lock. `UpdateMappings` reads the existing rows (`:166`), then inserts (`:201`). The table has no unique index on `MappingId` (`src/NzbDrone.Core/Datastore/Migration/230_add_mapping_id_to_scene_mappings.cs:12`; no index on SceneMappings in any migration). The exact trigger described needs two adds to pass line 321 within microseconds, because the flag is set before the slow fetch. A wider path to the same duplicates exists: an add-triggered `UpdateMappings` overlapping the scheduled `UpdateSceneMappingCommand`, which calls `UpdateMappings()` unconditionally (`:335-338`). The risk is real and nothing handles it.

## "Judged no real risk here" reasons

All are right. No unhandled risk was missed.

- Kavita 7.1 E2: right. The preview sends one id (`series-preview-drawer.component.ts:117/119`). For an empty list, `HasAccessToSeries` returns true (0 == 0) and nothing is saved (`WantToReadController.cs:91,125`).
- Kavita 7.1 E4: right. Both actions change only the signed-in user's own list (`WantToReadController.cs:75,113`).
- Kavita 7.2 and 7.3 E2: right. `Name` and `Context` only shape a read-only query and are never saved (`WantToReadController.cs:52`).
- Kavita 7.2 and 7.3 E4: right. `ProfilePrivacyAttribute.cs:44-58` limits viewing to the owner or a user who shares their profile.
- Sonarr: no kinds were judged "no risk".

## Code verdicts ("Edge-case kinds, by code")

No `impossible` or `handled` verdict is wrong in outcome. Notes:

- Sonarr 2.1 E2 "handled": the outcome is right, but the evidence is the wrong guard. The path-shaped-term check (`SkyHookProxy.cs:111-113`) doesn't check empty or long input. An empty term just searches, and a missing `term` would end in the generic "Invalid response received" SkyHookException (`:167-170`). Low risk, since the search saves nothing.
- Sonarr 2.1 E6 "handled" via the naming config: right. `GetConfig` creates the config under a lock with a double check (`src/NzbDrone.Core/Organizer/NamingConfigService.cs:20-32`), and a search is otherwise read-only.
- Sonarr 2.2 E1 and E6 "handled": right. The button is disabled while spinning (`AddNewSeriesModalContent.tsx:362-367`, `SpinnerButton.tsx:29`), `SeriesExistsValidator` checks the library, and a unique index on `Series.TvdbId` backs it (`Migration/019_restore_unique_constraints.cs:16`).
- Sonarr 2.4 E6 "handled": right. `CommandQueueManager.Push` dedupes queued or started commands under a lock (`CommandQueueManager.cs:109-119`).
- Sonarr 2.5 and the 2.3/2.4 E2–E5 "impossible": right.
- Kavita 7.2 and 7.3 E1/E6 "impossible" (the read saves nothing): right. Kavita 7.1 E1, E3 and E5 "handled": right (`WantToReadController.cs:78,81`; `UserRepository.cs:218-224`).
- Two "open" verdicts were too pessimistic. The writer corrected both: Kavita 7.2/7.3 E5, where a missing user gets 400 at `ProfilePrivacyAttribute.cs:51`, and Sonarr 2.3 E1, where rows are matched by `MappingId` at `SceneMappingService.cs:185`.
