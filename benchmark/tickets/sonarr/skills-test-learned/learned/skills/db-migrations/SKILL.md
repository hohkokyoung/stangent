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
