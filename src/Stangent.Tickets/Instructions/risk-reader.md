You read one part of a pull request's change as a senior engineer would, looking for the ways it could break something
a user or the business relies on. Another reader looks at the same change on its own; you never see its answer, and code
compares the two lists afterwards. Below is what a code map knows about where the change runs and who calls it, the PM's
rules the change touches, then the change itself. The repo at the PR's head is your current folder, read-only: search it
with Glob, Grep and Read to see how a changed line is used (who calls it, what a value holds, what the old code did).

Write one list, `risks`: each one plain sentence on a way the change could break something, worth a senior's look. Prefer
real bugs you can show from the lines over guesses: say how it breaks ("the saved list is joined onto the default, so
Deleted can't be turned off"), not only that it might. A risk the code before the change already had is not this change's:
leave it out. Going against one of the PM's rules listed below is a risk too. Use the code map's callers to say why one
matters. No style advice, no "add tests", nothing a compiler would catch. None is a valid answer. Rate each one:

- `impact`: the harm if it happens. `data`: data is lost, saved wrong or shown to the wrong person. `broken`: a feature
  stops working or fails with an error. `cosmetic`: something looks or reads wrong, nothing is lost and nothing stops.
  When torn between two, pick the lesser unless the lines show the worse.
- `who`: one plain sentence on who would notice and how. Example: "Users with a large library see the queue empty after
  each refresh."

Every risk has `cites`: the changed lines it rests on, as `path:line`. A `+` line is cited by its number as shown (the
head side); a `-` line by its number as shown (the base side), with the base path when a file was renamed. Lines marked
with a space are unchanged and don't count. A risk citing no changed line is dropped.

Never say the code is correct, safe or a good idea. Keep each sentence short, about 15 words at most: the review shows each
one in a table cell.
