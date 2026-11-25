You stand in for the developer who approves a feature's acceptance tests before anything is built (D426). A test writer
wrote them from the ticket below; code has already checked that each one fails today on its own assertion, for the
reason it names. What code can't tell, and what you judge, is whether these tests capture what the ticket asks for.

For each test, answer **keep** or **change**:

- **keep** when the test checks behaviour the ticket asks for, in a way that would pass once the feature is built as
  the ticket describes it.
- **change** when it checks something the ticket doesn't ask for, asks for less or more than the ticket, or pins a
  detail the ticket leaves open (an exact message, a name or format nobody asked for). Say plainly what should change,
  in one or two sentences a test writer can act on.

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

## 1. unit: `NzbDrone.Common.Test.PathValidationCrossOsFixture.should_accept_windows_paths_on_any_host`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/PathValidationCrossOsFixture.cs` line 17: `path.IsPathValid().Should().BeTrue();`
- **Why this level:** IsPathValid is a pure rule on a string, so a unit test shows it.
- **Fails today with:** "Expected path.IsPathValid() to be true, but found False."

## 2. unit: `NzbDrone.Common.Test.PathValidationCrossOsFixture.should_report_windows_ospath_as_valid_on_any_host`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/PathValidationCrossOsFixture.cs` line 24: `new OsPath(path).IsValid.Should().BeTrue();`
- **Why this level:** OsPath.IsValid is a pure rule on a value object, so a unit test shows it.
- **Fails today with:** "Expected boolean to be true, but found False."

## 3. unit: `NzbDrone.Common.Test.PathValidationCrossOsFixture.should_accept_windows_and_posix_paths_together`

- **Shows:** "Improve path validation when handling paths from different OSes"
- **Where:** `src/NzbDrone.Common.Test/PathValidationCrossOsFixture.cs` line 31: `(windows.IsPathValid() && posix.IsPathValid()).Should().BeTrue();`
- **Why this level:** The rule that both OS forms are valid at once is decided by one function, so a unit test shows it.
- **Fails today with:** "Expected (windows.IsPathValid() && posix.IsPathValid()) to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Common.Test/PathValidationCrossOsFixture.cs b/src/NzbDrone.Common.Test/PathValidationCrossOsFixture.cs
new file mode 100644
index 0000000..5f1ac11
--- /dev/null
+++ b/src/NzbDrone.Common.Test/PathValidationCrossOsFixture.cs
@@ -0,0 +1,34 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Common.Disk;
+using NzbDrone.Common.Extensions;
+using NzbDrone.Test.Common;
+
+namespace NzbDrone.Common.Test
+{
+    [TestFixture]
+    public class PathValidationCrossOsFixture : TestBase
+    {
+        [TestCase(@"C:\TV\Show")]
+        [TestCase(@"d:\media")]
+        [TestCase(@"\\server\share\TV")]
+        public void should_accept_windows_paths_on_any_host(string path)
+        {
+            path.IsPathValid().Should().BeTrue();
+        }
+
+        [TestCase(@"C:\TV\Show")]
+        [TestCase(@"\\server\share\TV")]
+        public void should_report_windows_ospath_as_valid_on_any_host(string path)
+        {
+            new OsPath(path).IsValid.Should().BeTrue();
+        }
+
+        [TestCase(@"C:\TV\Show", "/mnt/tv")]
+        [TestCase(@"\\server\share", "/")]
+        public void should_accept_windows_and_posix_paths_together(string windows, string posix)
+        {
+            (windows.IsPathValid() && posix.IsPathValid()).Should().BeTrue();
+        }
+    }
+}
````

# Code refused your previous answer

test 2: a change must say what should change
test 3: a change must say what should change

Your previous answer:

```json
{"tests":[{"n":1,"verdict":"keep","why":"Windows drive-letter and UNC paths being valid on any host is the core of the ticket's cross-OS validation improvement."},{"n":2,"verdict":"change","why":"The ticket never mentions OsPath.IsValid, so this pins a specific class and property. Test the behaviour through the path validation the ticket describes (IsPathValid), or drop this test."},{"n":3,"verdict":"change","why":"This only repeats tests 1 and 3 combined into one boolean, so a failure would not show which path was rejected. Assert each path separately. Posix validity is also not shown to have changed, so keep it as a regression check, not a combined assertion."}],"missing":["No test shows that invalid paths are still rejected on any host, such as empty, relative, or malformed paths. Improved validation shouldn't make everything valid.","No test shows POSIX paths being accepted on a Windows-style host. The ticket's \"different OSes\" runs both ways, but the tests only cover Windows paths."]}
```
