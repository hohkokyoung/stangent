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

- **V1** `PathExtensions.WindowsPathWithDriveRegex` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:148`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Api.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_drive_paths_on_any_os`
- **V2** `OsInfo.IsNotWindows` (`src/NzbDrone.Common/EnvironmentInfo/OsInfo.cs:14`): the data the starting point holds. **Answer:** test 3 `NzbDrone.Api.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_posix_and_windows_paths_together_on_any_os`
- **V3** `RemotePathMappingController._remotePathMappingService` (`src/Sonarr.Api.V3/RemotePathMappings/RemotePathMappingController.cs:15`): the data the starting point holds. **Answer:** not needed: Controller only holds the service; its validators call IsPathValid, covered at unit level.
- **V4** `RemotePathMappingResource.Host` (`src/Sonarr.Api.V3/RemotePathMappings/RemotePathMappingResource.cs:10`): the data the starting point holds. **Answer:** not needed: Host only checked NotEmpty; unaffected by path-OS handling.
- **V5** `RemotePathMappingResource.LocalPath` (`src/Sonarr.Api.V3/RemotePathMappings/RemotePathMappingResource.cs:12`): the data the starting point holds. **Answer:** not needed: LocalPath validation goes through IsValidPath, which delegates to IsPathValid (tested).
- **V6** `RemotePathMappingResource.RemotePath` (`src/Sonarr.Api.V3/RemotePathMappings/RemotePathMappingResource.cs:11`): the data the starting point holds. **Answer:** not needed: RemotePath is only checked NotEmpty, no path validation.
- **V7** `RestController.SharedValidator` (`src/Sonarr.Http/REST/RestController.cs:28`): the data the starting point holds. **Answer:** not needed: Validator container; no path logic.
- **V8** `Param.Name` (`src/NzbDrone.Common/EnsureThat/Param.cs:7`): the data the starting point holds. **Answer:** not needed: EnsureThat param name; unrelated.
- **V9** `Param.Value` (`src/NzbDrone.Common/EnsureThat/Param.cs:17`): the data the starting point holds. **Answer:** not needed: EnsureThat param value holder; unrelated.
- **V10** `ExceptionMessages.EnsureExtensions_IsNotNullOrWhiteSpace` (`src/NzbDrone.Common/EnsureThat/Resources/ExceptionMessages.Designer.cs:183`): the data the starting point holds. **Answer:** not needed: Exception message resource; unrelated.
- **V11** `OsInfo.IsWindows` (`src/NzbDrone.Common/EnvironmentInfo/OsInfo.cs:17`): the data the starting point holds. **Answer:** not needed: OS flag; the tests rely on the OS being non-Windows or Windows alike.
- **V12** `OsPath.IsValid` (`src/NzbDrone.Common/Disk/OsPath.cs:165`): the data the starting point holds. **Answer:** test 4 `NzbDrone.Api.Test.CrossOsPathValidationFixture.ospath_is_valid_should_accept_windows_paths_on_any_os`
- **V13** `PathExtensions.IsPathValid` (`src/NzbDrone.Common/Extensions/PathExtensions.cs:150`): reads `PathExtensions.WindowsPathWithDriveRegex`. **Answer:** test 2 `NzbDrone.Api.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_unc_paths_on_any_os`
- **V14** `AppFolderFactory.RemovePidFile` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderFactory.cs:215`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Reads OS flag for pid file removal; unrelated to path validation.
- **V15** `AppFolderInfo.ctor` (`src/NzbDrone.Common/EnvironmentInfo/AppFolderInfo.cs:23`): reads `OsInfo.IsNotWindows`. **Answer:** not needed: Reads OS flag for app folder; unrelated.
- **V16** `InstallUpdateService.InstallUpdate` (`src/NzbDrone.Core/Update/InstallUpdateService.cs:82`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ outside HTTP GET through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Update/InstallUpdateService.cs:120`). **Answer:** not needed: Reads OS flag for update install; unrelated.
- **V17** `FirewallAdapter.IsFirewallEnabled` (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:89`): reads `OsInfo.IsNotWindows`; leaves the app here: ❓ reflection: Activator.CreateInstance (`src/NzbDrone.Host/AccessControl/FirewallAdapter.cs:99`). **Answer:** not needed: Reads OS flag for firewall; unrelated.
- **V18** `RootFolderService.AllWithUnmappedFolders` (`src/NzbDrone.Core/RootFolders/RootFolderService.cs:66`): calls `PathExtensions.IsPathValid`, and gets what it returns; leaves the app here: reads the table `RootFolders` (the value may be in the query). **Answer:** not needed: Consumes IsPathValid result for root folders; local paths, covered by the IsPathValid tests.
- **V19** `RemotePathMappingService.Add` (`src/NzbDrone.Core/RemotePathMappings/RemotePathMappingService.cs:51`): `RemotePathMappingController.CreateMapping` calls it with the value (through `IRemotePathMappingService.Add`); leaves the app here: saves to the table `RemotePathMappings`. **Answer:** not needed: Persistence of mappings; no validation here.
- **V20** `RemotePathMappingService.Remove` (`src/NzbDrone.Core/RemotePathMappings/RemotePathMappingService.cs:67`): `RemotePathMappingController.DeleteMapping` calls it with the value (through `IRemotePathMappingService.Remove`); leaves the app here: saves to the table `RemotePathMappings`. **Answer:** not needed: Persistence; no validation.
- **V21** `RemotePathMappingService.Get` (`src/NzbDrone.Core/RemotePathMappings/RemotePathMappingService.cs:74`): `RemotePathMappingController.GetResourceById` calls it with the value (through `IRemotePathMappingService.Get`); leaves the app here: reads the table `RemotePathMappings` (the value may be in the query). **Answer:** not needed: Persistence read; no validation.
- **V22** `RemotePathMappingService.Update` (`src/NzbDrone.Core/RemotePathMappings/RemotePathMappingService.cs:79`): `RemotePathMappingController.UpdateMapping` calls it with the value (through `IRemotePathMappingService.Update`); leaves the app here: saves to the table `RemotePathMappings`. **Answer:** not needed: Persistence; no validation.
- **V23** `CommandQueueManager.Push` (`src/NzbDrone.Core/Messaging/Commands/CommandQueueManager.cs:100`): calls `EnsureObjectExtensions.IsNotNull`, and gets what it returns; leaves the app here: saves to the table `Commands`. **Answer:** not needed: Command queue; unrelated.
- **V24** `SchemaBuilder.ReadFromSchema` (`src/Sonarr.Http/ClientSchema/SchemaBuilder.cs:44`): calls `EnsureObjectExtensions.IsNotNull`, and gets what it returns; leaves the app here: ❓ reflection: Activator.CreateInstance (`src/Sonarr.Http/ClientSchema/SchemaBuilder.cs:50`). **Answer:** not needed: Schema reflection; unrelated.
- **V25** `ServiceCollectionExtensions.AutoAddServices` (`src/NzbDrone.Common/Composition/Extensions.cs:23`): calls `AssemblyLoader.Load`, and gets what it returns; leaves the app here: ❓ reflection: Assembly.GetTypes (`src/NzbDrone.Common/Composition/Extensions.cs:35`). **Answer:** not needed: Assembly loading; unrelated.

## 1. unit: `NzbDrone.Api.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_drive_paths_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Api.Test/CrossOsPathValidationFixture.cs` line 16: `path.IsPathValid().Should().BeTrue();`
- **Why this level:** IsPathValid is a pure rule decided by one function.
- **Fails today with:** "Expected path.IsPathValid() to be true, but found False."

## 2. unit: `NzbDrone.Api.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_unc_paths_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Api.Test/CrossOsPathValidationFixture.cs` line 23: `path.IsPathValid().Should().BeTrue();`
- **Why this level:** Neighbouring form (UNC) of the same pure rule.
- **Fails today with:** "Expected path.IsPathValid() to be true, but found False."

## 3. unit: `NzbDrone.Api.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_posix_and_windows_paths_together_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Api.Test/CrossOsPathValidationFixture.cs` line 30: `path.IsPathValid().Should().BeTrue();`
- **Why this level:** Both OS forms must be accepted together by the same rule.
- **Fails today with:** "Expected path.IsPathValid() to be true, but found False."

## 4. unit: `NzbDrone.Api.Test.CrossOsPathValidationFixture.ospath_is_valid_should_accept_windows_paths_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Api.Test/CrossOsPathValidationFixture.cs` line 37: `new OsPath(path).IsValid.Should().BeTrue();`
- **Why this level:** OsPath.IsValid delegates to IsPathValid; a pure rule.
- **Fails today with:** "Expected boolean to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Api.Test/CrossOsPathValidationFixture.cs b/src/NzbDrone.Api.Test/CrossOsPathValidationFixture.cs
new file mode 100644
index 0000000..508e1e0
--- /dev/null
+++ b/src/NzbDrone.Api.Test/CrossOsPathValidationFixture.cs
@@ -0,0 +1,40 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Disk;
+using NzbDrone.Common.Extensions;
+using NzbDrone.Test.Common;
+
+namespace NzbDrone.Api.Test
+{
+    [TestFixture]
+    public class CrossOsPathValidationFixture : TestBase
+    {
+        [TestCase(@"C:\Downloads\TV")]
+        [TestCase(@"d:\tv")]
+        public void is_path_valid_should_accept_windows_drive_paths_on_any_os(string path)
+        {
+            path.IsPathValid().Should().BeTrue();
+        }
+
+        [TestCase(@"\\server\share\tv")]
+        [TestCase(@"\\nas\media")]
+        public void is_path_valid_should_accept_windows_unc_paths_on_any_os(string path)
+        {
+            path.IsPathValid().Should().BeTrue();
+        }
+
+        [TestCase("/mnt/tv")]
+        [TestCase(@"C:\tv")]
+        public void is_path_valid_should_accept_posix_and_windows_paths_together_on_any_os(string path)
+        {
+            path.IsPathValid().Should().BeTrue();
+        }
+
+        [TestCase(@"C:\Downloads\TV")]
+        [TestCase(@"\\server\share")]
+        public void ospath_is_valid_should_accept_windows_paths_on_any_os(string path)
+        {
+            new OsPath(path).IsValid.Should().BeTrue();
+        }
+    }
+}
````
