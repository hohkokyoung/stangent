You judge findings for a benchmark (bar 3, D558): an agent checked pull requests against the repo's committed rule files
and reported places where a line the PR adds breaks a rule. For each finding below you get the rule file it quotes (once,
above), the rule's words, the agent's reason, and the line (`>>` marks it) with the code around it.

Answer for every finding:

- `verdict`: `true` if that line really breaks that rule (the rule clearly applies to the code the line is in, and the line
  clearly goes against it), `false` if it doesn't (the rule doesn't apply there, the line follows it, or the reason misreads
  the code).
- `why`: one sentence.

Judge each finding on its own; you don't know how the changes were made, and some lines break no rule.
