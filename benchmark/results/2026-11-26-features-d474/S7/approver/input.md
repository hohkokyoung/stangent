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

## Comments

### approver stand-in (benchmark/features, D471) (comment bench-q1)

````text
**Before acceptance tests can be written for FEAT-7, the test writer needs these answered.** The ticket doesn't say, so each question has a proposed answer.

1. Should a Windows-style path (drive letter like C:\TV, or UNC like \\server\share) be accepted as valid by IsPathValid / PathValidator / OsPath.IsValid when running on Linux/macOS?
   - Proposed: Yes: Windows drive and UNC paths are valid on any OS.
   - About: “Improve path validation when handling paths from different OSes”
2. Should POSIX-style paths (like /mnt/tv) be accepted as valid when running on Windows?
   - Proposed: Yes: POSIX absolute paths are valid on any OS.
   - About: “Improve path validation when handling paths from different OSes”
3. Should relative paths, empty paths, and paths with invalid forms (e.g. a drive letter without a separator, or 'C:' alone) still be rejected on every OS?
   - Proposed: Yes: relative, empty and malformed paths stay invalid on all OSes.
   - About: “Improve path validation when handling paths from different OSes”

Reply in a comment, one line per answer: `Answer 1: yes` takes the proposed answer, `Answer 1: <your answer>` gives your own, and `Answers: yes to all` takes every proposal. Any other reply is read as your answer in your own words.

````

### Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (comment bench-a1)

````text
Answer 1: Not by default. The default mode (PathValidationType.CurrentOs, used by IsPathValid, PathValidator and OsPath.IsValid) is still per-OS, so on Linux/macOS C:\TV and \\server\share are invalid. They are accepted only when the caller passes PathValidationType.AnyOs, which CleanFilePath uses. Proposed answer is wrong for the default.
Answer 2: Not by default. On Windows, /mnt/tv is still invalid under CurrentOs, because Windows only accepts a leading backslash or a drive letter plus backslash. Under AnyOs it is valid, since a path passes if it is valid for either Windows or non-Windows. Proposed answer is wrong for the default.
Answer 3: Yes. Relative paths, empty or whitespace paths, and paths with invalid characters are rejected in both modes. 'C:' alone or 'C:foo' with no backslash after the drive is invalid, as is a relative path like 'tv/shows'. A path is valid only if it starts with '/' (POSIX), or with a backslash or a letter, colon and backslash (Windows).

````

# The acceptance tests

# Acceptance tests for FEAT-7 (written)

Written from the answers in the ticket's Jira comments bench-a1, by Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (D471).

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `PathExtensions.WindowsPathWithDriveRegex` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:148`): the data the starting point holds. **Answer:** not needed: The drive-letter regex is only reached through IsPathValid (V4), which the CleanFilePath tests cover.
- **V2** `OsInfo.IsNotWindows` (`src/NzbDrone.Common/EnvironmentInfo/OsInfo.cs:14`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.ValidationTests.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_on_any_os`
- **V3** `OsPath.IsValid` (`src/NzbDrone.Common/Disk/OsPath.cs:165`): the data the starting point holds. **Answer:** not needed: OsPath.IsValid keeps the per-OS CurrentOs default, which the developer confirmed is unchanged, so there is nothing new to fail today.
- **V4** `PathExtensions.IsPathValid` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:150`): reads `PathExtensions.WindowsPathWithDriveRegex`. **Answer:** test 2 `NzbDrone.Core.Test.ValidationTests.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_unc_path_on_any_os`
- **V5** `AppFolderFactory.RemovePidFile` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderFactory.cs:215`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Only decides whether to remove a pid file by OS; unrelated to path validity.
- **V6** `AppFolderInfo.ctor` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderInfo.cs:23`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Only chooses app-data folder by OS; unrelated to path validity.
- **V7** `PathExtensions.GetActualCasing` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:194`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Casing lookup by OS; not part of path validity.
- **V8** `NzbDroneLogger.Register` (`src/NzbDrone.Common/Instrumentation/NzbDroneLogger.cs:25`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Logger setup by OS; unrelated.
- **V9** `RuntimeInfo.IsAdmin` (`src/NzbDrone.Common/EnvironmentInfo/RuntimeInfo.cs:62`): is worked out from `OsInfo.IsNotWindows`. **Answer:** not needed: Admin check by OS; unrelated.
- **V10** `mediainfo_to_ffmpeg.MigrateLanguages` (`src/NzbDrone.Core/Datastore/Migration/163_mediainfo_to_ffmpeg.cs:744`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Old DB migration reading OS; unrelated.
- **V11** `Sabnzbd.ValidatePath` (`src/NzbDrone.Core/Download/Clients/Sabnzbd/Sabnzbd.cs:519`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Reads OS to choose a path-mapping rule; keeps the default CurrentOs validation.
- **V12** `CompletedDownloadService.ValidatePath` (`src/NzbDrone.Core/Download/CompletedDownloadService.cs:254`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Reads OS for download path check; keeps the default CurrentOs validation.
- **V13** `NotUnpackingSpecification.IsSatisfiedBy` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/NotUnpackingSpecification.cs:26`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Unpacking check by OS; unrelated.
- **V14** `MediaFileAttributeService.SetFolderPermissions` (`src/NzbDrone.Core/MediaFiles/MediaFileAttributeService.cs:61`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Folder permissions by OS; unrelated.
- **V15** `UpdateEpisodeFileService.ChangeFileDateToLocalAirDate` (`src/NzbDrone.Core/MediaFiles/UpdateEpisodeFileService.cs:82`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: File date change by OS; unrelated.
- **V16** `InstallUpdateService.InstallUpdate` (`src/NzbDrone.Core/Update/InstallUpdateService.cs:82`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Update/InstallUpdateService.cs:120`). **Answer:** not needed: Update install by OS; unrelated.
- **V17** `FirewallAdapter.IsFirewallEnabled` (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:89`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ reflection: Activator.CreateInstance (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:99`). **Answer:** not needed: Firewall check by OS; unrelated.
- **V18** `RootFolderService.AllWithUnmappedFolders` (`src/NzbDrone.Core/RootFolders/RootFolderService.cs:66`): calls `PathExtensions.IsPathValid`, and gets what it returns; leaves the app here: reads the table `RootFolders` (the value may be in the query). **Answer:** not needed: Uses IsPathValid with the default CurrentOs, which is unchanged.
- **V19** `SkyHookProxy.GetSeriesInfo` (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:42`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `IProvideSeriesInfo.GetSeriesInfo`); leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:52`). **Answer:** not needed: Series metadata lookup; the path is not involved.
- **V20** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:57`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series read; path validity not involved.
- **V21** `SeriesService.UpdateSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:182`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.UpdateSeries`); leaves the app here: saves to the table `Series`. **Answer:** not needed: Series save; path validity not involved.
- **V22** `ServiceCollectionExtensions.AutoAddServices` (`src/NzbDrone.Common/Composition/Extensions.cs:23`): `UpdateApp.Main` calls it with the value; leaves the app here: ❓ reflection: Assembly.GetTypes (`src/NzbDrone.Common/Composition/Extensions.cs:35`). **Answer:** not needed: Service registration; unrelated.
- **V23** `CommandQueueManager.Push` (`src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:100`): `InstallUpdateService.Execute` calls it with the value (through `IManageCommandQueue.Push`); leaves the app here: saves to the table `Commands`. **Answer:** not needed: Command queue; unrelated.
- **V24** `EpisodeService.DeleteMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:213`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.DeleteMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode delete; unrelated.
- **V25** `EpisodeService.InsertMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:203`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.InsertMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode insert; unrelated.

## 1. unit: `NzbDrone.Core.Test.ValidationTests.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Core.Test/ValidationTests/CrossOsCleanFilePathFixture.cs` line 17: `action.Should().NotThrow();`
- **Why this level:** A path rule decided by one function (CleanFilePath, the caller that uses AnyOs); no endpoint or storage involved.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [C:\TV] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"
- **The only test of this criterion, because:** Only the drive-letter form is covered here; the UNC form is its own test under the same criterion, which is the neighbouring input.

## 2. unit: `NzbDrone.Core.Test.ValidationTests.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_unc_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Core.Test/ValidationTests/CrossOsCleanFilePathFixture.cs` line 27: `action.Should().NotThrow();`
- **Why this level:** A path rule decided by one function (CleanFilePath with AnyOs); UNC variation of the drive-letter case.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [\\server\share] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ValidationTests/CrossOsCleanFilePathFixture.cs b/src/NzbDrone.Core.Test/ValidationTests/CrossOsCleanFilePathFixture.cs
new file mode 100644
index 0000000..6aafca2
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ValidationTests/CrossOsCleanFilePathFixture.cs
@@ -0,0 +1,31 @@
+using System;
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Extensions;
+
+namespace NzbDrone.Core.Test.ValidationTests
+{
+    [TestFixture]
+    public class CrossOsCleanFilePathFixture
+    {
+        [Test]
+        public void clean_file_path_should_accept_windows_drive_path_on_any_os()
+        {
+            var result = string.Empty;
+            Action action = () => result = @"C:\TV".CleanFilePath();
+
+            action.Should().NotThrow();
+            result.Should().Contain("TV");
+        }
+
+        [Test]
+        public void clean_file_path_should_accept_windows_unc_path_on_any_os()
+        {
+            var result = string.Empty;
+            Action action = () => result = @"\\server\share".CleanFilePath();
+
+            action.Should().NotThrow();
+            result.Should().Contain("share");
+        }
+    }
+}
````
