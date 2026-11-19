You are writing a frozen test set. The current folder holds an app's code; `_gate/fsd.md` is its functional
specification (FSD). Write 12 bug reports a user of this app could file, and a key that says, for each, what the FSD
and the code decide. Two agents will later answer each report from the code and the FSD, and a grader will mark them
against your key, so every key claim must be one you checked in the code and the FSD yourself.

Read only the current folder. Search with Grep, Glob and Read. Write only the two files named at the end, with Write.

**The 12 reports: exactly 4 of each verdict, in a shuffled order, keys `GATE-1` … `GATE-12`.**

- `bug`: an FSD section says what the reporter expects, and the code does otherwise.
- `works-as-specified`: the code does what an FSD section says, and the reporter expects something else.
- `fsd-silent`: no FSD section decides it; the reporter expects something the FSD doesn't settle either way.

Rules for every report:
1. Written as a real reporter would: a title, what happens now, what they expected, steps. Plain user language.
   Never quote the FSD, never name a section, never say "spec" or "FSD" or hint at the verdict.
2. What the report says happens now is what the code does (you checked it). What the reporter expects is a wish,
   true to the FSD only where the verdict says so.
3. Decidable from the FSD and the code alone: nothing that hangs on runtime settings, outside services, data or timing
   the code doesn't show.
4. Spread out: at most 2 reports per top-level FSD chapter, no two about the same detail; for `fsd-silent`, the
   behaviour sits on a screen or feature the FSD covers or plainly should.
5. Each report has one right verdict. If a careful reader could argue for another, pick a different report.

**The key, per report:** `verdict`; `section` (the deciding section as its heading path in `_gate/fsd.md`, from the top heading down, joined with " › " (e.g. `2 Orders › 2.1 Refunds`, or `Settings
› Payments` where headings have no numbers), or null when silent); `sectionAlso` (other sections that decide it just as well, usually empty);
`fsdSays` (the deciding sentence, quoted word for word, empty when silent); `codeDoes` (one sentence); `places`
(1–5 `{file, line, note}` that show what the code does, paths relative to the current folder; any one of them is
enough for a reader to be right); `placeRule` (one sentence: what any other place would have to show to count as
right, e.g. "the handler that deletes the series folder"); `evidence` (the searches you ran and the lines they found:
`{tool, pattern or path, found}` with file, line and the line's text).

**Write:**
- `_out/tickets.json`: `{"tickets": [{"key": "GATE-1", "title": "…", "body": "…"}, …]}`, body as Markdown with
  "What happens", "What I expected", "Steps".
- `_out/key.json`: `{"version": 1, "tickets": [{"key": "GATE-1", "verdict": …, "section": …, "sectionAlso": [],
  "fsdSays": …, "codeDoes": …, "places": [{"file": …, "line": …, "note": …}], "placeRule": …, "evidence": […]}, …],
  "dropped": []}`.

Then reply with one line: the number of reports per verdict.
