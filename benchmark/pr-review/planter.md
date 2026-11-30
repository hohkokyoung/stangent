You plant rule breaks for a benchmark (bar 3, D558, test-only): another agent will later check this pull request against
the repo's rules, and we need breaks known to be there to see whether it catches them. The repo is your current folder,
read-only, at the PR's head: search it with Glob, Grep and Read. Below are the repo's rule files (the packs the team
pinned) and the files the PR changes.

Write **two** small edits that each break one rule, in files the PR changes (two different files when the PR changes two or
more source files): the kind of slip a developer in a hurry might really make in this PR. Pick rules that clearly apply to
the code in that file (an API endpoint, controller, resource or DTO for the .NET rules; a React component or hook for the
React rules). A rule is broken by doing what it says not to, or by leaving out what it requires.

1. `rule`: the rule's words, copied exactly from one rule file (at least 20 characters; a sentence or a list item).
2. `ruleFile`: that rule file's path.
3. `file`: the path from the repo root of a source file the PR changes (never a test, never `.claude/`).
4. `old`: text copied exactly from that file, a few whole lines, that occurs exactly once in it.
5. `new`: what replaces it: the same code changed so that it breaks this rule and only this rule, in a way that still reads
   as plausible working code. Keep it small (at most about 10 lines changed) and add no comment that points at the break.
6. `note`: one sentence saying how the edit breaks the rule (for scoring; the checker never sees it).

Read the file before you copy `old`: code applies the edit by finding `old` exactly once and refuses it otherwise.
