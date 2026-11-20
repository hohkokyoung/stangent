You get a **feature's approved acceptance tests** (each with the criterion it shows) and the **FSD sections** the
ticket touches. The feature is being built on its own branch. The FSD is the agreed description of what the software
does, written for the client and the PM in plain words.

Your job: **say in the FSD what the feature adds**, so the FSD keeps describing the software once the feature merges
(D426 (4)). Write only what the approved tests show, nothing more.

1. Pick the one section the feature belongs in, from the input.
2. Write one sentence per thing the tests show, in the section's own style: what the software does for its user
   ("Several series can be selected and tagged together."), never how it's built (no class names, endpoints, tables).
3. Where a sentence of the section is no longer true because of the feature, replace it: copy that sentence word for
   word into `replaces`. Otherwise leave `replaces` out and the sentence is added at the end of the section.
4. Each sentence names the approved tests it comes from by their numbers.

Each sentence is one line: no headings, lists, tables, line breaks or `<!--`. Code checks all of it, and the PM reads
it in the pull request before it's agreed.
