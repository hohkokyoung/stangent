The developer asked for these changes to the acceptance tests:
- No test shows this yet: The ticket says the failure happens with or without brackets. The write-up lists only the no-brackets test. The bracketed case (`[::1]`, `[2001:db8::1]`) is in the code as `should_accept_ipv6_address_with_brackets`, but it isn't listed as an acceptance test, so it should be added to the list.
