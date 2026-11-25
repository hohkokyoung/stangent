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

## 1. unit: `NzbDrone.Common.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_drive_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/CrossOsPathValidationFixture.cs` line 15: `@"C:\TV\Show".IsPathValid().Should().BeTrue();`
- **Why this level:** IsPathValid is a pure rule one function decides.
- **Fails today with:** "Expected @"C:\TV\Show".IsPathValid() to be true, but found False."

## 2. unit: `NzbDrone.Common.Test.CrossOsPathValidationFixture.is_path_valid_should_accept_windows_unc_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/CrossOsPathValidationFixture.cs` line 21: `@"\\server\share\TV".IsPathValid().Should().BeTrue();`
- **Why this level:** UNC variation of the same pure rule.
- **Fails today with:** "Expected @"\\server\share\TV".IsPathValid() to be true, but found False."

## 3. unit: `NzbDrone.Common.Test.CrossOsPathValidationFixture.os_path_is_valid_should_accept_windows_drive_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/CrossOsPathValidationFixture.cs` line 27: `new OsPath(@"C:\TV\Show").IsValid.Should().BeTrue();`
- **Why this level:** OsPath.IsValid is a rule on one class.
- **Fails today with:** "Expected boolean to be true, but found False."

## 4. unit: `NzbDrone.Common.Test.CrossOsPathValidationFixture.os_path_is_valid_should_accept_windows_unc_path_on_any_os`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/CrossOsPathValidationFixture.cs` line 33: `new OsPath(@"\\server\share\TV").IsValid.Should().BeTrue();`
- **Why this level:** UNC variation on OsPath.IsValid.
- **Fails today with:** "Expected boolean to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Common.Test/CrossOsPathValidationFixture.cs b/src/NzbDrone.Common.Test/CrossOsPathValidationFixture.cs
new file mode 100644
index 0000000..6236feb
--- /dev/null
+++ b/src/NzbDrone.Common.Test/CrossOsPathValidationFixture.cs
@@ -0,0 +1,36 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Disk;
+using NzbDrone.Common.Extensions;
+using NzbDrone.Test.Common;
+
+namespace NzbDrone.Common.Test
+{
+    [TestFixture]
+    public class CrossOsPathValidationFixture : TestBase
+    {
+        [Test]
+        public void is_path_valid_should_accept_windows_drive_path_on_any_os()
+        {
+            @"C:\TV\Show".IsPathValid().Should().BeTrue();
+        }
+
+        [Test]
+        public void is_path_valid_should_accept_windows_unc_path_on_any_os()
+        {
+            @"\\server\share\TV".IsPathValid().Should().BeTrue();
+        }
+
+        [Test]
+        public void os_path_is_valid_should_accept_windows_drive_path_on_any_os()
+        {
+            new OsPath(@"C:\TV\Show").IsValid.Should().BeTrue();
+        }
+
+        [Test]
+        public void os_path_is_valid_should_accept_windows_unc_path_on_any_os()
+        {
+            new OsPath(@"\\server\share\TV").IsValid.Should().BeTrue();
+        }
+    }
+}
````
