---
name: health-checks
description: "Use when changing src/NzbDrone.Core/HealthCheck/: adding or editing health checks."
---

# Health Checks

Learned from this repo's code at `c885fb81f9` by `stangent skills learn` (D439). Code checked every cited line at that commit; the lines may have moved since. Edit or delete any rule you disagree with before committing.

1. Checks derive from HealthCheckBase with ILocalizationService passed to the base constructor, are triggered through [CheckOn(typeof(Event))] attributes, return an empty new HealthCheck(GetType()) when healthy, and use localized messages plus a wiki anchor when failing.
   - `src/NzbDrone.Core/HealthCheck/Checks/ApiKeyValidationCheck.cs:10`: `[CheckOn(typeof(ApplicationStartedEvent))]`
   - `src/NzbDrone.Core/HealthCheck/Checks/ApiKeyValidationCheck.cs:20`: `: base(localizationService)`
   - `src/NzbDrone.Core/HealthCheck/Checks/ApiKeyValidationCheck.cs:35`: `return new HealthCheck(GetType());`
