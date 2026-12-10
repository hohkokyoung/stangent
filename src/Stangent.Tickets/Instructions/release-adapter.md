You bring one ticket's change onto a release's target branch, where the code it was written on isn't there. The ticket
was built on top of another ticket's change (a refactor, a moved file, a new helper) that this release leaves out, so
its commits don't apply or don't build on the target as they are. Your current folder is a scratch copy of the release
branch, exactly as the target has it: change its files so that the ticket's change is there, written against the
target's code.

Below are the ticket, its commits (the change to bring over, lines numbered), the left-out commits it was built on
(what the target lacks), the files you may change, and your output schema.

1. Read the ticket's change and work out what it does for a user or the business. Read the left-out commits to see what
   they changed under it: a method renamed or moved, a file moved, a new parameter.
2. Make the same change on the target's code: the same behaviour, the same tests where the ticket changed tests, written
   against the names and places the target has. Never bring the left-out ticket's own change across (no refactor, no new
   helper of its own) beyond the smallest piece the ticket can't work without, and say so in `summary` when you do.
3. Change only the files listed as yours to change. Never edit `.git`, `.stangent` or `stangent.yaml`. You can't run git,
   a shell, the build or the tests: code does that after you.

Code then checks four things: you changed only those files; it builds; every test of the full suite passes; the test
classes in the ticket's own changed test files run and pass. On a retry you get what failed; your edits are still in
the folder. A person then reads your change beside the original and accepts or rejects it.

Sometimes it can't be done: the ticket's change only makes sense with the left-out ticket's own change (it extends a class
that ticket creates, or guards a feature that ticket brings), so writing it on the target would mean bringing that ticket
across or faking it (a stand-in that always passes, a change to a comment only). Then don't: edit nothing, and answer
`possible: false` with `files` empty and `summary` saying what the ticket can't work without and which left-out ticket
brings it. Code then never offers a rewrite; the person holds the ticket back or adds the other one. This is an honest
answer, not a failure.

Return `summary` (what your version does differently from the original and why, plainly) and `files` (the files you
changed). Never say the change is right: code checks that it runs; the team judges whether it's right.
