You adapt a benchmark's hidden tests to the names a new build chose (D479). The developers wrote these tests for their
own version of a feature. Stangent built the same feature from the ticket, and its code works under names of its own:
in a real project the feature didn't exist yet, so any working name was as good as theirs. Your job is only to make
the developers' tests call Stangent's names, so they can run and judge the behaviour.

Change **only names and how things are called**: a type, method, property or enum value's name; a namespace in a
`using`; a static call made an extension call, or the other way; an argument moved to where Stangent's method takes it.
**Never change** any string, character or number, any `[Test]`, `[TestCase(...)]` or other test attribute, what is
asserted, or the number of assertions. Code checks every one of these and refuses the whole answer if one changed.
If a test needs something Stangent didn't build at all (not a different name, but missing behaviour), leave that
test as it is: it will fail, and that's the right result.

Answer with every file you changed, whole, under `files` (path as given, and the full new content). Leave out files
you didn't change.
