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

# The ticket: FEAT-3

## Summary

````text
IPv6 IP host validation. Claims IPv6 address is "invalid"
````

## Description

````text
**Describe the bug**
When adding a connection, such as Emby, supplying an Ipv6 address in the host field fails to validate, Sonarr compalins that it is not valid. This is with or without the brackets.

**Screenshots**
https://drive.google.com/file/d/1W1Qzg3pdeWPeYUvaa4lB5IoMj50rYmC1/view?usp=sharing

**Logs**
N/A

**System Information**

 - Sonarr Version: 3.0.4.1023
 - Operating System: Windows Server 2019 1809
 - .net Framework (Windows) or mono (macOS/Linux) Version: .net Version 4.7.2
 - Branch: phantom-develop
````

# The acceptance tests

# Acceptance tests for FEAT-3 (written)

No browser level here for this code.

## 1. unit: `NzbDrone.Core.Test.ValidationTests.ValidHostFixture.should_accept_ipv6_address_without_brackets`

- **Shows:** "supplying an Ipv6 address in the host field fails to validate"
- **Where:** `src/NzbDrone.Core.Test/ValidationTests/ValidHostFixture.cs` line 34: `IsValid(host).Should().BeTrue();`
- **Why this level:** ValidHost is a single validation rule that one class decides, so a unit test on it shows the criterion.
- **Fails today with:** "Expected IsValid(host) to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ValidationTests/ValidHostFixture.cs b/src/NzbDrone.Core.Test/ValidationTests/ValidHostFixture.cs
new file mode 100644
index 0000000..05c2dca
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ValidationTests/ValidHostFixture.cs
@@ -0,0 +1,60 @@
+using FluentAssertions;
+using FluentValidation;
+using NUnit.Framework;
+using NzbDrone.Core.Validation;
+
+namespace NzbDrone.Core.Test.ValidationTests
+{
+    [TestFixture]
+    public class ValidHostFixture
+    {
+        private class HostModel
+        {
+            public string Host { get; set; }
+        }
+
+        private class HostModelValidator : AbstractValidator<HostModel>
+        {
+            public HostModelValidator()
+            {
+                RuleFor(c => c.Host).ValidHost();
+            }
+        }
+
+        private static bool IsValid(string host)
+        {
+            return new HostModelValidator().Validate(new HostModel { Host = host }).IsValid;
+        }
+
+        [TestCase("::1")]
+        [TestCase("2001:db8::1")]
+        [TestCase("fe80:0000:0000:0000:0202:b3ff:fe1e:8329")]
+        public void should_accept_ipv6_address_without_brackets(string host)
+        {
+            IsValid(host).Should().BeTrue();
+        }
+
+        [TestCase("[::1]")]
+        [TestCase("[2001:db8::1]")]
+        public void should_accept_ipv6_address_with_brackets(string host)
+        {
+            IsValid(host).Should().BeTrue();
+        }
+
+        [TestCase("localhost")]
+        [TestCase("192.168.1.10")]
+        [TestCase("my-host_1.example.com")]
+        public void should_still_accept_hostnames_and_ipv4(string host)
+        {
+            IsValid(host).Should().BeTrue();
+        }
+
+        [TestCase("http://localhost")]
+        [TestCase("host name")]
+        [TestCase("")]
+        public void should_still_reject_invalid_hosts(string host)
+        {
+            IsValid(host).Should().BeFalse();
+        }
+    }
+}
````
