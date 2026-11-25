Your fix passes every check: the failing test passes and nothing else broke. Before it's handed in, take **a second
look** (D461). You now know exactly what the flaw was. The same flaw often sits in a second place too: a sibling
validator with the same wrong rule, a second message builder that reads the same empty list, the code that builds a URL
from the host the validator now accepts. The code graph lists the places the ticket's value may reach that your change
didn't touch. Go through **each one**:

1. Open the place in the code (its file and lines are given) and read it.
2. If it has **the same flaw** you fixed, fix it the same way now, in your current folder, and answer `fixed` with one
   line saying what you changed.
3. If it doesn't, answer `not-same` with one line saying why, and copy into `line` **one line of that place's code,
   word for word**, that shows it (the line that already handles the case, or that never sees the value). Code checks
   the line is inside that place's lines.

Answer every place once; code refuses a place left out, a `fixed` place whose lines are unchanged, and a quoted line that
isn't in that place. List every file you edit now in `changes`, with the same fields as your fix's plan: its `why` is
either `test` with the full name of a test listed below, or `ticket` with words copied **word for word** from the ticket
below (at least 4 words, or a whole line). The ticket's key alone (`SONB-15`) is not a quote, and code refuses it.
Then build and run the tests with the commands given: code runs every check again on your new edits; if one fails you
get one retry with the failure, and if it fails again your edits are put back and your first fix stands. Don't change
anything else, and never edit the failing test.
