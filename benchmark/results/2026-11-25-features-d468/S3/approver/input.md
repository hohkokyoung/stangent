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

- **V1** `MediaBrowserSettings.Host` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:27`): the data the starting point holds. **Answer:** test 1 `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_accept_ipv6_host_without_brackets`
- **V2** `MediaBrowserSettingsValidator.ctor` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:11`): reads `MediaBrowserSettings.Host`. **Answer:** test 3 `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_accept_ipv6_host_with_brackets`
- **V3** `MediaBrowserSettings.Address` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:45`): is worked out from `MediaBrowserSettings.Host`. **Answer:** test 5 `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_bracket_unbracketed_ipv6_host_in_address`
- **V4** `MediaBrowserSettings.IsValid` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserSettings.cs:48`): is worked out from `MediaBrowserSettings.Host`. **Answer:** not needed: IsValid only checks the host isn't blank and the port is positive, which IPv6 doesn't change.
- **V5** `RuleBuilderExtensions.ValidHost` (`src/NzbDrone.Core/Validation/RuleBuilderExtensions.cs:25`): `MediaBrowserSettingsValidator.ctor` calls it with the value. **Answer:** test 2 `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_accept_ipv6_loopback_host`
- **V6** `MediaBrowserProxy.BuildRequest` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:67`): reads `MediaBrowserSettings.Address`. **Answer:** not needed: It only reads the Address string to build the request; the Address unit test covers the host form it receives, and it needs HTTP infrastructure.
- **V7** `MediaBrowserService.Test` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserService.cs:38`): reads `MediaBrowserSettings.Address`. **Answer:** not needed: It only reads the Address string for the test call; the Address unit test covers the host form it receives.
- **V8** `HttpRequestBuilder.ctor` (`src/NzbDrone.Common/Http/HttpRequestBuilder.cs:34`): `MediaBrowserProxy.BuildRequest` calls it with the value. **Answer:** not needed: It only passes on the Address string, which the Address test covers.
- **V9** `HttpRequestBuilder.Resource` (`src/NzbDrone.Common/Http/HttpRequestBuilder.cs:239`): `MediaBrowserProxy.BuildRequest` calls it with the value (a helper called from 82 places: not walked on). **Answer:** not needed: It only appends a resource path to the Address string, which the Address test covers.
- **V10** `MediaBrowserProxy.Notify` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:18`): calls `MediaBrowserProxy.BuildRequest`, and gets what it returns. **Answer:** not needed: It builds the request from Address and sends a JSON body, which the Address test covers.
- **V11** `MediaBrowserProxy.Update` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:34`): calls `MediaBrowserProxy.BuildRequest`, and gets what it returns. **Answer:** not needed: It builds the request from Address, which the Address test covers.
- **V12** `MediaBrowserService.Notify` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserService.cs:28`): `MediaBrowserService.Test` calls it with the value. **Answer:** not needed: It passes the settings on to the proxy and doesn't touch the host.
- **V13** `HttpUri.ctor` (`src/NzbDrone.Common/Http/HttpUri.cs:16`): `HttpRequestBuilder.ctor` calls it with the value. **Answer:** not needed: It parses the Address string, which the Address test covers.
- **V14** `HttpRequest.SetContent` (`src/NzbDrone.Common/Http/HttpRequest.cs:86`): `MediaBrowserProxy.Notify` calls it with the value. **Answer:** not needed: It sets the request body, which doesn't contain the host.
- **V15** `Json.ToJson` (`src/NzbDrone.Common/Serializer/Newtonsoft.Json/Json.cs:119`): `MediaBrowserProxy.Notify` calls it with the value (a helper called from 87 places: not walked on). **Answer:** not needed: It serialises the notification payload, which doesn't contain the host.
- **V16** `MediaBrowserProxy.ProcessRequest` (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:55`): `MediaBrowserProxy.Notify` calls it with the value; leaves the app here: ❓ outside HTTP POST through IHttpClient: URL built at runtime (`src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs:59`). **Answer:** not needed: It sends the built request over HTTP, and the request URL is covered by the Address test.

## 1. unit: `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_accept_ipv6_host_without_brackets`

- **Shows:** "supplying an Ipv6 address in the host field fails to validate, Sonarr compalins that it is not valid"
- **Where:** `src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs` line 18: `Settings("2001:db8::1").Validate().IsValid.Should().BeTrue();`
- **Why this level:** Host validation is a rule decided by the settings validator, so a unit test shows it.
- **Fails today with:** "Expected Settings("2001:db8::1").Validate().IsValid to be true, but found False."

## 2. unit: `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_accept_ipv6_loopback_host`

- **Shows:** "supplying an Ipv6 address in the host field fails to validate, Sonarr compalins that it is not valid"
- **Where:** `src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs` line 30: `Settings("::1").Validate().IsValid.Should().BeTrue();`
- **Why this level:** The same validation rule on a short loopback address.
- **Fails today with:** "Expected Settings("::1").Validate().IsValid to be true, but found False."

## 3. unit: `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_accept_ipv6_host_with_brackets`

- **Shows:** "This is with or without the brackets."
- **Where:** `src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs` line 24: `Settings("[2001:db8::1]").Validate().IsValid.Should().BeTrue();`
- **Why this level:** The bracketed form is decided by the same validator rule.
- **Fails today with:** "Expected Settings("[2001:db8::1]").Validate().IsValid to be true, but found False."

## 4. unit: `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_accept_bracketed_ipv6_loopback_host`

- **Shows:** "This is with or without the brackets."
- **Where:** `src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs` line 36: `Settings("[::1]").Validate().IsValid.Should().BeTrue();`
- **Why this level:** The bracketed form on a loopback address.
- **Fails today with:** "Expected Settings("[::1]").Validate().IsValid to be true, but found False."

## 5. unit: `NzbDrone.Core.Test.NotificationTests.MediaBrowserIpv6HostFixture.should_bracket_unbracketed_ipv6_host_in_address`

- **Shows:** "When adding a connection, such as Emby, supplying an Ipv6 address in the host field fails to validate"
- **Where:** `src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs` line 42: `Settings("2001:db8::1").Address.Should().Be("[2001:db8::1]:8096");`
- **Why this level:** Address is a pure string computation on the settings, so a unit test shows it.
- **Fails today with:** "Expected Settings("2001:db8::1").Address to be "[2001:db8::1]:8096" with a length of 18, but "2001:db8::1:8096" has a length of 16, differs near "200" (index 0)."
- **The only test of this criterion, because:** Only the unbracketed form needs the address to add brackets before the port; the bracketed form already works.


# Their code, as the test writer wrote it

````diff
diff --git a/src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs b/src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs
new file mode 100644
index 0000000..1fba502
--- /dev/null
+++ b/src/NzbDrone.Core.Test/NotificationTests/MediaBrowserIpv6HostFixture.cs
@@ -0,0 +1,45 @@
+using FluentAssertions;
+using NUnit.Framework;
+using NzbDrone.Core.Notifications.Emby;
+
+namespace NzbDrone.Core.Test.NotificationTests
+{
+    [TestFixture]
+    public class MediaBrowserIpv6HostFixture
+    {
+        private static MediaBrowserSettings Settings(string host)
+        {
+            return new MediaBrowserSettings { Host = host, Port = 8096, ApiKey = "abc" };
+        }
+
+        [Test]
+        public void should_accept_ipv6_host_without_brackets()
+        {
+            Settings("2001:db8::1").Validate().IsValid.Should().BeTrue();
+        }
+
+        [Test]
+        public void should_accept_ipv6_host_with_brackets()
+        {
+            Settings("[2001:db8::1]").Validate().IsValid.Should().BeTrue();
+        }
+
+        [Test]
+        public void should_accept_ipv6_loopback_host()
+        {
+            Settings("::1").Validate().IsValid.Should().BeTrue();
+        }
+
+        [Test]
+        public void should_accept_bracketed_ipv6_loopback_host()
+        {
+            Settings("[::1]").Validate().IsValid.Should().BeTrue();
+        }
+
+        [Test]
+        public void should_bracket_unbracketed_ipv6_host_in_address()
+        {
+            Settings("2001:db8::1").Address.Should().Be("[2001:db8::1]:8096");
+        }
+    }
+}
````
