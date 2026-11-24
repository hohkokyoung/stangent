---
name: decision-engine
description: "Use when changing src/NzbDrone.Core/DecisionEngine/: download decision specifications and rejections."
---

# Decision Engine

Learned from this repo's code at `c885fb81f9` by `stangent skills learn` (D439). Code checked every cited line at that commit; the lines may have moved since. Edit or delete any rule you disagree with before committing.

1. Each spec implements IDownloadDecisionEngineSpecification with Priority and Type (Permanent or Temporary rejection) properties, and returns DownloadSpecDecision.Accept() or DownloadSpecDecision.Reject(reason enum, message) rather than throwing or returning bools.
   - `src/NzbDrone.Core/DecisionEngine/Specifications/BlocklistSpecification.cs:19`: `public SpecificationPriority Priority => SpecificationPriority.Database;`
   - `src/NzbDrone.Core/DecisionEngine/Specifications/BlocklistSpecification.cs:27`: `return DownloadSpecDecision.Reject(DownloadRejectionReason.Blocklisted`
   - `src/NzbDrone.Core/DecisionEngine/Specifications/IDownloadDecisionEngineSpecification.cs:12`: `DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, SearchCriteriaBase searchCriteria);`
