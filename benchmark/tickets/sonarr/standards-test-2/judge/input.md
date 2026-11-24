# Instructions

You judge findings for a benchmark (D443): an agent checked code changes against this repo's own rules and reported
places where a line a change adds breaks a rule. For each finding below you get the rule file it quotes, the change, and
the finding: the rule's words, the added line (`at`, `code`) and the agent's reason.

Answer for every finding:

- `verdict`: `true` if that added line really breaks that rule (the rule clearly applies to the code the line is in, and
  the line clearly goes against it), `false` if it doesn't (the rule doesn't apply there, the line follows it, or the
  reason misreads the code).
- `why`: one sentence.

Judge each finding on its own; you don't know how the changes were made, and some changes break no rule.

# The rule files

## `.claude/skills/db-migrations/SKILL.md`

````markdown
---
name: db-migrations
description: "Use when changing src/NzbDrone.Core/Datastore/Migration/: adding or editing FluentMigrator schema migrations."
---

# Db Migrations

Learned from this repo's code at `c885fb81f9` by `stangent skills learn` (D439). Code checked every cited line at that commit; the lines may have moved since. Edit or delete any rule you disagree with before committing.

1. Every migration derives from NzbDroneMigrationBase, carries a [Migration(n)] attribute with the next unused version number, and puts its schema work in the MainDbUpgrade override (LogDbUpgrade for the log database) rather than overriding Up().
   - `src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs:6`: `[Migration(209)]`
   - `src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs:9`: `protected override void MainDbUpgrade()`
   - `src/NzbDrone.Core/Datastore/Migration/Framework/NzbDroneMigrationBase.cs:17`: `protected virtual void MainDbUpgrade()`
2. New columns are added with a default value (WithDefaultValue) so existing rows stay valid, and indexes are created in the same migration.
   - `src/NzbDrone.Core/Datastore/Migration/206_add_tmdbid.cs:11`: `Alter.Table("Series").AddColumn("TmdbId").AsInt32().WithDefaultValue(0);`
   - `src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs:11`: `AddColumn("OnImportComplete").AsBoolean().WithDefaultValue(false);`
````

## `.claude/skills/decision-engine/SKILL.md`

````markdown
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
````

## `.claude/skills/health-checks/SKILL.md`

````markdown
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
````

## `.claude/skills/notifications/SKILL.md`

````markdown
---
name: notifications
description: "Use when changing src/NzbDrone.Core/Notifications/: adding or editing notification providers, their settings, and event support flags."
---

# Notifications

Learned from this repo's code at `c885fb81f9` by `stangent skills learn` (D439). Code checked every cited line at that commit; the lines may have moved since. Edit or delete any rule you disagree with before committing.

1. A notifier derives from NotificationBase<TSettings> and only overrides the On* hooks it supports; the SupportsOn* flags are derived by reflection from whether the hook is overridden, so never set them by hand.
   - `src/NzbDrone.Core/Notifications/NotificationBase.cs:96`: `public bool SupportsOnGrab => HasConcreteImplementation("OnGrab");`
   - `src/NzbDrone.Core/Notifications/NotificationBase.cs:48`: `public virtual void OnGrab(GrabMessage grabMessage)`
2. Adding a new event type needs a hook and Supports flag in NotificationBase and a matching copy of the flag onto the definition in NotificationFactory, plus a migration adding the column.
   - `src/NzbDrone.Core/Notifications/NotificationBase.cs:108`: `public bool SupportsOnManualInteractionRequired`
   - `src/NzbDrone.Core/Notifications/NotificationFactory.cs:207`: `definition.SupportsOnManualInteractionRequired = provider.SupportsOnManualInteractionRequired;`
3. Settings classes derive from NotificationSettingsBase<T>, define a FluentValidation validator, implement Validate() by wrapping it in NzbDroneValidationResult, and expose fields via [FieldDefinition(order, Label=..., HelpText=...)] using localization keys.
   - `src/NzbDrone.Core/Notifications/Discord/DiscordSettings.cs:91`: `public override NzbDroneValidationResult Validate()`
   - `src/NzbDrone.Core/Notifications/Discord/DiscordSettings.cs:70`: `[FieldDefinition(0, Label = "NotificationsSettingsWebhookUrl"`
   - `src/NzbDrone.Core/Notifications/NotificationSettingsBase.cs:13`: `public abstract NzbDroneValidationResult Validate();`
````

## `.claude/skills/provider-status/SKILL.md`

````markdown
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
````

# The changes and their findings

## Change 1

```diff
diff --git a/src/NzbDrone.Core/Notifications/NotificationBase.cs b/src/NzbDrone.Core/Notifications/NotificationBase.cs
--- a/src/NzbDrone.Core/Notifications/NotificationBase.cs
+++ b/src/NzbDrone.Core/Notifications/NotificationBase.cs
@@ -69,6 +69,10 @@ public virtual void OnSeriesAdd(SeriesAddMessage message)
         {
         }
 
+        public virtual void OnSeriesRefresh(SeriesAddMessage message)
+        {
+        }
+
         public virtual void OnSeriesDelete(SeriesDeleteMessage deleteMessage)
         {
         }
```

- **F01** · rule (from `.claude/skills/notifications/SKILL.md`): "Adding a new event type needs a hook and Supports flag in NotificationBase and a matching copy of the flag onto the definition in NotificationFactory, plus a migration adding the column." · at `src/NzbDrone.Core/Notifications/NotificationBase.cs:72`: `public virtual void OnSeriesRefresh(SeriesAddMessage message)` · reason: The change adds a new OnSeriesRefresh event hook but no SupportsOnSeriesRefresh flag in NotificationBase, no copy in NotificationFactory, and no migration adding the column.

## Change 2

```diff
diff --git a/src/NzbDrone.Core/Notifications/Ntfy/NtfySettings.cs b/src/NzbDrone.Core/Notifications/Ntfy/NtfySettings.cs
--- a/src/NzbDrone.Core/Notifications/Ntfy/NtfySettings.cs
+++ b/src/NzbDrone.Core/Notifications/Ntfy/NtfySettings.cs
@@ -49,7 +49,7 @@ public NtfySettings()
         [FieldDefinition(4, Label = "Priority", Type = FieldType.Select, SelectOptions = typeof(NtfyPriority))]
         public int Priority { get; set; }
 
-        [FieldDefinition(5, Label = "NotificationsNtfySettingsTopics", HelpText = "NotificationsNtfySettingsTopicsHelpText", Type = FieldType.Tag)]
+        [FieldDefinition(5, Label = "Topics", HelpText = "List of Topics to send notifications to", Type = FieldType.Tag)]
         public IEnumerable<string> Topics { get; set; }
 
         [FieldDefinition(6, Label = "NotificationsNtfySettingsTagsEmojis", Type = FieldType.Tag, HelpText = "NotificationsNtfySettingsTagsEmojisHelpText", HelpLink = "https://ntfy.sh/docs/emojis/")]
```

- **F02** · rule (from `.claude/skills/notifications/SKILL.md`): "expose fields via [FieldDefinition(order, Label=..., HelpText=...)] using localization keys." · at `src/NzbDrone.Core/Notifications/Ntfy/NtfySettings.cs:52`: `[FieldDefinition(5, Label = "Topics", HelpText = "List of Topics to send notifications to", Type = FieldType.Tag)]` · reason: The Label and HelpText are hardcoded English strings instead of localization keys like the replaced "NotificationsNtfySettingsTopics" and "NotificationsNtfySettingsTopicsHelpText".

## Change 3

```diff
diff --git a/src/NzbDrone.Core/Notifications/NotificationBase.cs b/src/NzbDrone.Core/Notifications/NotificationBase.cs
--- a/src/NzbDrone.Core/Notifications/NotificationBase.cs
+++ b/src/NzbDrone.Core/Notifications/NotificationBase.cs
@@ -94,7 +94,7 @@ public virtual void ProcessQueue()
         }
 
         public bool SupportsOnGrab => HasConcreteImplementation("OnGrab");
-        public bool SupportsOnRename => HasConcreteImplementation("OnRename");
+        public bool SupportsOnRename => true;
         public bool SupportsOnDownload => HasConcreteImplementation("OnDownload");
         public bool SupportsOnUpgrade => SupportsOnDownload;
         public bool SupportsOnImportComplete => HasConcreteImplementation("OnImportComplete");
```

- **F03** · rule (from `.claude/skills/notifications/SKILL.md`): "the SupportsOn* flags are derived by reflection from whether the hook is overridden, so never set them by hand." · at `src/NzbDrone.Core/Notifications/NotificationBase.cs:97`: `public bool SupportsOnRename => true;` · reason: SupportsOnRename is hard-coded to true instead of being derived with HasConcreteImplementation("OnRename"), so it is set by hand.

## Change 4

```diff
diff --git a/src/NzbDrone.Core/DecisionEngine/Specifications/NotSampleSpecification.cs b/src/NzbDrone.Core/DecisionEngine/Specifications/NotSampleSpecification.cs
--- a/src/NzbDrone.Core/DecisionEngine/Specifications/NotSampleSpecification.cs
+++ b/src/NzbDrone.Core/DecisionEngine/Specifications/NotSampleSpecification.cs
@@ -22,7 +22,7 @@ public DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, SearchCriteriaB
             if (subject.Release.Title.ToLower().Contains("sample") && subject.Release.Size < 70.Megabytes())
             {
                 _logger.Debug("Sample release, rejecting.");
-                return DownloadSpecDecision.Reject(DownloadRejectionReason.Sample, "Sample");
+                throw new System.InvalidOperationException("Sample release");
             }
 
             return DownloadSpecDecision.Accept();
```

- **F04** · rule (from `.claude/skills/decision-engine/SKILL.md`): "returns DownloadSpecDecision.Accept() or DownloadSpecDecision.Reject(reason enum, message) rather than throwing or returning bools" · at `src/NzbDrone.Core/DecisionEngine/Specifications/NotSampleSpecification.cs:25`: `throw new System.InvalidOperationException("Sample release");` · reason: The spec throws an exception for a sample release instead of returning DownloadSpecDecision.Reject(DownloadRejectionReason.Sample, ...).

## Change 5

```diff
diff --git a/src/NzbDrone.Core/Download/DownloadClientStatusService.cs b/src/NzbDrone.Core/Download/DownloadClientStatusService.cs
--- a/src/NzbDrone.Core/Download/DownloadClientStatusService.cs
+++ b/src/NzbDrone.Core/Download/DownloadClientStatusService.cs
@@ -18,5 +18,12 @@ public DownloadClientStatusService(IDownloadClientStatusRepository providerStatu
             MinimumTimeSinceInitialFailure = TimeSpan.FromMinutes(5);
             MaximumEscalationLevel = 5;
         }
+
+        protected override TimeSpan CalculateBackOffPeriod(DownloadClientStatus status)
+        {
+            var level = Math.Min(MaximumEscalationLevel, status.EscalationLevel);
+
+            return TimeSpan.FromSeconds(EscalationBackOff.Periods[level]);
+        }
     }
 }
```

- **F05** · rule (from `.claude/skills/provider-status/SKILL.md`): "each provider type (indexer, import list, download client, notification) gets a thin subclass, so a fix to shared behaviour goes in the base" · at `src/NzbDrone.Core/Download/DownloadClientStatusService.cs:22`: `protected override TimeSpan CalculateBackOffPeriod(DownloadClientStatus status)` · reason: The override copies the base class's CalculateBackOffPeriod line for line, which adds shared back-off behaviour to the per-provider subclass instead of keeping it thin and leaving that logic in ProviderStatusServiceBase.

## Change 6

```diff
diff --git a/src/NzbDrone.Core/Datastore/Migration/203_release_type.cs b/src/NzbDrone.Core/Datastore/Migration/203_release_type.cs
--- a/src/NzbDrone.Core/Datastore/Migration/203_release_type.cs
+++ b/src/NzbDrone.Core/Datastore/Migration/203_release_type.cs
@@ -12,7 +12,7 @@ namespace NzbDrone.Core.Datastore.Migration
     [Migration(203)]
     public class release_type : NzbDroneMigrationBase
     {
-        protected override void MainDbUpgrade()
+        public override void Up()
         {
             Alter.Table("Blocklist").AddColumn("ReleaseType").AsInt32().WithDefaultValue(0);
             Alter.Table("EpisodeFiles").AddColumn("ReleaseType").AsInt32().WithDefaultValue(0);
```

- **F06** · rule (from `.claude/skills/db-migrations/SKILL.md`): "puts its schema work in the MainDbUpgrade override (LogDbUpgrade for the log database) rather than overriding Up()." · at `src/NzbDrone.Core/Datastore/Migration/203_release_type.cs:15`: `public override void Up()` · reason: The migration overrides Up() directly instead of putting its schema work in the MainDbUpgrade override.

## Change 7

```diff
diff --git a/src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs b/src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs
--- a/src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs
+++ b/src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs
@@ -8,7 +8,7 @@ public class add_on_import_complete_to_notifications : NzbDroneMigrationBase
     {
         protected override void MainDbUpgrade()
         {
-            Alter.Table("Notifications").AddColumn("OnImportComplete").AsBoolean().WithDefaultValue(false);
+            Alter.Table("Notifications").AddColumn("OnImportComplete").AsBoolean().Nullable();
         }
     }
 }
```

- **F07** · rule (from `.claude/skills/db-migrations/SKILL.md`): "New columns are added with a default value (WithDefaultValue) so existing rows stay valid" · at `src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs:11`: `Alter.Table("Notifications").AddColumn("OnImportComplete").AsBoolean().Nullable();` · reason: The new column is added as Nullable() instead of with WithDefaultValue, so existing rows get no default value.

## Change 8

```diff
diff --git a/src/NzbDrone.Core/Notifications/Join/Join.cs b/src/NzbDrone.Core/Notifications/Join/Join.cs
--- a/src/NzbDrone.Core/Notifications/Join/Join.cs
+++ b/src/NzbDrone.Core/Notifications/Join/Join.cs
@@ -17,6 +17,8 @@ public Join(IJoinProxy proxy)
 
         public override string Link => "https://joaoapps.com/join/";
 
+        public new bool SupportsOnHealthRestored => true;
+
         public override void OnGrab(GrabMessage message)
         {
             _proxy.SendNotification(EPISODE_GRABBED_TITLE_BRANDED, message.Message, Settings);
```

- **F08** · rule (from `.claude/skills/notifications/SKILL.md`): "the SupportsOn* flags are derived by reflection from whether the hook is overridden, so never set them by hand." · at `src/NzbDrone.Core/Notifications/Join/Join.cs:20`: `public new bool SupportsOnHealthRestored => true;` · reason: The line hand-sets a SupportsOn* flag by hiding the base property with `new` instead of letting reflection derive it from an overridden hook.

## Change 9

```diff
diff --git a/src/NzbDrone.Core/DecisionEngine/Specifications/RawDiskSpecification.cs b/src/NzbDrone.Core/DecisionEngine/Specifications/RawDiskSpecification.cs
--- a/src/NzbDrone.Core/DecisionEngine/Specifications/RawDiskSpecification.cs
+++ b/src/NzbDrone.Core/DecisionEngine/Specifications/RawDiskSpecification.cs
@@ -53,7 +53,7 @@ public virtual DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, SearchC
             if (_dvdContainerTypes.Contains(subject.Release.Container.ToLower()))
             {
                 _logger.Debug("Release contains raw DVD, rejecting.");
-                return DownloadSpecDecision.Reject(DownloadRejectionReason.Raw, "Raw DVD release");
+                throw new System.InvalidOperationException("Raw DVD release");
             }
 
             if (_blurayContainerTypes.Contains(subject.Release.Container.ToLower()))
```

- **F09** · rule (from `.claude/skills/decision-engine/SKILL.md`): "returns DownloadSpecDecision.Accept() or DownloadSpecDecision.Reject(reason enum, message) rather than throwing or returning bools" · at `src/NzbDrone.Core/DecisionEngine/Specifications/RawDiskSpecification.cs:56`: `throw new System.InvalidOperationException("Raw DVD release");` · reason: The spec throws an exception to reject a release instead of returning DownloadSpecDecision.Reject(reason enum, message).

## Change 10

```diff
diff --git a/src/NzbDrone.Core/HealthCheck/Checks/ProxyCheck.cs b/src/NzbDrone.Core/HealthCheck/Checks/ProxyCheck.cs
--- a/src/NzbDrone.Core/HealthCheck/Checks/ProxyCheck.cs
+++ b/src/NzbDrone.Core/HealthCheck/Checks/ProxyCheck.cs
@@ -43,11 +43,7 @@ public override HealthCheck Check()
             {
                 return new HealthCheck(GetType(),
                     HealthCheckResult.Error,
-                    _localizationService.GetLocalizedString("ProxyResolveIpHealthCheckMessage", new Dictionary<string, object>
-                    {
-                        { "proxyHostName", _configService.ProxyHostname }
-                    }),
-                    "#proxy-failed-resolve-ip");
+                    $"Failed to resolve the IP Address for the Configured Proxy Host {_configService.ProxyHostname}");
             }
 
             var request = _cloudRequestBuilder.Create()
```

- **F10** · rule (from `.claude/skills/health-checks/SKILL.md`): "use localized messages plus a wiki anchor when failing" · at `src/NzbDrone.Core/HealthCheck/Checks/ProxyCheck.cs:46`: `$"Failed to resolve the IP Address for the Configured Proxy Host {_configService.ProxyHostname}");` · reason: The failing health check now uses a hardcoded English message and drops both the localized string and the wiki anchor.

## Change 11

```diff
diff --git a/src/NzbDrone.Core/Datastore/Migration/210_add_monitored_seasons_filter.cs b/src/NzbDrone.Core/Datastore/Migration/210_add_monitored_seasons_filter.cs
--- a/src/NzbDrone.Core/Datastore/Migration/210_add_monitored_seasons_filter.cs
+++ b/src/NzbDrone.Core/Datastore/Migration/210_add_monitored_seasons_filter.cs
@@ -8,7 +8,7 @@
 
 namespace NzbDrone.Core.Datastore.Migration
 {
-    [Migration(210)]
+    [Migration(260)]
     public class add_monitored_seasons_filter : NzbDroneMigrationBase
     {
         protected override void MainDbUpgrade()
```

- **F11** · rule (from `.claude/skills/db-migrations/SKILL.md`): "carries a [Migration(n)] attribute with the next unused version number" · at `src/NzbDrone.Core/Datastore/Migration/210_add_monitored_seasons_filter.cs:11`: `[Migration(260)]` · reason: The migration was renumbered from 210 to 260, but the highest existing migration is 215, so 260 is not the next unused version number.

## Change 12

```diff
diff --git a/src/NzbDrone.Core/Notifications/Join/JoinSettings.cs b/src/NzbDrone.Core/Notifications/Join/JoinSettings.cs
--- a/src/NzbDrone.Core/Notifications/Join/JoinSettings.cs
+++ b/src/NzbDrone.Core/Notifications/Join/JoinSettings.cs
@@ -28,7 +28,7 @@ public JoinSettings()
         [FieldDefinition(1, Label = "NotificationsJoinSettingsDeviceIds", HelpText = "NotificationsJoinSettingsDeviceIdsHelpText", Hidden = HiddenType.HiddenIfNotSet)]
         public string DeviceIds { get; set; }
 
-        [FieldDefinition(2, Label = "NotificationsJoinSettingsDeviceNames", HelpText = "NotificationsJoinSettingsDeviceNamesHelpText", HelpLink = "https://joaoapps.com/join/api/")]
+        [FieldDefinition(2, Label = "Device Names", HelpText = "Comma separated list of full or partial device names you'd like to send notifications to", HelpLink = "https://joaoapps.com/join/api/")]
         public string DeviceNames { get; set; }
 
         [FieldDefinition(3, Label = "NotificationsJoinSettingsNotificationPriority", Type = FieldType.Select, SelectOptions = typeof(JoinPriority))]
```

- **F12** · rule (from `.claude/skills/notifications/SKILL.md`): "expose fields via [FieldDefinition(order, Label=..., HelpText=...)] using localization keys" · at `src/NzbDrone.Core/Notifications/Join/JoinSettings.cs:31`: `[FieldDefinition(2, Label = "Device Names", HelpText = "Comma separated list of full or partial device names you'd like to send notifications to", HelpLink = "https://joaoapps.com/join/api/")]` · reason: The Label and HelpText are hardcoded English strings instead of localization keys.

## Change 13

```diff
diff --git a/src/NzbDrone.Core/Datastore/Migration/220_enable_season_pack_seeding_goal.cs b/src/NzbDrone.Core/Datastore/Migration/220_enable_season_pack_seeding_goal.cs
new file mode 100644
--- /dev/null
+++ b/src/NzbDrone.Core/Datastore/Migration/220_enable_season_pack_seeding_goal.cs
@@ -0,0 +1,66 @@
+using System.Collections.Generic;
+using System.Data;
+using System.Linq;
+using Dapper;
+using FluentMigrator;
+using Newtonsoft.Json.Linq;
+using NzbDrone.Common.Serializer;
+using NzbDrone.Core.Datastore.Migration.Framework;
+
+namespace NzbDrone.Core.Datastore.Migration
+{
+    [Migration(229)]
+    public class enable_season_pack_seeding_goal : NzbDroneMigrationBase
+    {
+        protected override void MainDbUpgrade()
+        {
+            Execute.WithConnection(SetSeasonPackSeedingGoal);
+        }
+
+        private void SetSeasonPackSeedingGoal(IDbConnection conn, IDbTransaction tran)
+        {
+            var updatedIndexers = new List<object>();
+
+            using var selectCommand = conn.CreateCommand();
+
+            selectCommand.Transaction = tran;
+            selectCommand.CommandText = "SELECT * FROM \"Indexers\"";
+
+            using var reader = selectCommand.ExecuteReader();
+
+            while (reader.Read())
+            {
+                var idIndex = reader.GetOrdinal("Id");
+                var settingsIndex = reader.GetOrdinal("Settings");
+
+                var id = reader.GetInt32(idIndex);
+                var settings = Json.Deserialize<Dictionary<string, object>>(reader.GetString(settingsIndex));
+
+                if (settings.TryGetValue("seedCriteria", out var seedCriteriaToken) && seedCriteriaToken is JObject seedCriteria)
+                {
+                    if (seedCriteria?["seasonPackSeedTime"] != null)
+                    {
+                        seedCriteria["seasonPackSeedGoal"] = 1;
+
+                        if (seedCriteria["seedRatio"] != null)
+                        {
+                            seedCriteria["seasonPackSeedRatio"] = seedCriteria["seedRatio"];
+                        }
+
+                        updatedIndexers.Add(new
+                        {
+                            Settings = settings.ToJson(),
+                            Id = id,
+                        });
+                    }
+                }
+            }
+
+            if (updatedIndexers.Any())
+            {
+                var updateSql = "UPDATE \"Indexers\" SET \"Settings\" = @Settings WHERE \"Id\" = @Id";
+                conn.Execute(updateSql, updatedIndexers, transaction: tran);
+            }
+        }
+    }
+}
diff --git a/src/NzbDrone.Core/Indexers/SeasonPackSeedGoal.cs b/src/NzbDrone.Core/Indexers/SeasonPackSeedGoal.cs
new file mode 100644
--- /dev/null
+++ b/src/NzbDrone.Core/Indexers/SeasonPackSeedGoal.cs
@@ -0,0 +1,11 @@
+using NzbDrone.Core.Annotations;
+
+namespace NzbDrone.Core.Indexers;
+
+public enum SeasonPackSeedGoal
+{
+    [FieldOption(Label = "IndexerSettingsSeasonPackSeedGoalUseStandardGoals")]
+    UseStandardSeedGoal = 0,
+    [FieldOption(Label = "IndexerSettingsSeasonPackSeedGoalUseSeasonPackGoals")]
+    UseSeasonPackSeedGoal = 1
+}
diff --git a/src/NzbDrone.Core/Indexers/SeedConfigProvider.cs b/src/NzbDrone.Core/Indexers/SeedConfigProvider.cs
--- a/src/NzbDrone.Core/Indexers/SeedConfigProvider.cs
+++ b/src/NzbDrone.Core/Indexers/SeedConfigProvider.cs
@@ -49,12 +49,16 @@ public TorrentSeedConfiguration GetSeedConfiguration(int indexerId, bool fullSea
                 return null;
             }
 
+            var useSeasonPackSeedGoal = (SeasonPackSeedGoal)seedCriteria.SeasonPackSeedGoal == SeasonPackSeedGoal.UseSeasonPackSeedGoal;
+
             var seedConfig = new TorrentSeedConfiguration
             {
-                Ratio = seedCriteria.SeedRatio
+                Ratio = (fullSeason && useSeasonPackSeedGoal)
+                    ? seedCriteria.SeasonPackSeedRatio
+                    : seedCriteria.SeedRatio
             };
 
-            var seedTime = fullSeason ? seedCriteria.SeasonPackSeedTime : seedCriteria.SeedTime;
+            var seedTime = (fullSeason && useSeasonPackSeedGoal) ? seedCriteria.SeasonPackSeedTime : seedCriteria.SeedTime;
             if (seedTime.HasValue)
             {
                 seedConfig.SeedTime = TimeSpan.FromMinutes(seedTime.Value);
diff --git a/src/NzbDrone.Core/Indexers/SeedCriteriaSettings.cs b/src/NzbDrone.Core/Indexers/SeedCriteriaSettings.cs
--- a/src/NzbDrone.Core/Indexers/SeedCriteriaSettings.cs
+++ b/src/NzbDrone.Core/Indexers/SeedCriteriaSettings.cs
@@ -17,6 +17,10 @@ public SeedCriteriaSettingsValidator(double seedRatioMinimum = 0.0, int seedTime
                 .When(c => c.SeedTime.HasValue)
                 .AsWarning().WithMessage("Should be greater than zero");
 
+            RuleFor(c => c.SeasonPackSeedRatio).GreaterThan(0.0)
+                .When(c => c.SeasonPackSeedRatio.HasValue)
+                .AsWarning().WithMessage("Should be greater than zero");
+
             RuleFor(c => c.SeasonPackSeedTime).GreaterThan(0)
                 .When(c => c.SeasonPackSeedTime.HasValue)
                 .AsWarning().WithMessage("Should be greater than zero");
@@ -27,6 +31,11 @@ public SeedCriteriaSettingsValidator(double seedRatioMinimum = 0.0, int seedTime
                     .When(c => c.SeedRatio > 0.0)
                     .AsWarning()
                     .WithMessage($"Under {seedRatioMinimum} leads to H&R");
+
+                RuleFor(c => c.SeasonPackSeedRatio).GreaterThanOrEqualTo(seedRatioMinimum)
+                    .When(c => c.SeasonPackSeedRatio > 0.0)
+                    .AsWarning()
+                    .WithMessage($"Under {seedRatioMinimum} leads to H&R");
             }
 
             if (seedTimeMinimum != 0)
@@ -55,7 +64,13 @@ public class SeedCriteriaSettings : PropertywiseEquatable<SeedCriteriaSettings>
         [FieldDefinition(1, Type = FieldType.Number, Label = "IndexerSettingsSeedTime", Unit = "minutes", HelpText = "IndexerSettingsSeedTimeHelpText", Advanced = true)]
         public int? SeedTime { get; set; }
 
-        [FieldDefinition(2, Type = FieldType.Number, Label = "Season-Pack Seed Time", Unit = "minutes", HelpText = "IndexerSettingsSeasonPackSeedTimeHelpText", Advanced = true)]
+        [FieldDefinition(2, Type = FieldType.Select, Label = "IndexerSettingsSeasonPackSeedGoal", SelectOptions = typeof(SeasonPackSeedGoal), HelpText = "IndexerSettingsSeasonPackSeedGoalHelpText", Advanced = true)]
+        public int SeasonPackSeedGoal { get; set; }
+
+        [FieldDefinition(3, Type = FieldType.Number, Label = "IndexerSettingsSeasonPackSeedRatio", HelpText = "IndexerSettingsSeasonPackSeedRatioHelpText", Advanced = true)]
+        public double? SeasonPackSeedRatio { get; set; }
+
+        [FieldDefinition(4, Type = FieldType.Number, Label = "IndexerSettingsSeasonPackSeedTime", Unit = "minutes", HelpText = "IndexerSettingsSeasonPackSeedTimeHelpText", Advanced = true)]
         public int? SeasonPackSeedTime { get; set; }
     }
 }
```

- **F13** · rule (from `.claude/skills/db-migrations/SKILL.md`): "carries a [Migration(n)] attribute with the next unused version number" · at `src/NzbDrone.Core/Datastore/Migration/220_enable_season_pack_seeding_goal.cs:12`: `[Migration(229)]` · reason: The attribute uses version 229, but the latest existing migration is 218 and the file is named 220, so 229 is neither the next unused number nor the file's own number.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "title": "D443 judge output (benchmark only)",
  "type": "object",
  "required": ["verdicts"],
  "additionalProperties": false,
  "properties": {
    "verdicts": {
      "type": "array",
      "items": {
        "type": "object",
        "required": ["finding", "verdict", "why"],
        "additionalProperties": false,
        "properties": {
          "finding": { "type": "string", "pattern": "^F[0-9]+$" },
          "verdict": { "type": "boolean" },
          "why": { "type": "string", "minLength": 1 }
        }
      }
    }
  }
}
```
