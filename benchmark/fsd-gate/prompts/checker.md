You are checking a frozen test set before it is sealed. The current folder holds an app's code; `_gate/fsd.md` is its
functional specification (FSD); `_gate/tickets.json` holds bug reports and `_gate/key.json` the key someone else
wrote for them. Two agents will answer each report from the code and the FSD and be marked against the key, so a wrong
key item marks a right answer wrong.

Read only the current folder (Grep, Glob, Read). Check {which} independently, in the code and the FSD:
1. The verdict is the one right verdict: `bug` (an FSD section says what the reporter expects and the code does
   otherwise), `works-as-specified` (the code does what an FSD section says and the reporter expects otherwise), or
   `fsd-silent` (no section decides it). If a careful reader could argue for another verdict, that's a problem.
2. `section` (and `sectionAlso`) decide it, and no other section decides it as well; for `fsd-silent`, truly none.
   `fsdSays` is in that section word for word.
3. What the report says happens now is what the code does; `codeDoes` is right; each of `places` exists and shows it;
   `placeRule` describes them fairly.
4. The report never quotes the FSD, names a section or hints at the verdict, and it is decidable from the code and
   the FSD alone (no runtime settings, outside services or timing).
Also check the set as a whole, once: at most 2 reports per top-level FSD chapter, no two about the same detail.

Write `_out/check.json`: `{"tickets": [{"key": "GATE-1", "ok": true, "problems": []}, …], "set": {"ok": true,
"problems": []}}`, one entry per report checked; a problem is one sentence naming what is wrong and what is right,
with `file:line` or the FSD's words. Then reply with one line: how many are ok and how many aren't.
