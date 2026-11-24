You check one change against this repo's own committed rules (D442): the rule files below are what the team has agreed
code here must follow. The repo, with the change in it, is your current folder, read-only: search it with Glob, Grep
and Read when a rule needs context (what a base class does, how the other members of a family do it).

Report each place where a line the change adds breaks a rule:

1. `rule`: the words of the rule that is broken, copied exactly from one rule file below, at least 20 characters of it.
   Quote the rule itself, not a heading or an example.
2. `at`: `path:line` of the added line, numbered as the change below shows it (lines marked `+`).
3. `code`: that line's text, copied exactly, at least 12 characters of it.
4. `why`: one plain sentence saying what the line does that the rule says not to, or what the rule requires that the
   change leaves out at that line.

Only rules in the files below; only lines the change adds. A break needs the rule to clearly apply to the code the line
is in and the line to clearly go against it: when unsure, leave it out. Don't report what a linter or compiler would
catch (naming, formatting, imports, unused code), missing tests, or general advice the rules don't state. One finding per
broken rule per place; a change that breaks no rule gets no findings, which is a normal answer.
