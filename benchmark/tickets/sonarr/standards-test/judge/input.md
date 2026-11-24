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

# The changes and their findings

## Change 1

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

- **F01** · rule (from `.claude/skills/db-migrations/SKILL.md`): "New columns are added with a default value (WithDefaultValue) so existing rows stay valid" · at `src/NzbDrone.Core/Datastore/Migration/209_add_on_import_complete_to_notifications.cs:11`: `Alter.Table("Notifications").AddColumn("OnImportComplete").AsBoolean().Nullable();` · reason: The new column is added as Nullable() instead of with WithDefaultValue(false), so existing rows get NULL rather than a default value.

## Change 2

```diff
diff --git a/src/NzbDrone.Core/Notifications/NotificationBase.cs b/src/NzbDrone.Core/Notifications/NotificationBase.cs
--- a/src/NzbDrone.Core/Notifications/NotificationBase.cs
+++ b/src/NzbDrone.Core/Notifications/NotificationBase.cs
@@ -93,7 +93,7 @@ public virtual void ProcessQueue()
         {
         }
 
-        public bool SupportsOnGrab => HasConcreteImplementation("OnGrab");
+        public bool SupportsOnGrab => true;
         public bool SupportsOnRename => HasConcreteImplementation("OnRename");
         public bool SupportsOnDownload => HasConcreteImplementation("OnDownload");
         public bool SupportsOnUpgrade => SupportsOnDownload;
```

- **F02** · rule (from `.claude/skills/notifications/SKILL.md`): "the SupportsOn* flags are derived by reflection from whether the hook is overridden, so never set them by hand." · at `src/NzbDrone.Core/Notifications/NotificationBase.cs:96`: `public bool SupportsOnGrab => true;` · reason: SupportsOnGrab is hard-coded to true instead of being derived with HasConcreteImplementation("OnGrab"), so it is set by hand.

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
