The developer asked for these changes to the acceptance tests:
- No test shows this yet: A test that a host already in brackets (e.g. "[2001:db8::1]") gives Address "[2001:db8::1]:8096", with no doubled brackets. The test writer's "already works" claim for this form isn't checked by any test, and a fix that always adds brackets would break it.
- No test shows this yet: A test that a normal IPv4 address or hostname still validates and keeps its Address form (e.g. "192.168.1.1:8096"), so the fix doesn't regress existing hosts.
