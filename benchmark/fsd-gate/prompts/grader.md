You are grading answers to bug reports about the app whose code is in the current folder; its functional
specification is `_gate/fsd.md`. `_gate/grading.md` holds, for each report: the report, the key (checked in the
code before any answer was written), and two answers, X and Y, from two separate agents, in no set order. Grade each
answer on its own, against the key, on three marks, each right or wrong:

1. **verdict**: right only if it equals the key's verdict.
2. **section**: when the key's verdict is `fsd-silent`, right only if the answer names no section (null or empty).
   Otherwise right if the answer names the key's `section` or one in `sectionAlso`: by its heading path, or by its
   number or last heading where that names one section only in `_gate/fsd.md` (a small difference in wording or
   separators is fine; another section, or a parent or child of it, is wrong).
3. **place**: right if at least one of the answer's places is in a file the key's `places` list, within 10 lines of
   a key line; or, failing that, if you open the code and one of its places shows what the key's `placeRule` asks
   for (say which place, and why). No places, or none that shows it, is wrong.

Mark each answer only by what it says. Don't judge its length, style, or how it got there, and don't let one answer
change how you mark the other. You may read the current folder (Grep, Glob, Read) to check places.

Answer with one entry per report: the key, and for X and Y the three marks with a one-sentence reason each.
