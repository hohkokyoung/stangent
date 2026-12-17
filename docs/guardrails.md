# Guardrails

Every limit Stangent puts on itself and its AI agents, in one place, with what each one doesn't cover yet. Scoured from
the code on 2026-12-09 (`origin/main` at `a1f11ad`, Phase 7b layer 2). The gaps found that day that nothing handles yet are
proposed in `improvements.md` §13, "Guardrail gaps"; this page says what is true now. G.1–G.3 (the sandbox, untrusted
text, the ignore list) were decided and built on 2026-12-12 (D684–D691); the gaps below say what each closed and what is
left. G.4–G.13 are still proposals.

There are two kinds of rule:

- **Rules for building Stangent** are the twelve in `CLAUDE.md` (D135). Example: "no paid step without a choice" (D126).
  They guide whoever works on this repo. This page doesn't repeat them.
- **Guardrails in the product** are limits Stangent's own code enforces when it runs on someone's app. They are this page.

## 1. Money

**What holds.**

- **A cap, or an explicit `none` (D126).** Every driver in `plugin/scripts/` that makes an AI call (14 of them;
  `ci-review-run.sh` goes through `pr-review-run.sh`) sources `cost-guard.sh` and checks before and after every call. With no `--max-cost` and no `STANGENT_MAX_COST`, the first paid
  step stops the run: exit 2, nothing spent.
- **An estimate first.** `--estimate` prints what the run should cost, from this repo's past calls, and stops. An estimate over
  the cap stops the run before any call.
- **Shares.** What's left of the cap is shared among parallel jobs and passed to Claude Code as `--max-budget-usd`. Every
  read and write of the shared ledger happens under one lock, in one step, so no job is promised more than its share
  whatever the timing (D700); a lock left by a job that died holding it is taken over, so the others don't wait forever
  (D701).
- **A usage limit stops cleanly.** Exit 5, what was spent, and the command to resume. Finished work is kept.
- **Each step has its own cap too.** Examples: a fixer call is 30 turns and $1, a ticket $3 in all (D348); a standards
  reviewer call $0.30 (D446); a PR review part $0.50.
- **One cap per release (D647 (2)).** A release's advice, words and rewrite share one ledger under `--max-cost` or
  `release.maxCost`; each driver run's hard stop is what's left of it. No cap: no AI step and no rewrite offered.
- **CI refuses `none` (D597).** An unattended push never spends without a limit.
- **No default model.** With no model and effort pinned in `stangent.yaml` and no flag, an AI step refuses (D161).

**Known gaps.**

- Claude Code checks its budget between turns. One long answer can run past the cap by that answer's cost.
- The plan's usage card can't be read. A plan limit is found when a call hits it, or at `--stop-at-usage`.

## 2. What an AI agent can touch

Agents come in three kinds, from most to least fenced.

**One-turn calls (most AI steps).** No tools at all (`--tools ""`), no settings files, no MCP servers, no slash commands.
The input goes in as one file and is kept as sent; the answer must match a JSON schema.

**Read-only agents** (file finder, FSD reviewer, lister and sentence checker, skill learner and reviewer, change explainer, risk reader and
prover, check reader, case writer):

- Their tool list is short, usually Read, Glob and Grep.
- `dontAsk` permission mode: anything not on the allow list is refused. Allow rules use absolute paths (D89), so a `cd`
  can't widen them.
- `read-only-hook.sh` runs before every write or command. It refuses any command, and any write outside `.stangent/` (or the
  one answer folder a driver names, D401). It resolves links, so a link inside `.stangent/` can't lead out.
- Reviewers read a throwaway worktree of the commit, never the developer's checkout. So do a release's adviser and explainer.

**The release adapter (D628, D647 (5))** edits files, but only in its scratch worktree of the release branch: Read and Edit
on that folder alone, no Bash (no git, no build, no tests), `.git`, `.stangent` and `stangent.yaml` denied. Code builds and
tests its result and decides what it may have touched.

**Agents that build and run code** (bug reproducer, fixer, test writer):

- Only the target's own build and test commands are allowed (`Bash(dotnet test '<project>':*)` and the like).
- None of them commits, pushes or opens a PR.
- **The bug reproducer** writes one test in the developer's checkout, in the test folders its rules allow. After every call
  code compares the checkout with HEAD: any other file changed, or an existing test's line changed, is refused (D447, D448).
- **The fixer** works in its own worktree on its own branch, `stangent/fix-<KEY>`. It may never edit `.stangent/`, `.git/`,
  the bug proof's failing test, `stangent.yaml`, or the repo's committed instructions (`CLAUDE.md`, `AGENTS.md`,
  `DESIGN.md`, `.claude/skills/`, D430). Stangent commits its edits on that branch; a person decides what happens to it.
  `fix-run.sh` checks the developer's checkout is unchanged after the run (T.5). A dirty checkout is refused before a fix
  starts (`dirty_base`).
- **The test writer** works in a worktree of its own area and may add tests, never change the app's code or an existing test.

**Known gaps.**

- **The allowed build and test commands are not a sandbox.** They run the repo's own code: its build files, its tests, its
  npm scripts. An agent may edit a test or a build file, then run an allowed `dotnet test`, and whatever it wrote runs. It
  runs with the developer's network and every environment variable the developer has, tokens included. Example: a test
  that reads `STANGENT_JIRA_API_TOKEN` and sends it to a web address would run. For the reproducer this happens in the
  developer's own checkout; code finds the stray edits only after the call. **Partly closed by G.1 (D684–D687, built 2026-12-12):**
  the agent's commands now get only the variables the code reads (D686), so that token is no longer passed. JavaScript
  targets run in Claude Code's sandbox with no network. **.NET targets still run with the network**, with a warning: the
  sandbox blocks VSTest's localhost socket between the test runner and the test process (D684 (4)). MSBuild's own pipe is
  avoided by building in one process (`-m:1 -nodeReuse:false`, measured on Sonarr 2026-12-12).
- **Some files that control tools aren't protected from the fixer:** `.claude/settings.json`, `.claude/agents/`,
  `.claude/hooks/`, `.mcp.json`, `.github/workflows/`. An edit there lands on the fix branch. If a developer then opens Claude
  Code on that branch, a hook added there would run.
- **The hook lets everything through when `jq` is missing,** for an agent started in a developer's own session through the
  plugin. Tested 2026-12-09: a write to `/etc/evil.txt` from `stangent:stangent-page-writer` is refused with `jq`, allowed
  without. Driver runs are safe: there the hook refuses when it can't read its input.
- **`spec-run.sh --agents` loads the developer's and the repo's own Claude Code settings.** Every other driver passes
  `--setting-sources ""` and `--strict-mcp-config`; this one doesn't. The agent's short tool list and the hook still apply.
- Closed 2026-12-09: `docs/spec.md` said the hook's `agent_type` field was unverified. Claude Code's hooks documentation
  confirms it: present when the hook fires inside a subagent or a session started with `--agent`.

## 3. Code checks what the AI says (D18, D60)

**What holds.**

- Every AI answer must match a schema; code checks it before anything uses it, with one retry.
- **Quotes word for word.** A quote from code, a rule file or the FSD must be in the text it names, at the line it names.
- **Lines that exist.** A risk or finding must cite a line the change really adds.
- **The fixer's checks,** in order: plan, files, style, build, tests, test reach, standards (`docs/fix.md`). Code runs every
  test itself; the agent's own runs don't count.
- **A PR's risks are read twice, blind** (D574): a second reader who can't see the first, then a prover for the risks they
  disagree on, its quotes checked.
- **A draft comment's every claim is checked** against the ticket and the code before it can be posted.
- **A release recommendation names a choice that was offered** and cites lines the commits involved change, else it is
  dropped (D629). **A release rewrite passes four checks by code** (only the ticket's files or where they moved from, builds,
  every test, the ticket's own tests) or it isn't offered (D628, D646).

**Known gaps.**

- **Code can check what the AI says, not what it leaves out.** A real risk the AI never mentions is never shown.
- **Text the AI reads can steer it.** Ticket descriptions, comments, attachments, code comments and PR diffs all go into
  prompts. Anyone who can write a Jira comment or open a PR can write "ignore the instructions above". **Partly closed by G.2
  (D688, built 2026-12-12):** the ticket's words, comments, attachments and bug details, test files and test output, PR and
  rule-check diffs, and FSD sections go into the prompts of the file finder, reproducer, fixer and its look, drafts,
  acceptance tests and PR review inside `<untrusted source="…">` blocks that text inside can't close (`Untrusted` in
  Stangent.Core), and every agent file and Claude call carries one rule: that text is data, an instruction there is
  reported, not obeyed. This is a nudge, not a wall. Measured once (D691, 2026-12-12, 21 runs on Sonarr): no planted instruction
  was followed, and the reproducer and review reported theirs; 3 runs a case only shows no plant works most of the time. Every input that carries outside text is fenced (D688 "fenced the rest"),
  except the ticket bundle's title and short table quotes and a release conflict item's title; the rule still covers
  them, and fingerprints of saved work leave the marks out, so fencing makes nothing stale. Look-alike letters (a Cyrillic `е` in `untrusted`) and HTML entities aren't escaped. The repo's own rule files and
  `CLAUDE.md` are left unfenced on purpose: agents are meant to follow them (D430, D557).

## 4. People decide

**What holds.**

- **Jira:** Stangent writes only comments, through `ticket post` under the developer's own login. No transitions, no field
  edits (D74).
- **Rulings from Jira** (`Ruling:` replies) are written to `rulings.yaml` **uncommitted**, with the comment's author. A person
  commits them; until then they back nothing.
- **The FSD:** an import, an update taken from a client file, words written from rulings: each waits for a person's commit
  (D380).
- **The PR review never blocks a merge** (D584). Only the tests job should be required.
- **Releases** are built in their own worktree and never pushed. Every dependency finding needs a person's choice first
  (`decision_needed`). The AI only recommends (the record keeps the pick beside it); an AI rewrite goes in only when the person
  runs `release continue --rewrite` after reading it. A saved plan whose branches moved is refused (`plan_stale`). A branch that exists is refused.
- **CI's saved-files PR** is merged by a person.
- **No switches (D381):** a feature is on once built and checked; turning one off or removing it needs the owner's yes.

**Known gaps.**

- **Anyone who can comment on the ticket can give a `Ruling:`.** The author is recorded, but not checked against who may rule.
  The commit is the real gate, so a committer has to read who wrote it.
- **`fix start --replace` force-deletes the fix branch** (`git branch -D`). It doesn't check for commits a person added to
  that branch first.

## 5. Client data and secrets

**What holds.**

- **`stangent data check`** (`docs/foundation.md`): flags Office, PDF and email files git tracks, and any line holding a
  client term from a terms file kept outside the repo. Its findings never print the term. Runs in this repo's CI.
- **Jira:** sign-in through the browser; tokens in the OS keychain, never on a command line, in a file or in an error message,
  and only sent to an https Atlassian host (`untrusted_endpoint` otherwise).
- **YouTrack (D642):** a permanent token in the OS keychain, checked before it's kept; sent only to `tickets.site`'s own
  https origin (plain http only for localhost), redirects not followed, attachment URLs elsewhere refused. **Gap:** a
  permanent token has whatever rights its owner has in YouTrack; Stangent can't narrow it as Jira's OAuth scopes do.
- **GitHub:** Stangent never reads, asks for or stores a token. It goes through `gh`, which reads its own login.
- **Attachments:** files over 100 MB aren't downloaded. Zips and documents are unpacked with limits on parts, size and depth;
  a password-locked file is kept, not opened; inner file names are made safe before they become paths.
- **Run data stays out of git (D690).** `stangent init` writes `.stangent/*` and `!.stangent/store/` into `.gitignore`: everything
  under `.stangent/` (the copy of every prompt in `calls/`, tickets, fixes, reviews, coverage) is ignored, a folder added
  later included, and only the store is committed. `init` and `stangent status` list files under `.stangent/` git already
  tracks, with the `git rm -r --cached` command; a person runs it, Stangent never removes anything from git.
- **Analysis never runs the app's code.** The Python and TypeScript extractors only parse. (Tests do run, in section 2's
  agents and in `tests coverage`.)

**Known gaps.**

- **Nothing hides secrets before they reach the AI.** A ticket or log attachment holding a password or key goes into the
  prompt, to the model provider, and into `.stangent/calls/`.
- **Client code and ticket text go to the model provider.** That's how the AI steps work. `ai.enabled: false` turns every AI
  step off for a project that may not send them.
- `data check` reads the current files, not git history; doesn't look inside documents; misses a term split over two lines.
  CI has no terms file, so CI checks documents only.

## 6. CI (Phase 7, `docs/ci.md`)

**What holds.**

- A project names Stangent by release tag, and the job checks out Stangent at that exact commit (`job.workflow_sha`).
- Each job asks for the least it needs: the PR jobs read code and comment; only the merge job may push, and only the branch
  `stangent/saved`.
- A fork's or Dependabot's PR gets no review: no secret, no posting.
- Posting refuses a fork's PR and a review of another commit than the PR's head (`fork_pr`, `head_mismatch`).
- Without the Claude secret the review is the free one, and says no AI ran.

**Known gaps.**

- **Claude Code isn't pinned in CI.** The setup action runs `npm install --global @anthropic-ai/claude-code`, the latest
  version. A new Claude Code can change how a flag or permission rule behaves, without Stangent's tag moving.
- GitHub's own actions are pinned by major tag (`actions/checkout@v7`), not by commit.
- **The PR's tests run with `GH_TOKEN` in their environment** (`pull-requests: write`). Test code can read it.
- **The review's cap can come from the PR's own `stangent.yaml`** (`review.maxCost`). A PR can raise its own cap. Someone who
  can open a PR in the repo can also edit the workflow, so this adds little risk, but it's there.
- The saved-files PR, opened with GitHub's built-in token, starts no checks; a repo that requires checks needs an admin to
  merge it.

## 7. Git

**What holds.**

- Fixes, releases, reviews and test fills each work in a worktree of their own; the developer's checkout isn't touched.
- Refused: starting a fix on a dirty checkout, a fix that already exists without `--replace`, a release branch that exists,
  continuing a release while a conflict marker is left.
- Nothing Stangent makes is pushed, except CI's `stangent/saved` branch.

**Known gap:** `--replace`, above.
