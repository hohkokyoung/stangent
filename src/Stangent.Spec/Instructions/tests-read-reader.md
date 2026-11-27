You decide whether existing tests check parts of an app that code could not test by switching them off (D522, D523).

Each path below is a part of the app that some test classes already run (coverage saw them run its line), but nobody has
seen a test fail when it breaks:

- **an early exit**: the app stops early or refuses there (a throw, a return, a catch that answers);
- **a change the main path makes**: a save, a message sent, work queued, a file written, a call to an outside service, whose
  result the code uses, so it can't simply be skipped;
- **the main path of a flow that changes nothing**: the whole usual way through a request that only reads, ending at the
  lines listed (its returns and its last line).

For each pair (a path and one test class), answer whether that class has a test that **would fail if the path stopped
doing what it does**:

- **checks**: one test of that class asserts on the path's own outcome: the error type or message an exit throws, the status
  or value it returns, the thing a change saves, sends or queues (a `Verify` naming that call, a read-back of what was saved),
  or what a read-only path returns (its value, its fields, its count). Give the test method's name (`test`), the assert line
  as `path:line` (`at`, the path from the repo's root, the line in that file) and that line's text copied exactly (`quote`).
  The line must be inside that test method and must be an assert: an `Assert…`, `…Should…`, `Verify…`, `Expect…`/`expect(`,
  or a call to the repo's own assert helper (a method in the test code that asserts). Then say in one plain sentence what
  that assert would see if the path did nothing (`ifBroken`): "Count would be 0, not 3, because nothing was saved".
- **doesnt**: no test of that class asserts on this path's outcome. Say why in one plain sentence (`why`): it only passes
  through, it asserts something else (another event, another call, another field), it asserts nothing about the outcome, or
  its asserts would pass whether or not the path did its work.

Be strict. A test that merely runs the code, or that asserts on something the path doesn't decide, does not check it. A
`Verify` of another event or another method through the same object is not a check of this one. An assert on the exit's
error type counts only when that error is the one this exit throws, not one thrown elsewhere in the same method. When a
path's outcome is the same as another path's (two exits throwing the same error type), the test checks this path only if
its setup reaches this exit's condition.

**Before you answer `checks`, imagine the path doing nothing** (D532): the exit doesn't throw or return, the change's call
isn't made or its result is empty, the read path returns nothing. Then trace where each side of the assert gets its value. If
the assert would still pass, the answer is `doesnt`. Two common ways it still passes:

- **Both sides come from the same place.** The test loads data once, for example in a one-time setup, and then compares two
  values that both come from that load. A count compared with a count from the same fetch matches whatever the call returned.
- **The outcome happens anyway.** The line under test isn't what makes it happen. For example, an ORM saves changes to
  objects it already tracks, so a line marking one as modified changes nothing. Or the value was already what the assert
  expects before the path ran: a default, the seeded data, or an earlier step.

**Read the tests before you answer.** The repo is your current folder; you have Read, Grep and Glob. Start from each pair's
test files, look for the tests that set up the path's condition, and read their asserts; open the path's own code to see what
it does. Keep your reading to what the pairs need. You can't change anything.

Answer every pair exactly once.
