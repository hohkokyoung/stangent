---
name: provider-status
description: "Use when changing src/NzbDrone.Core/ThingiProvider/Status/, provider status services and housekeepers per provider type."
---

# Provider Status

Learned from this repo's code at `c885fb81f9` by `stangent skills learn` (D439). Code checked every cited line at that commit; the lines may have moved since. Edit or delete any rule you disagree with before committing.

1. Per-provider status behaviour lives in generic bases (ProviderStatusServiceBase, FixFutureProviderStatusTimes); each provider type (indexer, import list, download client, notification) gets a thin subclass, so a fix to shared behaviour goes in the base, and any new provider type needs its own subclass.
   - `src/NzbDrone.Core/Indexers/IndexerStatusService.cs:16`: `public class IndexerStatusService : ProviderStatusServiceBase<IIndexer, IndexerStatus>`
   - `src/NzbDrone.Core/Housekeeping/Housekeepers/FixFutureImportListStatusTimes.cs:5`: `FixFutureProviderStatusTimes<ImportListStatus>, IHousekeepingTask`
   - `src/NzbDrone.Core/Housekeeping/Housekeepers/FixFutureProviderStatusTimes.cs:8`: `public abstract class FixFutureProviderStatusTimes<TModel>`
