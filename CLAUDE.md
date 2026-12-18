# CLAUDE.md — stangent

A set of independent products that together run an agentic, as-deterministic-as-possible
software-engineering pipeline: requirements → code → tests → PR → deploy → tickets.

## Read first

**Every session:** this file and `roadmap.md`. Everything below it, look up when the work needs it.

| File | What it holds |
|---|---|
| `roadmap.md` | **Read this first.** Where we are, what's next, the phases, and everything decided but not built. |
| `questions.md` | Questions still open, sorted by when they need answering. |
| `decisions.md` | One line per decision (D1, D2, …). Full entries, with reason and cost, are in `decisions/`: `grep -n "^## D120 " decisions/*.md`. |
| `improvements.md` | Ideas not decided yet. Built or rejected ones are in `improvements-done.md`. |
| `OVERVIEW.md` | The project in plain words, part by part, for the owner. Update it when a layer changes status. |
| `spec.md` | The owner's original brief. Don't edit it except to add items the owner asks for. |
| `phases/` | One file per started phase: its plan and end-of-phase report. |
| `docs/phases.md` | How a phase is recorded, reported and changed. |
| `docs/cli-conventions.md` | What every `stangent` command prints and returns. |
| `docs/foundation.md` | The evidence contract, the permanent-id ledger, the client-data check, coverage, driver tests. |
| `docs/code-graph.md` | The code graph: points, lines, labels, detectors, Python, impact answers. |
| `docs/spec.md` | The spec: reference pages, the FSD import, links, findings and decisions (Phase 2); the FSD as chapter files, `fsd check`, `fsd write`, a new file compared and `fsd take` (phase fs). |
| `docs/flows.md` | Flows (rebuild layer 3): starts, the walk, files under `specs/flows/`, `flows build`, `show`, `check`. |
| `docs/pages.md` | Pages (rebuild layer 4): the summary code cuts from flows, `pages summary`, `prepare`, `check`, the writer and its checks. |
| `docs/tickets.md` | Tickets: Jira through the MCP, YouTrack through REST (D642), pull, starting points, the bundle, bug proof, drafts (Phase 3). |
| `docs/fix.md` | The fix loop: one fix agent per bug on its own branch, the five checks, caps, the report (Phase 4). |
| `docs/design.md` | The design system (`DESIGN.md`, tokens, the page) and project skills: what agents get, the style check, the `ui-design` skill, the allow-list, skills learned from the code, checking a change against them (D424, D429–D432, D439, D442, D443). |
| `docs/tests.md` | Phase 5: `stangent tests coverage` and which tests run each part of the app. |
| `docs/groups.md` | Which feature each behaviour belongs to, with its tests: the order code decides in, a person's answers, what's undecided (D761). |
| `docs/pr.md` | Phase 6: `stangent pr review`, what a change touches and what's risky, for a senior (D539–D546); posting (D555); the AI standards check (D557). |
| `docs/ci.md` | Phase 7: `stangent ci tests`, `ci prepare`, `ci main` and `ci-review-run.sh`; kept AI sections, the saved-files PR, "tested by" kept (D576–D593). |
| `docs/releases.md` | Phase 7b: `stangent release plan`, each ticket's commits, what the target lacks, the dependency check, migrations (D615–D632); `release build`, `continue`, `drop`, the conflict summary, the record (D633); `release open`, `status`, `jira`, `back-merge`, the code host, the records MR (D637); layer 5's AI steps under one cap per release, advice, words, the rewrite, `release-run.sh`, `/stangent:release` (D645–D647); the release check laid out for the reader, a record's next step as it stands (D650). |
| `docs/dashboard.md` | Phase 8: `stangent dashboard` on 127.0.0.1, its API, the truth map page's status rule, Home, ruling from the page, the FSD's words and Save (D705), the React pages in `tools/dashboard/` and how they're built and checked (D673, D674). |
| `docs/guardrails.md` | Every limit Stangent puts on itself and its agents (money, what agents can touch, code checks, people decide, client data, CI, git), each with its known gaps; proposed fixes in `improvements.md` §13. |
| `benchmark/README.md` | Running the benchmark: full-history clones, per-repo configs, scoring commands. |

## How to work here

- **Grill before building.** The owner wants to be challenged: ask one question at a time,
  give a recommended answer, doubt assumptions, and say plainly when something won't work.
  Use plain language and concrete examples.
- **Record decisions as they're made.** In the same turn: the full entry at the end of the newest file in
  `decisions/`, one line in `decisions.md`, and an answered question moved out of `questions.md`.
- **An item's file is its status (D134).** Not decided: `improvements.md`. Decided, not built: `roadmap.md`.
  Built or rejected: `improvements-done.md`. When its state changes, move it. Never add a second copy or a mark.
- **Never assume across projects.** Nothing from other repos on this machine applies here.

## Rules for all work (D135)

Short forms. If one differs from its decision's full entry, the entry wins.

1. **The AI proposes and code checks (D18).** If code can't check it, a person approves.
2. **Phase changes ripple (D20).** When a finished phase changes a contract, bump its version and mark
   consumers `needs review` in `roadmap.md`; never change downstream phases automatically.
3. **Grill each phase when it starts (D22),** not all upfront.
4. **Git holds what people decide (D7, D25).** Anything code can regenerate stays out.
5. **One `stangent` CLI (D23, D110).** Products go through it, and its core stays C#.
6. **AI steps have three parts (D60).** The CLI prepares the input, an agent writes the output, the CLI checks it.
7. **A separate agent with a fresh context judges whether work is right (D61).** Paused while building (D120).
8. **Build first, test later (D120, D381).** No switches: a feature is on once built and fresh-checked; one that looks useless is raised with the owner, never turned off or removed without their yes.
9. **No paid step without a choice (D126).** A cost cap, or an explicit `none`.
10. **Nothing is dropped silently (D111, D116).** What can't be brought in exactly is listed.
11. **Permanent ids are never renumbered or reused (D117, D118).**
12. **No client data in this repo (D113).**

## Commands

```bash
dotnet build                     # everything (warnings are errors)
dotnet test                      # xUnit v3 on Microsoft.Testing.Platform
dotnet run --project src/Stangent.Cli -- phases check     # D20 dependency check
dotnet pack src/Stangent.Cli -c Release                   # → artifacts/packages/stangent.*.nupkg
benchmark/run.sh <label> <stangent args...>               # D6 benchmark; results/ is committed
dotnet run --project benchmark/Stangent.Benchmark -- <clone>   # D28 scoring (needs full history + a built graph)
npm --prefix tools/ts-extractor ci && npm --prefix tools/ts-extractor test   # the TypeScript extractor (D30)
npm --prefix tools/ts-extractor run build                 # → dist/, shipped by the dotnet build (built automatically if missing)
plugin/scripts/spec-run.sh --jobs 4 --max-cost 5 --for-ticket <key>   # pages a ticket needs (I.1); --stale, --new, --all
plugin/scripts/spec-run.sh --jobs 4 --max-cost 5 --all    # --estimate shows the cost first; Phase 2 AI steps through headless Claude Code (STANGENT= to point at a build)
plugin/scripts/ticket-run.sh --max-cost 5 --prove --questions <KEY>... # Phase 3: pull → points → bundle → proof → drafts, headless
plugin/scripts/fsd-review-run.sh --max-cost 8 <doc>       # layer 5 (D341): two reviewer runs → review-check → review-merge, headless
plugin/scripts/fsd-sentences-run.sh --max-cost 5 <doc>    # D802, D806 (paid): each FSD sentence nothing speaks of yet, answered with its reason, a section per call; --estimate, --trial --section S
stangent flows build && stangent flows check              # rebuild layer 3: flows from the graph (D170–D184)
stangent graph value MediaBrowserSettings.Host --format md   # D458: where a value goes, forward to where it leaves the app; each place 🟡
stangent fsd import <file>                                # phase fs: the first import writes specs/fsd/<doc>/chapters/; committing them approves it
stangent fsd check <doc>                                  # before every FSD commit: ids on new headings, refusals, what the commit approves (D380)
stangent fsd migrate <doc>                                # once, for a document imported before phase fs
stangent fsd write <doc>                                  # the PM's own words from rulings, uncommitted; then fsd check, read the diff, commit
plugin/scripts/fsd-write-run.sh --max-cost 2 <doc>        # also drafts "the code is right" rulings by AI, checked by fsd write-check (paid)
stangent fsd write <doc> --section S-0025 --flow <id> --words "…"   # D755: the PM's sentence for a behaviour no sentence mentions, linked to it
stangent fsd import <newfile> --id <doc>                  # a later client file: compared in .stangent/fsd/<doc>/compare/, never imported over (D385)
stangent fsd take <doc> --all-updates                     # copy in what only the file changed (or name sections); then fsd check, commit
stangent fsd export <doc> --whole                         # the whole FSD as one Markdown file, outside git, markers off
stangent fsd export <doc> --read                          # D706: a copy to read: title, version, contents, one sentence per line (the dashboard's /fsd prints it to PDF)
stangent jira login                                       # browser sign-in to Atlassian's MCP v2; token in the OS keychain
stangent youtrack login --site acme.youtrack.cloud        # D642: YouTrack's permanent token, checked, into the keychain; adapters.tickets: youtrack
plugin/scripts/fix-run.sh --max-cost 3 --context bundle <KEY>...  # Phase 4: fix start → stangent-fixer → fix check → report; never pushes
stangent fsd rulings-check <doc>                          # rulings → truth-map.json and the PM's view: specs/fsd/index.md, specs/fsd/<doc>/view/ (D415)
plugin/scripts/fsd-view-run.sh --max-cost 1 <doc>         # the view's linked flows in plain words (D416, paid): fsd view → stangent-view-writer → fsd view-check
stangent design init && stangent design page --screens  # D429: DESIGN.md drafted from the app's CSS; the page, each screen light and dark
stangent skills add ui-design && stangent skills check   # D432: three pinned design packs and a conductor; flags; then the developer commits
plugin/scripts/skills-learn-run.sh --max-cost 2              # D439: skills learned from the code, each rule's cited lines checked; then the developer reads and commits
plugin/scripts/skills-review-run.sh --diff F --max-cost 0.3  # D443: a committed change checked against the repo's rule files; findings checked by code
stangent pr review --base main --format md                 # Phase 6: what a change touches, its impact, tests, ⚠, changed test expectations (D539–D546)
plugin/scripts/pr-review-run.sh --base main --head B --max-cost 0.5   # Phase 6: plus what changed, before → after, by AI (D561), then the base's committed rules checked by AI (D557), one cap; --pr N --post posts
stangent fsd rule-on <doc> feature:<id> remove               # D762: a whole feature the FSD never mentions goes out of the app (or clear; flow:<id> for one behaviour)
stangent groups                                            # D761: which feature each behaviour belongs to and why; specs/groups.yaml holds a person's answers
plugin/scripts/groups-run.sh --max-cost 0.5                # D761 (paid): an AI decides what code can't place, once; answers in specs/groups-ai.json, checked by code
stangent ci tests --base main                              # Phase 7: the tests a change needs, picked by the map and run (--full: the whole suite)
plugin/scripts/ci-review-run.sh --base origin/main --head SHA --pr N   # Phase 7: ci prepare, then the review posted under review.maxCost
plugin/scripts/ci-setup.sh                                 # Phase 7: build Stangent as the shared recipes do (.github/workflows/pr.yml, main.yml); prints the bin folder
stangent ci main                                           # Phase 7: saved files rebuilt from main; --push puts them on one PR and re-reviews open PRs
stangent release plan PROJ-12 PROJ-13 --source dev --to uat --format md   # Phase 7b layer 1: tickets' commits, what uat lacks, dependencies; reads only
stangent release build PROJ-12 PROJ-13 --source dev --to uat --format md  # Phase 7b layer 2: the branch in .stangent/releases/, stops on a conflict; never pushes
stangent release continue --take ticket                                    # or --take target, or after fixing by hand; `release drop <KEY>` drops a ticket
stangent release open                                                     # Phase 7b layer 3: push the built branch, its one MR, the record to stangent/releases
stangent release status --push                                            # merged? by whom? the deploy's checks on the merge commit, into the records
stangent release tickets --branch release/2026-12-07                      # after a passed deploy: the tracker list shown; then --post posts exactly it (D654; `release jira` still works)
plugin/scripts/release-run.sh advise --plan plan.json --max-cost 1        # Phase 7b layer 5 (paid): advice at a choice; `explain` the words per ticket; `rewrite` the AI rewrite (D647)
stangent audit PROJ-12 --format md                         # AU.3: a ticket's story in order: pulls, runs and their cost, state changes, kept runs, versions used
openssl rand -hex 32 | stangent github webhook-secret      # D816: the push webhook's secret in the keychain; GitHub posts pushes to the dashboard's `webhook` address
stangent dashboard                                         # Phase 8: the pages on 127.0.0.1 (a free port, --port N); the PM rules, words, Save commits specs/fsd/<doc>/ (D674, D705); Ctrl+C stops
npm --prefix tools/dashboard ci && npm --prefix tools/dashboard test   # the dashboard's pages: colour test and page tests; `dotnet build` builds them
```

Python analysis needs `python3` (3.9 or newer), as frontends need Node: without it, `python_missing` in `loadErrors` and the rest still builds. The extractor is `tools/py-extractor/stangent_py_extract.py`, one standard-library file, copied beside the stangent assemblies (`py-extractor/`); `STANGENT_PY_EXTRACTOR` points elsewhere. It only parses: an app's code is never imported or run.

Frontend analysis needs Node. The extractor bundle and TypeScript's lib files are copied beside the
stangent assemblies (`ts-extractor/`); `STANGENT_TS_EXTRACTOR` points elsewhere for development.
