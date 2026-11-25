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

## Where the value goes (D458)

The places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.

- **V1** `MediaBrowserSettings.Host` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:27`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.ValidationTests.ValidHostIpv6Fixture.should_accept_ipv6_host_without_brackets`
- **V2** `MediaBrowserSettingsValidator.ctor` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:11`): reads `MediaBrowserSettings.Host`. **Answer:** test 2 `NzbDrone.Core.Test.ValidationTests.ValidHostIpv6Fixture.should_accept_ipv6_host_with_brackets`
- **V3** `MediaBrowserSettings.Address` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:45`): is worked out from `MediaBrowserSettings.Host`. **Answer:** not needed: Ticket only asks that validation stops rejecting IPv6; how Address is formatted is not stated.
- **V4** `MediaBrowserSettings.IsValid` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:48`): is worked out from `MediaBrowserSettings.Host`. **Answer:** not needed: IsValid only checks Host is non-blank and Port > 0, which IPv6 doesn't change.
- **V5** `RuleBuilderExtensions.ValidHost` (`src/NzbDrone.Core/Validation/RuleBuilderExtensions.cs:25`): `MediaBrowserSettingsValidator.ctor` calls it with the value. **Answer:** test 3 `NzbDrone.Core.Test.ValidationTests.ValidHostIpv6Fixture.should_accept_ipv6_loopback_without_brackets`
- **V6** `MediaBrowserProxy.BuildRequest` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:67`): reads `MediaBrowserSettings.Address`. **Answer:** not needed: Request building is not named by the ticket; it only complains about validation.
- **V7** `MediaBrowserService.Test` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserService.cs:38`): reads `MediaBrowserSettings.Address`. **Answer:** not needed: Test call only reads Address; the ticket concerns validation.
- **V8** `HttpRequestBuilder.ctor` (`src/NzbDrone.Common/Http/HttpRequestBuilder.cs:34`): `MediaBrowserProxy.BuildRequest` calls it with the value. **Answer:** not needed: Request builder is downstream of validation and not in the ticket's criteria.
- **V9** `HttpRequestBuilder.Resource` (`src/NzbDrone.Common/Http/HttpRequestBuilder.cs:239`): `MediaBrowserProxy.BuildRequest` calls it with the value (a helper called from 82 places: not walked on). **Answer:** not needed: Generic resource path helper, unrelated to host validation.
- **V10** `MediaBrowserProxy.Notify` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:18`): calls `MediaBrowserProxy.BuildRequest`, and gets what it returns. **Answer:** not needed: Notify sends content after validation; not part of the reported bug.
- **V11** `MediaBrowserProxy.Update` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:34`): calls `MediaBrowserProxy.BuildRequest`, and gets what it returns. **Answer:** not needed: Update sends content after validation; not part of the reported bug.
- **V12** `MediaBrowserService.Notify` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserService.cs:28`): `MediaBrowserService.Test` calls it with the value. **Answer:** not needed: Service Notify is downstream of validation; not in the criteria.
- **V13** `HttpUri.ctor` (`src/NzbDrone.Common/Http/HttpUri.cs:16`): `HttpRequestBuilder.ctor` calls it with the value. **Answer:** not needed: URI construction is not named by the ticket, which is about validation.
- **V14** `HttpRequest.SetContent` (`src/NzbDrone.Common/Http/HttpRequest.cs:86`): `MediaBrowserProxy.Notify` calls it with the value. **Answer:** not needed: Sets request body content, unrelated to host validation.
- **V15** `Json.ToJson` (`src/NzbDrone.Common/Serializer/Newtonsoft.Json/Json.cs:119`): `MediaBrowserProxy.Notify` calls it with the value (a helper called from 87 places: not walked on). **Answer:** not needed: JSON serialisation of payload, unrelated to host validation.
- **V16** `MediaBrowserProxy.ProcessRequest` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:55`): `MediaBrowserProxy.Notify` calls it with the value; leaves the app here: ❓ outside HTTP POST through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:59`). **Answer:** not needed: Sends the HTTP request; ticket only reports validation failing.

## 1. unit: `NzbDrone.Core.Test.ValidationTests.ValidHostIpv6Fixture.should_accept_ipv6_host_without_brackets`

- **Shows:** "This is with or without the brackets."
- **Where:** `src/NzbDrone.Core.Test/ValidationTests/ValidHostIpv6Fixture.cs` line 25: `HostIsValid("2001:db8::1").Should().BeTrue();`
- **Why this level:** Host validation is a rule decided by ValidHost, reachable through MediaBrowserSettings.Validate.
- **Fails today with:** "Expected HostIsValid("2001:db8::1") to be true, but found False."

## 2. unit: `NzbDrone.Core.Test.ValidationTests.ValidHostIpv6Fixture.should_accept_ipv6_host_with_brackets`

- **Shows:** "This is with or without the brackets."
- **Where:** `src/NzbDrone.Core.Test/ValidationTests/ValidHostIpv6Fixture.cs` line 31: `HostIsValid("[2001:db8::1]").Should().BeTrue();`
- **Why this level:** Same validation rule, bracketed form.
- **Fails today with:** "Expected HostIsValid("[2001:db8::1]") to be true, but found False."

## 3. unit: `NzbDrone.Core.Test.ValidationTests.ValidHostIpv6Fixture.should_accept_ipv6_loopback_without_brackets`

- **Shows:** "IPv6 IP host validation. Claims IPv6 address is "invalid""
- **Where:** `src/NzbDrone.Core.Test/ValidationTests/ValidHostIpv6Fixture.cs` line 37: `HostIsValid("::1").Should().BeTrue();`
- **Why this level:** Validation rule on a different IPv6 address, unbracketed.
- **Fails today with:** "Expected HostIsValid("::1") to be true, but found False."

## 4. unit: `NzbDrone.Core.Test.ValidationTests.ValidHostIpv6Fixture.should_accept_ipv6_loopback_with_brackets`

- **Shows:** "IPv6 IP host validation. Claims IPv6 address is "invalid""
- **Where:** `src/NzbDrone.Core.Test/ValidationTests/ValidHostIpv6Fixture.cs` line 43: `HostIsValid("[::1]").Should().BeTrue();`
- **Why this level:** Validation rule on a different IPv6 address, bracketed.
- **Fails today with:** "Expected HostIsValid("[::1]") to be true, but found False."


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/ValidationTests/ValidHostIpv6Fixture.cs b/src/NzbDrone.Core.Test/ValidationTests/ValidHostIpv6Fixture.cs
new file mode 100644
index 0000000..ef25418
--- /dev/null
+++ b/src/NzbDrone.Core.Test/ValidationTests/ValidHostIpv6Fixture.cs
@@ -0,0 +1,46 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Notifications.Emby;
+using NzbDrone.Core.Test.Framework;
+
+namespace NzbDrone.Core.Test.ValidationTests
+{
+    [TestFixture]
+    public class ValidHostIpv6Fixture : CoreTest
+    {
+        private static bool HostIsValid(string host)
+        {
+            var settings = new MediaBrowserSettings
+            {
+                Host = host,
+                ApiKey = "abc"
+            };
+
+            return settings.Validate().IsValid;
+        }
+
+        [Test]
+        public void should_accept_ipv6_host_without_brackets()
+        {
+            HostIsValid("2001:db8::1").Should().BeTrue();
+        }
+
+        [Test]
+        public void should_accept_ipv6_host_with_brackets()
+        {
+            HostIsValid("[2001:db8::1]").Should().BeTrue();
+        }
+
+        [Test]
+        public void should_accept_ipv6_loopback_without_brackets()
+        {
+            HostIsValid("::1").Should().BeTrue();
+        }
+
+        [Test]
+        public void should_accept_ipv6_loopback_with_brackets()
+        {
+            HostIsValid("[::1]").Should().BeTrue();
+        }
+    }
+}
````
