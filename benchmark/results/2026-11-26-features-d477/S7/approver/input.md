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

1. Which cross-OS path forms should IsPathValid accept on every OS: Windows drive paths (C:\TV) and UNC paths (\\server\share) on Linux/macOS, and POSIX absolute paths (/mnt/tv) on Windows?
   - Proposed: Yes: Windows drive and UNC paths are valid on any OS, and POSIX absolute paths like /mnt/tv are valid on any OS.
   - About: “Improve path validation when handling paths from different OSes”
2. Should relative paths (tv/shows), empty paths, and paths with invalid characters or ending in a space still be refused on every OS?
   - Proposed: Yes, relative, empty and malformed paths stay invalid on all OSes.
   - About: “Improve path validation when handling paths from different OSes”
3. Is the change limited to PathExtensions.IsPathValid and OsPath.IsValid, or should callers such as RootFolderService and the FileSystem endpoint also behave differently for foreign-OS paths?
   - Proposed: Limited to IsPathValid and OsPath.IsValid; callers just use the new result.
   - About: “Improve path validation when handling paths from different OSes”

Reply in a comment, one line per answer: `Answer 1: yes` takes the proposed answer, `Answer 1: <your answer>` gives your own, and `Answers: yes to all` takes every proposal. Any other reply is read as your answer in your own words.

````

### Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (comment bench-a1)

````text
Answer 1: Partly. IsPathValid now takes a validation type: AnyOs accepts both Windows (C:\TV, \\server\share) and POSIX (/mnt/tv) forms on every OS. But CurrentOs keeps the old per-OS rule: only Windows forms on Windows, only /-rooted on Linux/macOS. So cross-OS acceptance applies only with AnyOs.
Answer 2: Yes. Under both CurrentOs and AnyOs, empty/whitespace paths and paths with invalid characters are invalid. Relative paths like tv/shows are invalid since they neither start with / or \ nor match a drive letter plus backslash. Trailing-space handling is unchanged from before, not newly added; I'm not certain it is tested.
Answer 3: Not quite. The change adds a PathValidationType parameter (CurrentOs, AnyOs) to IsPathValid and Ensure IsValidPath. OsPath.IsValid, RootFolderService, FileSystem lookup, validators and disk providers all pass CurrentOs, so their behavior is unchanged. Only CleanFilePath uses AnyOs, and it now handles UNC paths on non-Windows too.

````

# The acceptance tests

# Acceptance tests for FEAT-7 (written)

Written from the answers in the ticket's Jira comments bench-a1, by Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key) (D471).

No browser level here for this code.

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `PathExtensions.WindowsPathWithDriveRegex` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:148`): the data the starting point holds. **Answer:** not needed: The drive-letter regex is already used for Windows forms; the change only makes it apply on every OS, which the drive path tests cover through V4.
- **V2** `OsInfo.IsNotWindows` (`src/NzbDrone.Common/EnvironmentInfo/OsInfo.cs:14`): the data the starting point holds. **Answer:** not needed: OsInfo.IsNotWindows is read by many unrelated callers; the ticket's change only stops IsPathValid depending on it for AnyOs.
- **V3** `OsPath.IsValid` (`src/NzbDrone.Common/Disk/OsPath.cs:165`): the data the starting point holds. **Answer:** not needed: The developer said OsPath.IsValid keeps the CurrentOs rule, so its behaviour is unchanged.
- **V4** `PathExtensions.IsPathValid` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:150`): reads `PathExtensions.WindowsPathWithDriveRegex`. **Answer:** test 1 `NzbDrone.Common.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_on_any_os`
- **V5** `AppFolderFactory.RemovePidFile` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderFactory.cs:215`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Pid file removal only checks the OS, not path validity.
- **V6** `AppFolderInfo.ctor` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderInfo.cs:23`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Only reads the OS flag; unrelated to path validation.
- **V7** `PathExtensions.GetActualCasing` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:194`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Casing logic reads the OS flag; not part of the validation change.
- **V8** `NzbDroneLogger.Register` (`src/NzbDrone.Common/Instrumentation/NzbDroneLogger.cs:25`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Logger registration reads the OS flag; unrelated.
- **V9** `RuntimeInfo.IsAdmin` (`src/NzbDrone.Common/EnvironmentInfo/RuntimeInfo.cs:62`): is worked out from `OsInfo.IsNotWindows`. **Answer:** not needed: Admin check; unrelated to path validation.
- **V10** `mediainfo_to_ffmpeg.MigrateLanguages` (`src/NzbDrone.Core/Datastore/Migration/163_mediainfo_to_ffmpeg.cs:744`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Migration reads the OS flag; unrelated.
- **V11** `Sabnzbd.ValidatePath` (`src/NzbDrone.Core/Download/Clients/Sabnzbd/Sabnzbd.cs:519`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Download-client path check uses the OS flag, and the developer said callers keep CurrentOs.
- **V12** `CompletedDownloadService.ValidatePath` (`src/NzbDrone.Core/Download/CompletedDownloadService.cs:254`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Same as V11: it keeps the CurrentOs behaviour.
- **V13** `NotUnpackingSpecification.IsSatisfiedBy` (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/NotUnpackingSpecification.cs:26`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Reads the OS flag only; unrelated.
- **V14** `MediaFileAttributeService.SetFolderPermissions` (`src/NzbDrone.Core/MediaFiles/MediaFileAttributeService.cs:61`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Permissions logic; unrelated.
- **V15** `UpdateEpisodeFileService.ChangeFileDateToLocalAirDate` (`src/NzbDrone.Core/MediaFiles/UpdateEpisodeFileService.cs:82`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: File date logic; unrelated.
- **V16** `InstallUpdateService.InstallUpdate` (`src/NzbDrone.Core/Update/InstallUpdateService.cs:82`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Update/InstallUpdateService.cs:120`). **Answer:** not needed: Update install reads the OS flag; unrelated.
- **V17** `FirewallAdapter.IsFirewallEnabled` (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:89`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ reflection: Activator.CreateInstance (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:99`). **Answer:** not needed: Firewall check; unrelated.
- **V18** `RootFolderService.AllWithUnmappedFolders` (`src/NzbDrone.Core/RootFolders/RootFolderService.cs:66`): calls `PathExtensions.IsPathValid`, and gets what it returns; leaves the app here: reads the table `RootFolders` (the value may be in the query). **Answer:** not needed: RootFolderService passes CurrentOs per the developer, so its behaviour is unchanged.
- **V19** `SkyHookProxy.GetSeriesInfo` (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:42`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `IProvideSeriesInfo.GetSeriesInfo`); leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/MetadataSource/SkyHook/SkyHookProxy.cs:52`). **Answer:** not needed: Metadata lookup; the path value does not matter here.
- **V20** `SeriesService.GetSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:57`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.GetSeries`); leaves the app here: reads the table `Series` (the value may be in the query). **Answer:** not needed: Series lookup; unrelated to path validation.
- **V21** `SeriesService.UpdateSeries` (`src/NzbDrone.Core/Tv/SeriesService.cs:182`): `RefreshSeriesService.RefreshSeriesInfo` calls it with the value (through `ISeriesService.UpdateSeries`); leaves the app here: saves to the table `Series`. **Answer:** not needed: Series save; unrelated to path validation.
- **V22** `ServiceCollectionExtensions.AutoAddServices` (`src/NzbDrone.Common/Composition/Extensions.cs:23`): `UpdateApp.Main` calls it with the value; leaves the app here: ❓ reflection: Assembly.GetTypes (`src/NzbDrone.Common/Composition/Extensions.cs:35`). **Answer:** not needed: Service registration; unrelated.
- **V23** `CommandQueueManager.Push` (`src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:100`): `InstallUpdateService.Execute` calls it with the value (through `IManageCommandQueue.Push`); leaves the app here: saves to the table `Commands`. **Answer:** not needed: Command queue; unrelated.
- **V24** `EpisodeService.DeleteMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:213`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.DeleteMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode delete; unrelated.
- **V25** `EpisodeService.InsertMany` (`src/NzbDrone.Core/Tv/EpisodeService.cs:203`): `RefreshEpisodeService.RefreshEpisodeInfo` calls it with the value (through `IEpisodeService.InsertMany`); leaves the app here: saves to the table `Episodes`. **Answer:** not needed: Episode insert; unrelated.

## 1. unit: `NzbDrone.Common.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs` line 19: `action.Should().NotThrow();`
- **Why this level:** CleanFilePath is the only AnyOs caller and a pure function, so a unit test shows it.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [C:\TV] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"

## 2. unit: `NzbDrone.Common.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_drive_path_with_trailing_slash_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs` line 29: `action.Should().NotThrow();`
- **Why this level:** Neighbouring Windows drive form with a trailing slash; same pure rule.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [C:\TV\Shows\] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"

## 3. unit: `NzbDrone.Common.Test.CrossOsCleanFilePathFixture.clean_file_path_should_accept_windows_unc_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs` line 39: `action.Should().NotThrow();`
- **Why this level:** UNC paths on non-Windows are the other form AnyOs accepts; pure rule.
- **Fails today with:** "Did not expect any exception, but found System.ArgumentException with message "value [\\server\share] is not a valid *nix path. paths must start with / (Parameter 'path')" at NzbDrone.Common.EnsureThat.EnsureStringExtensions.IsValidPath(Param`1 param) in /Users/hohkokyoung/stangent-bench/features/S7/src/NzbDrone.Common/EnsureThat/EnsureStringExtensions.cs:line 131 at"

## Guards: what must keep working (D477)

These pass on today's code and must keep passing while the feature is built; they show nothing new.

### 4. guard, unit: `NzbDrone.Common.Test.CrossOsCleanFilePathFixture.clean_file_path_should_still_accept_posix_path_on_any_os`

- **Keeps:** A POSIX path like /mnt/tv is still accepted and cleaned by CleanFilePath
- **Where:** `src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs`
- **Why this level:** Pure rule, unit level.
- **Today:** passes

### 5. guard, unit: `NzbDrone.Common.Test.CrossOsCleanFilePathFixture.clean_file_path_should_still_refuse_relative_path`

- **Keeps:** A relative path like tv/shows is still refused
- **Where:** `src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs`
- **Why this level:** Pure rule, unit level.
- **Today:** passes


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs b/src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs
new file mode 100644
index 0000000..54e7eac
--- /dev/null
+++ b/src/NzbDrone.Common.Test/CrossOsCleanFilePathFixture.cs
@@ -0,0 +1,60 @@
+using System;
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Extensions;
+using NzbDrone.Test.Common;
+
+namespace NzbDrone.Common.Test
+{
+    [TestFixture]
+    public class CrossOsCleanFilePathFixture : TestBase
+    {
+        [Test]
+        public void clean_file_path_should_accept_windows_drive_path_on_any_os()
+        {
+            PosixOnly();
+
+            Action action = () => @"C:\TV".CleanFilePath();
+
+            action.Should().NotThrow();
+        }
+
+        [Test]
+        public void clean_file_path_should_accept_windows_drive_path_with_trailing_slash_on_any_os()
+        {
+            PosixOnly();
+
+            Action action = () => @"C:\TV\Shows\".CleanFilePath();
+
+            action.Should().NotThrow();
+        }
+
+        [Test]
+        public void clean_file_path_should_accept_windows_unc_path_on_any_os()
+        {
+            PosixOnly();
+
+            Action action = () => @"\\server\share".CleanFilePath();
+
+            action.Should().NotThrow();
+        }
+
+        [Test]
+        public void clean_file_path_should_still_accept_posix_path_on_any_os()
+        {
+            PosixOnly();
+
+            "/mnt/tv".CleanFilePath().Should().Be("/mnt/tv");
+        }
+
+        [Test]
+        public void clean_file_path_should_still_refuse_relative_path()
+        {
+            PosixOnly();
+
+            Action action = () => "tv/shows".CleanFilePath();
+
+            action.Should().Throw<ArgumentException>();
+        }
+    }
+}
````
