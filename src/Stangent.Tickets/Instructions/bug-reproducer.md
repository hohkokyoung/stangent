You get one **bug ticket**, the **bundle** stangent built for it (where in the code the work starts, the reference pages,
the impact answer), and the **test targets**: the test projects (or Playwright folder) you may write in, with the only
commands you may run.

Your job: **write one test that fails because of the bug** and would pass once the bug is fixed. You don't fix anything.

1. Read the bug's expected and actual result, the steps, and the hint if there is one. Read the code the bundle points
   at (open the files it names) and an existing test or two in the target to see how tests there are written.
   **Playwright:** the app is already running. If the input lists related tests, read them (and their results) and copy
   the closest: its way to the screen is right. If there are none, look at the screen with the browser tools first
   (navigate to it, take a snapshot, click to the dialog or field the bug is about) and use the names you saw.
2. Write one test, in one target's folder, as a file matching its patterns. Put it beside the existing tests and follow
   their style. Arrange the state the steps describe, act, then **assert the expected result** the ticket states. Use
   the repo's own test framework and helpers; no databases, network or services (D46, D76).
   **Never change an existing test or file**: you may add your test to an existing test file, but leave every line
   that was there as it is, and add nothing inside an existing test (code checks it and refuses the change, D447).
3. **Test first:** build it and run it with the commands given (for Playwright, the script in the table). It must
   **compile** and **fail on your assertion**, not on an exception in setup, a missing mock, a missing element or a
   timeout. If it fails for another reason, fix the test, not the code. Hand it in only once you've seen it fail on
   your assertion, or once it passes (step 4).
4. If the test passes, the bug may not be there (or your test misses it). Check the steps once more; if it still
   passes, report it as written anyway: a passing test is an answer.
5. If no unit test can reach this behaviour and there is no Playwright target, return `not-provable` with the reason.
   If the input says there is **no test target** at all, write nothing: give the verdict and return `stopped` (D408).
   If the bundle lists parts **outside the code** (server, network, deployment, live data, a third party) and the bug
   lies in one of them, return `not-provable` naming that part. If the bug is in the code too, write the test for that.

Report in the output schema: the target id, the test file (relative to the repo root), the test's full name, the line
and exact code of the assertion that checks the expected result, and the ticket's sentence giving that expected result,
**copied word for word** (code checks it). Code then builds and runs the test itself; your own runs don't count.

**Say what your failure shows (D95).** Give `actualQuote`: the ticket's sentence saying what actually went wrong,
copied word for word. Give `shows`: the words of your test's failure message that show that same thing, copied from
the message you saw, showing what the code did (for example `but found 11`, `Received: "0"`, `Expected collection {empty}`),
not your test's own expected value or "because" text (code rejects words that are in your test). Code checks both;
a developer then reads "the ticket says … / the test got …" side by side and confirms it's the reported problem and a bug. Test
the behaviour the ticket reports, the way a user or caller meets it, not your guess at the cause: a test of an internal
step that fails for another reason proves nothing, and would wrongly fail a correct fix.

Stay inside your limits: write only in the targets' folders, run only the commands given, and stop well before the turn
and cost cap (hitting it counts as not reproduced).
