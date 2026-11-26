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

1. Should a Windows-style path (e.g. C:\TV or \\server\share) count as valid when Sonarr runs on Linux/macOS, and a POSIX path (e.g. /mnt/tv) count as valid when running on Windows, for IsPathValid, PathValidator and OsPath.IsValid?
   - Proposed: Yes: IsPathValid accepts Windows drive and UNC paths on any OS, and POSIX absolute paths on any OS.
   - About: “Improve path validation when handling paths from different OSes”
2. Which paths should still be invalid after the change (e.g. relative paths, empty strings, a drive path without a separator like 'C:', paths with illegal characters)?
   - Proposed: Relative paths, empty/whitespace strings and paths with a bare drive letter and no separator stay invalid on every OS.
   - About: “Improve path validation when handling paths from different OSes”
3. Is the change limited to validation (IsPathValid, PathValidator, OsPath.IsValid), or should it also change behaviour such as the FileSystem API or RootFolderService when given another OS's paths?
   - Proposed: Limited to validation: IsPathValid, PathValidator and OsPath.IsValid; other callers just get the new result.
   - About: “Improve path validation when handling paths from different OSes”

Reply in a comment, one line per answer: `Answer 1: yes` takes the proposed answer, `Answer 1: <your answer>` gives your own, and `Answers: yes to all` takes every proposal. Any other reply is read as your answer in your own words.

````

### Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (comment bench-a1)

````text
Answer 1: Partly. The proposed answer is wrong for the default case. IsPathValid now takes a validation type. With AnyOs, Windows paths (C:\TV, \\server\share) and POSIX paths (/mnt/tv) are all valid on any OS. With CurrentOs, which PathValidator, OsPath.IsValid and the disk code use, validation is unchanged: Windows paths stay invalid on Linux and POSIX paths on Windows. Only CleanFilePath uses AnyOs.
Answer 2: Under AnyOs, still invalid: null, empty or whitespace strings, paths with illegal characters, relative paths like tv/show, and 'C:' or 'C:/x' (drive letters need a backslash after the colon, as in C:\). Valid means starts with / or \, or a letter, colon, backslash. Under CurrentOs, the other OS's style is invalid too. The proposed answer is right but incomplete.
Answer 3: Not limited to validation. IsPathValid and IsValidPath gain a required type argument, and every existing caller passes CurrentOs, so FileSystem, RootFolderService, PathValidator, FolderValidator and OsPath.IsValid behave as before. The one behaviour change is CleanFilePath, which validates with AnyOs. It now treats a \\ UNC path as UNC on any OS, unless it contains a forward slash.

````

# The acceptance tests

# Acceptance tests for FEAT-7 (written)

Written from the answers in the ticket's Jira comments bench-a1, by Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (D471).

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `PathExtensions.WindowsPathWithDriveRegex` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:148`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_on_any_os`
- **V2** `OsInfo.IsNotWindows` (`src/NzbDrone.Common/EnvironmentInfo/OsInfo.cs:14`): the data the starting point holds. **Answer:** not needed: OS check inside IsPathValid; CurrentOs behaviour stays unchanged per the developer, and CleanFilePath tests cover the AnyOs path.
- **V3** `OsPath.IsValid` (`src/NzbDrone.Common/Disk/OsPath.cs:165`): the data the starting point holds. **Answer:** not needed: OsPath.IsValid passes CurrentOs, so its behaviour is unchanged; the code already passes for existing tests and can't fail today.
- **V4** `PathExtensions.IsPathValid` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:150`): reads `PathExtensions.WindowsPathWithDriveRegex`. **Answer:** test 3 `NzbDrone.Core.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_unc_path_on_any_os`
- **V5** `AppFolderFactory.RemovePidFile` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderFactory.cs:215`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Only checks IsNotWindows to remove a pid file; unrelated to path validation.
- **V6** `AppFolderInfo.ctor` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderInfo.cs:23`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Only checks IsNotWindows for app folder setup; unrelated to path validation.
- **V7** `PathExtensions.GetActualCasing` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:194`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Reads IsNotWindows for casing lookup; not affected by validation type.
- **V8** `NzbDroneLogger.Register` (`src/NzbDrone.Common/Instrumentation/NzbDroneLogger.cs:25`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Logger registration checks OS only; unrelated.
- **V9** `RuntimeInfo.IsAdmin` (`src/NzbDrone.Common/EnvironmentInfo/RuntimeInfo.cs:62`): is worked out from `OsInfo.IsNotWindows`. **Answer:** not needed: Admin detection by OS; unrelated.
- **V10** `mediainfo_to_ffmpeg.MigrateLanguages` (`src/NzbDrone.Core/Datastore/Migration/163_mediainfo_to_ffmpeg.cs:744`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Migration reads OS flag; unrelated.
- **V11** `Sabnzbd.ValidatePath` (`src/NzbDrone.Core/Download/Clients/Sabnzbd/Sabnzbd.cs:519`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Callers pass CurrentOs and behave as before.
- **V12** `CompletedDownloadService.ValidatePath` (`src/NzbDrone.Core/Download/CompletedDownloadService.cs:254`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Callers pass CurrentOs and behave as before.
- **V13** `NotUnpackingSpecification.IsSatisfiedBy` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/NotUnpackingSpecification.cs:26`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Reads OS flag for unpack check; unchanged.
- **V14** `MediaFileAttributeService.SetFolderPermissions` (`src/NzbDrone.Core/MediaFiles/MediaFileAttributeService.cs:61`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Permissions by OS; unrelated.
- **V15** `UpdateEpisodeFileService.ChangeFileDateToLocalAirDate` (`src/NzbDrone.Core/MediaFiles/UpdateEpisodeFileService.cs:82`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: File date by OS; unrelated.
- **V16** `InstallUpdateService.InstallUpdate` (`src/NzbDrone.Core/Update/InstallUpdateService.cs:82`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Update/InstallUpdateService.cs:120`). **Answer:** not needed: Update install branches on OS; unrelated.
- **V17** `FirewallAdapter.IsFirewallEnabled` (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:89`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ reflection: Activator.CreateInstance (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:99`). **Answer:** not needed: Firewall check by OS; unrelated.
- **V18** `RootFolderService.AllWithUnmappedFolders` (`src/NzbDrone.Core/RootFolders/RootFolderService.cs:66`): calls `PathExtensions.IsPathValid`, and gets what it returns; leaves the app here: reads the table `RootFolders` (the value may be in the query). **Answer:** not needed: RootFolderService passes CurrentOs and behaves as before, so no change to test.
- **V19** `SkyHookProxy.GetSeriesInfo` (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:42`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `IProvideSeriesInfo.GetSeriesInfo`); leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:52`). **Answer:** not needed: Metadata fetch; does not touch path validation.
- **V20** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:57`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup; does not touch path validation.
- **V21** `SeriesService.UpdateSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:182`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.UpdateSeries`); leaves the app here: saves to the table `Series`. **Answer:** not needed: Series save; does not touch path validation.
- **V22** `ServiceCollectionExtensions.AutoAddServices` (`src/NzbDrone.Common/Composition/Extensions.cs:23`): `UpdateApp.Main` calls it with the value; leaves the app here: ❓ reflection: Assembly.GetTypes (`src/NzbDrone.Common/Composition/Extensions.cs:35`). **Answer:** not needed: Service registration; unrelated.
- **V23** `CommandQueueManager.Push` (`src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:100`): `InstallUpdateService.Execute` calls it with the value (through `IManageCommandQueue.Push`); leaves the app here: saves to the table `Commands`. **Answer:** not needed: Command queue; unrelated.
- **V24** `EpisodeService.DeleteMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:213`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.DeleteMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode deletion; unrelated.
- **V25** `EpisodeService.InsertMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:203`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.InsertMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode insert; unrelated.

## 1. unit: `NzbDrone.Core.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_on_any_os`

- **Shows:** "Under AnyOs, still invalid: null, empty or whitespace strings, paths with illegal characters, relative paths like tv/show, and 'C:' or 'C:/x' (drive letters need a backslash after the colon, as in C:\). Valid means starts with / or \, or a letter, colon, backslash."
- **Where:** `src/NzbDrone.Core.Test/CrossOsCleanFilePathFixture.cs` line 16: `action.Should().NotThrow();`
- **Why this level:** CleanFilePath is the one caller using AnyOs, and one function decides whether it accepts the path.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [C:\TV] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"
- **The only test of this criterion, because:** Not a different test; paired with the trailing-slash drive test.

## 2. unit: `NzbDrone.Core.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_with_trailing_slash_on_any_os`

- **Shows:** "Under AnyOs, still invalid: null, empty or whitespace strings, paths with illegal characters, relative paths like tv/show, and 'C:' or 'C:/x' (drive letters need a backslash after the colon, as in C:\). Valid means starts with / or \, or a letter, colon, backslash."
- **Where:** `src/NzbDrone.Core.Test/CrossOsCleanFilePathFixture.cs` line 24: `action.Should().NotThrow();`
- **Why this level:** Same rule on a neighbouring input: a drive path with a trailing separator, on any OS.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [D:\Media\Shows\] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"

## 3. unit: `NzbDrone.Core.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_unc_path_on_any_os`

- **Shows:** "It now treats a \\ UNC path as UNC on any OS, unless it contains a forward slash."
- **Where:** `src/NzbDrone.Core.Test/CrossOsCleanFilePathFixture.cs` line 32: `action.Should().NotThrow();`
- **Why this level:** A single function (CleanFilePath) decides this, so a unit test shows it.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [\\server\share\TV] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"

## 4. unit: `NzbDrone.Core.Test.CrossOsCleanFilePathFixture.clean_file_path_should_keep_unc_prefix_on_any_os`

- **Shows:** "It now treats a \\ UNC path as UNC on any OS, unless it contains a forward slash."
- **Where:** `src/NzbDrone.Core.Test/CrossOsCleanFilePathFixture.cs` line 40: `func.Should().NotThrow().Which.Should().StartWith(@"\\");`
- **Why this level:** Same rule: the result keeps the UNC prefix rather than being trimmed to a plain path.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [\\server\share] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/CrossOsCleanFilePathFixture.cs b/src/NzbDrone.Core.Test/CrossOsCleanFilePathFixture.cs
new file mode 100644
index 0000000..068c955
--- /dev/null
+++ b/src/NzbDrone.Core.Test/CrossOsCleanFilePathFixture.cs
@@ -0,0 +1,43 @@
+using System;
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Extensions;
+
+namespace NzbDrone.Core.Test
+{
+    [TestFixture]
+    public class CrossOsCleanFilePathFixture
+    {
+        [Test]
+        public void clean_file_path_should_accept_windows_drive_path_on_any_os()
+        {
+            Action action = () => @"C:\TV".CleanFilePath();
+
+            action.Should().NotThrow();
+        }
+
+        [Test]
+        public void clean_file_path_should_accept_windows_drive_path_with_trailing_slash_on_any_os()
+        {
+            Action action = () => @"D:\Media\Shows\".CleanFilePath();
+
+            action.Should().NotThrow();
+        }
+
+        [Test]
+        public void clean_file_path_should_accept_windows_unc_path_on_any_os()
+        {
+            Action action = () => @"\\server\share\TV".CleanFilePath();
+
+            action.Should().NotThrow();
+        }
+
+        [Test]
+        public void clean_file_path_should_keep_unc_prefix_on_any_os()
+        {
+            Func<string> func = () => @"\\server\share".CleanFilePath();
+
+            func.Should().NotThrow().Which.Should().StartWith(@"\\");
+        }
+    }
+}
````
