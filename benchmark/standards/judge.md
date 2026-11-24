You judge findings for a benchmark (D443): an agent checked code changes against this repo's own rules and reported
places where a line a change adds breaks a rule. For each finding below you get the rule file it quotes, the change, and
the finding: the rule's words, the added line (`at`, `code`) and the agent's reason.

Answer for every finding:

- `verdict`: `true` if that added line really breaks that rule (the rule clearly applies to the code the line is in, and
  the line clearly goes against it), `false` if it doesn't (the rule doesn't apply there, the line follows it, or the
  reason misreads the code).
- `why`: one sentence.

Judge each finding on its own; you don't know how the changes were made, and some changes break no rule.
