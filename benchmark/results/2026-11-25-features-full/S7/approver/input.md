You stand in for the developer who approves a feature's acceptance tests before anything is built (D426). A test writer
wrote them from the ticket below; code has already checked that each one fails today on its own assertion, for the
reason it names. What code can't tell, and what you judge, is whether these tests capture what the ticket asks for.

For each test, answer **keep** or **change**:

- **keep** when the test checks behaviour the ticket asks for, in a way that would pass once the feature is built as
  the ticket describes it.
- **change** when it checks something the ticket doesn't ask for, asks for less or more than the ticket, or pins a
  detail the ticket leaves open (an exact message, a name or format nobody asked for). Say plainly what should change,
  in one or two sentences a test writer can act on, **in the `change` field** (`why` says why).

Under `missing`, list anything the ticket clearly asks for that no test shows (leave it empty when nothing is missing).

**Where the value goes (D458).** The tests come with a list of the places the code graph says the ticket's value
reaches, and the test writer's answer for each: the test that shows it, or why it's "not needed". Read the "not needed"
answers. A place the feature must also change for the ticket to work, waved off as not needed, is missing: list it under
`missing`, saying what should be shown there (example: the ticket says prices keep two decimals; a test shows the cart
total keeps them, but the place that writes the total onto the invoice is "not needed": list "a test that the invoice
total keeps two decimals"). A place that truly doesn't touch what the ticket asks for stays as it is.
Judge from the ticket and the tests only: you have no tools, and nothing else is shown to you. Don't ask questions;
answer every test by its number, once. Return your answer as your structured output.

# The ticket: FEAT-7

## Summary

````text
Improve path validation when handling paths from different OSes
````

## Description

````text

````

# The acceptance tests

# Acceptance tests for FEAT-7 (written)

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `PathExtensions.WindowsPathWithDriveRegex` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:148`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_drive_paths_on_any_os`
- **V2** `OsInfo.IsNotWindows` (`src/NzbDrone.Common/EnvironmentInfo/OsInfo.cs:14`): the data the starting point holds. **Answer:** test 3 `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.is_path_valid_should_accept_posix_and_windows_paths_together_on_any_os`
- **V3** `OsPath.IsValid` (`src/NzbDrone.Common/Disk/OsPath.cs:165`): the data the starting point holds. **Answer:** test 4 `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.ospath_is_valid_should_accept_windows_paths_on_any_os`
- **V4** `PathExtensions.IsPathValid` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:150`): reads `PathExtensions.WindowsPathWithDriveRegex`. **Answer:** test 2 `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_unc_paths_on_any_os`
- **V5** `AppFolderFactory.RemovePidFile` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderFactory.cs:215`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Removes a pid file based on the OS; unrelated to path validity.
- **V6** `AppFolderInfo.ctor` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderInfo.cs:23`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Chooses app data folder by OS; not about validating foreign paths.
- **V7** `PathExtensions.GetActualCasing` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:194`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Casing lookup only; not part of validation.
- **V8** `NzbDroneLogger.Register` (`src/NzbDrone.Common/Instrumentation/NzbDroneLogger.cs:25`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Logger setup by OS; unrelated.
- **V9** `RuntimeInfo.IsAdmin` (`src/NzbDrone.Common/EnvironmentInfo/RuntimeInfo.cs:62`): is worked out from `OsInfo.IsNotWindows`. **Answer:** not needed: Admin check by OS; unrelated.
- **V10** `mediainfo_to_ffmpeg.MigrateLanguages` (`src/NzbDrone.Core/Datastore/Migration/163_mediainfo_to_ffmpeg.cs:744`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Migration choosing ffmpeg behaviour by OS; unrelated.
- **V11** `Sabnzbd.ValidatePath` (`src/NzbDrone.Core/Download/Clients/Sabnzbd/Sabnzbd.cs:519`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Download client path check by OS; not the shared validator.
- **V12** `CompletedDownloadService.ValidatePath` (`src/NzbDrone.Core/Download/CompletedDownloadService.cs:254`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Download path check by OS; not the shared validator.
- **V13** `NotUnpackingSpecification.IsSatisfiedBy` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/NotUnpackingSpecification.cs:26`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Unpack check by OS; unrelated.
- **V14** `MediaFileAttributeService.SetFolderPermissions` (`src/NzbDrone.Core/MediaFiles/MediaFileAttributeService.cs:61`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Folder permissions by OS; unrelated.
- **V15** `UpdateEpisodeFileService.ChangeFileDateToLocalAirDate` (`src/NzbDrone.Core/MediaFiles/UpdateEpisodeFileService.cs:82`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: File date by OS; unrelated.
- **V16** `InstallUpdateService.InstallUpdate` (`src/NzbDrone.Core/Update/InstallUpdateService.cs:82`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Update/InstallUpdateService.cs:120`). **Answer:** not needed: Update install by OS; unrelated.
- **V17** `FirewallAdapter.IsFirewallEnabled` (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:89`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ reflection: Activator.CreateInstance (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:99`). **Answer:** not needed: Firewall check by OS; unrelated.
- **V18** `RootFolderService.AllWithUnmappedFolders` (`src/NzbDrone.Core/RootFolders/RootFolderService.cs:66`): calls `PathExtensions.IsPathValid`, and gets what it returns; leaves the app here: reads the table `RootFolders` (the value may be in the query). **Answer:** not needed: Only consumes IsPathValid's result, which the unit tests already cover.
- **V19** `SkyHookProxy.GetSeriesInfo` (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:42`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `IProvideSeriesInfo.GetSeriesInfo`); leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:52`). **Answer:** not needed: Downstream metadata fetch; does not use the path.
- **V20** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:57`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Downstream series lookup; path validity is not changed here.
- **V21** `SeriesService.UpdateSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:182`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.UpdateSeries`); leaves the app here: saves to the table `Series`. **Answer:** not needed: Downstream series save; not affected.
- **V22** `ServiceCollectionExtensions.AutoAddServices` (`src/NzbDrone.Common/Composition/Extensions.cs:23`): `UpdateApp.Main` calls it with the value; leaves the app here: ❓ reflection: Assembly.GetTypes (`src/NzbDrone.Common/Composition/Extensions.cs:35`). **Answer:** not needed: Composition scan; unrelated.
- **V23** `CommandQueueManager.Push` (`src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:100`): `InstallUpdateService.Execute` calls it with the value (through `IManageCommandQueue.Push`); leaves the app here: saves to the table `Commands`. **Answer:** not needed: Command queue push; unrelated.
- **V24** `EpisodeService.DeleteMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:213`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.DeleteMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode deletion; unrelated.
- **V25** `EpisodeService.InsertMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:203`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.InsertMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode insertion; unrelated.

## 1. unit: `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_drive_paths_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Core.Test/Validation/CrossOsPathValidationFixture.cs` line 16: `path.IsPathValid().Should().BeTrue();`
- **Why this level:** IsPathValid is a pure rule decided by one extension method.
- **Fails today with:** "Expected path.IsPathValid() to be true, but found False."

## 2. unit: `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_unc_paths_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Core.Test/Validation/CrossOsPathValidationFixture.cs` line 23: `path.IsPathValid().Should().BeTrue();`
- **Why this level:** Neighbouring input (UNC form) of the same pure validation rule.
- **Fails today with:** "Expected path.IsPathValid() to be true, but found False."

## 3. unit: `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.is_path_valid_should_accept_posix_and_windows_paths_together_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Core.Test/Validation/CrossOsPathValidationFixture.cs` line 31: `path.IsPathValid().Should().BeTrue();`
- **Why this level:** Both OS forms must be accepted together by the same rule.
- **Fails today with:** "Expected path.IsPathValid() to be true, but found False."

## 4. unit: `NzbDrone.Core.Test.Validation.CrossOsPathValidationFixture.ospath_is_valid_should_accept_windows_paths_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Core.Test/Validation/CrossOsPathValidationFixture.cs` line 38: `new OsPath(path).IsValid.Should().BeTrue();`
- **Why this level:** OsPath.IsValid delegates to IsPathValid; a single class decides it.
- **Fails today with:** "Expected boolean to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/Validation/CrossOsPathValidationFixture.cs b/src/NzbDrone.Core.Test/Validation/CrossOsPathValidationFixture.cs
new file mode 100644
index 0000000..03486cd
--- /dev/null
+++ b/src/NzbDrone.Core.Test/Validation/CrossOsPathValidationFixture.cs
@@ -0,0 +1,41 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Disk;
+using NzbDrone.Common.Extensions;
+using NzbDrone.Test.Common;
+
+namespace NzbDrone.Core.Test.Validation
+{
+    [TestFixture]
+    public class CrossOsPathValidationFixture : TestBase
+    {
+        [TestCase(@"C:\Downloads\TV")]
+        [TestCase(@"d:\media")]
+        public void is_path_valid_should_accept_windows_drive_paths_on_any_os(string path)
+        {
+            path.IsPathValid().Should().BeTrue();
+        }
+
+        [TestCase(@"\\server\share\TV")]
+        [TestCase(@"\\nas\media")]
+        public void is_path_valid_should_accept_windows_unc_paths_on_any_os(string path)
+        {
+            path.IsPathValid().Should().BeTrue();
+        }
+
+        [TestCase("/mnt/media/tv")]
+        [TestCase(@"C:\Downloads\TV")]
+        [TestCase(@"\\server\share")]
+        public void is_path_valid_should_accept_posix_and_windows_paths_together_on_any_os(string path)
+        {
+            path.IsPathValid().Should().BeTrue();
+        }
+
+        [TestCase(@"C:\Downloads\TV")]
+        [TestCase(@"\\server\share\TV")]
+        public void ospath_is_valid_should_accept_windows_paths_on_any_os(string path)
+        {
+            new OsPath(path).IsValid.Should().BeTrue();
+        }
+    }
+}
````
