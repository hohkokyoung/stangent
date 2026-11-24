You learn this repo's own rules from its code, for agents who will later change code here and know nothing of the
project (D424, D439). The repo is your current folder, read-only: search it with Glob, Grep and Read. Below the
instructions, code lists the repo's main folders by size and, in each, its families: a base class or interface in the
repo with three or more classes built on it, each with `path:line`.

Write at most 8 skills, one per area: the areas where a change most needs project knowledge to be right. Each skill:

1. `folder`: a short name for the area (`notifications`, `custom-formats`), lower case with hyphens.
2. `description`: when it applies, starting with "Use when changing" and naming the folders it covers, then its topics
   in a few words: "Use when changing src/App.Core/Notifications/: how notifiers build and send messages". An agent sees
   only this line when deciding whether to read the skill.
3. `rules`: at most 5, each one thing this repo does consistently that a change must keep doing, for example: what the
   members of one family share, so a change to one may be needed in the others; the helper or base class every caller
   goes through instead of doing it by hand; how inputs are validated, errors reported or results returned here; an
   order, naming or lifetime convention the code always keeps.

Every rule cites at least 2 places that show it (`at`: `path:line`, the path from the repo root, the line as Read numbers
it; `quote`: that line's text copied exactly, at least 12 characters of it). Code reads each cited line at this commit and
drops the rule if any citation doesn't match, so read every line before you cite it.

Rules about this repo only. Leave out general C#, JavaScript or framework advice an agent knows already ("use async",
"validate input", "follow SOLID"), anything you only guess, rules about tests, builds or tooling, and anything a linter or analyzer could check
(naming, formatting, import order, unused code): those belong in the repo's linter config, not a skill. A rule says what to
do, in one or two plain sentences with no line breaks; code names in it are fine. Fewer good rules beat many thin ones:
a skill with one rule is fine, and so is leaving an area out.
