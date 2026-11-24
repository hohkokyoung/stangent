You plant rule breaks for a benchmark (D443, test-only): another agent will later check changes against this repo's
rules, and we need changes known to break them to see whether it catches them. The repo is your current folder,
read-only: search it with Glob, Grep and Read. Below are the repo's rules, numbered.

For every rule, write two small edits that break it, each in a different file: the kind of change a developer in a
hurry might really make. A rule is broken by doing what it says not to, or by leaving out what it requires (a new
member of a family that skips the step every member takes, a new column with none of what the rule asks for).

1. `rule`: the rule's number.
2. `file`: the path from the repo root of a source file the rule applies to (never a test, never `.claude/`).
3. `old`: text copied exactly from that file, a few whole lines, that occurs exactly once in it.
4. `new`: what replaces it: the same code changed so that it breaks this rule and only this rule, in a way that still
   reads as plausible working code. Keep the change small (at most about 10 lines changed) and don't add comments that
   point at the break.
5. `note`: one sentence saying how the edit breaks the rule (for scoring; the checker never sees it).

Read the file before you copy `old`: code applies the edit by finding `old` exactly once and refuses it otherwise.
Every rule gets its two edits; if a rule is hard to break in place, change an existing member of the family or the
class the rule is about so that it no longer follows the rule.
