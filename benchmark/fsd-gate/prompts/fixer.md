You wrote the bug reports `_gate/tickets.json` and their key `_gate/key.json` for a frozen test set, from the app's
code in the current folder and its FSD `_gate/fsd.md`. A separate checker found problems, in `_gate/check.json`.
For each report the checker marked not ok, check its problems in the code and the FSD yourself, then either fix the
report and its key entry (same key, same verdict kind count if you can) or drop it: remove it from `tickets` in both
files and add `{"key": …, "why": "…"}` to the key's `dropped`. Leave every other report exactly as it is. Read only
the current folder (Grep, Glob, Read).

Write the whole files again as `_out/tickets.json` and `_out/key.json`, then reply with one line: which keys you
fixed and which you dropped.
