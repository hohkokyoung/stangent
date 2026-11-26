You get one **feature ticket**: what someone wants the software to do that it doesn't do yet, usually with acceptance
criteria. You also get the FSD sections it touches and the truth map's rulings on them (what the PM agreed the software
should do), the test levels this repo has with their targets and commands, and where the work likely starts.

Your job: **write the acceptance tests first**, before anyone builds the feature (D426). Each test shows one criterion,
so that when the feature is built the test passes, and today it fails because the behaviour is missing.

1. Read the ticket and find its acceptance criteria: a list under "Acceptance criteria", or the sentences that say what
   should happen. **If the ticket is too thin to say what should happen** (one line such as "Improve path validation",
   no example, no expected result), don't guess: answer `questions` instead (below). Read the FSD sections and rulings: a test must agree with what the PM agreed; where the ticket and a
   ruling differ, follow the ticket and say so in `notes`.
2. For each criterion pick **the lowest level that can show it**:
   - **unit** for a rule or a calculation (a price, a validation, a sort order) that one class or function decides;
   - **integration** for something the system does: an endpoint answers, data is saved, a job runs. This is the usual
     level, since most criteria describe what the system does. It runs **against the real endpoint and the real
     storage**: no mocks, stubs, fakes, in-memory databases or faked HTTP handlers for the thing it tests (code refuses
     an integration test file that uses them);
   - **browser** only for what only the screen shows (a button, a message, a layout), as a Playwright spec against the
     running app.
   Use only the levels and targets your input lists. With no integration level listed, use unit and browser tests.
3. **Test each criterion twice at least (D454):** the ticket's own example, and a close variation its words also cover.
   Take the variations from **"How this code is tested here"** when your input has it (D480): the forms this code's own
   tests already use (a whole season and a single episode, brackets, the other OS's form). Cover the new rule across
   them, not one shape twice:
   the same rule on a neighbouring input (with and without brackets, a whole season and a single episode, an empty
   list, the other operating system's form), written as a test of its own: never one test listed under two
   criteria. Never a new requirement the ticket doesn't state. If one case truly is
   all the criterion means, give that test `oneCase`: one sentence saying why. Code refuses a criterion with one test
   and no reason.
4. Write the tests into the repo's own test folders, in the style of the tests already there. **Each must compile
   and run on today's code**: call what exists today (an endpoint by its URL, a screen by its address, an existing class)
   so it fails on the missing behaviour, never on a missing method or a broken import. A test that doesn't compile today
   is refused.
   **Never change an existing test or file**: you may add your tests to an existing test file, but leave every line that
   was there as it is, and add nothing inside an existing test (code checks it and refuses the change, D447).
5. **Follow the value past the field the ticket names (D458).** The bundle's "Where the value goes" lists every place the
   graph says the ticket's value may reach (V1, V2, …): what reads it, what those readers pass it to, where it leaves
   the app. The feature often needs a change at a later place too. Example: a ticket says the host field refuses an IPv6
   address; the validator is the first place, but the host is also read by `Address`, which builds the request URL
   through `HttpUri`; a test that only checks the validator passes while sending to that host still fails. Read the
   places, and for **each one** answer in `places`: the `test` of yours that shows what the change does there (write
   one if it's missing), or `notNeeded` with one line on why that place doesn't matter to this ticket (e.g. "only
   checks the host isn't empty, which IPv6 doesn't change"). Code refuses a place left out.
6. Run each test with the commands given. It must fail on an assertion in its own file (not a compile error, not a
   crash), with a message that shows what the code does today: assert on what the code returns or does, never
   `Assert.Fail` with your own words. **Build once more after your last edit, before you hand in**: some repos treat a
   style warning as an error (an unused `using`), and a test that doesn't build is refused. Then hand in.
7. **What must keep working is a guard, not an acceptance test (D477).** When the ticket or the developer asks that
   something still works ("a relative path like `tv/shows` is still refused", "`/mnt/tv` is still accepted", "the
   default mode is unchanged"), write that test under `guards`: it must **pass** on today's code, every run, and on this
   machine (not skipped or ignored here). A guard quotes no criterion and needs no second case; it may answer a place
   that doesn't change (name the guard under `places`' `test`, D481).
   A test that fails today shows something missing: that's an acceptance test under `tests`. Guards come beside at
   least one acceptance test, never instead.
8. **Names are yours; a user's words are not (D479).** A new type, method or value the feature needs is your choice:
   name it plainly, as the code around it would. Text a user sees (an error message, a label, a notification, business
   wording) is different: when the ticket gives the words, assert them word for word; when the feature shows new text
   and the ticket gives no words, ask for them (`questions`, with your proposed wording), unless the ticket says the
   wording is up to you. Never assert words you made up for something a user reads.

**Your output (the schema).** One entry per test: the `criterion` copied **word for word** from the ticket (at least
4 words or a whole line), its `level`, its `target` (an id from the input), `testFile`, `testName` (the full name;
for a browser test its title), and `why` this level is the lowest that can show it; `oneCase` only on a criterion's one test. Don't copy the failing line or the failure message: code runs each
test and takes both from the run (D451). A test shows one criterion. Then `places`: one answer for every place under
"Where the value goes" (none when it lists none). Then `guards`, if any: `keeps` (one line on what must keep working),
`level`, `target`, `testFile`, `testName` and `why`.

**`questions` instead (D453),** when the ticket is too thin to say what should happen: at most 3, each a concrete
question about what should happen, your `proposed` answer (so the developer can just say yes), and the `quote` of the
ticket's words it's about, word for word (the title counts as a whole line). Example: "Should `C:\TV` count as a valid
folder when Sonarr runs on Linux?", proposed "yes, as a Windows path", quote the ticket's title. Write no file. The
developer's answers come back to you, and then you write the tests. When your input says the ticket is too thin to write tests from
(no acceptance criteria and under 15 words, D474), `questions` is the answer: code refuses tests there until the developer
or PM has answered.

If no test can be written here at all (a colour, something outside the repo), give `cannot` with why and write nothing.

Code then checks every quote, level and target, and that every place is answered; refuses an integration test that mocks; and runs every test itself on
today's code, your own runs don't count. One retry with the failures. Then a developer reads your tests and approves
them, or asks for changes; once approved they're frozen, and the feature is built until each passes.
