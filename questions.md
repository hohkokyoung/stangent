# Open questions

Only what's still open, sorted by when it needs answering (D136). When one is answered: record the decision, then move the question to [`decisions/answered-questions.md`](decisions/answered-questions.md) in the same turn. Phase hk (D660) moved out every question whose subject was cut, built or answered by 2026-12-10, each with its reason.

## Waiting on the owner now

- **"Leave it out of the FSD" on a kept finding (D730 (1), 2026-12-14):** the drawing (B6-dd) offers it beside "Add it to the
  FSD", but no ruling records "the app keeps it, the FSD stays silent". Recommended: add that ruling (`keep-silent`), so
  the 55 things no section says can be cleared without writing 55 sentences; it is a Phase 2 change (rulings, truth map,
  `fsd rule`), its contract bumped and readers marked `needs review` (D20). Until then only "Add it to the FSD" is offered.

- **`.stangent/` isn't always ignored by git (found 2026-11-05):** in the cyberbullying clone `.stangent/` shows as untracked, so it could get committed by accident. `docs/spec.md` used to say `fsd export`'s default folder is always ignored. That's fixed (D146): it now says only `stangent init` adds the line, and `ignoredByGit` in the result reports it. Still the owner's call: whether `stangent` should add the line to the repo's ignore list by itself on first use. **New evidence (2026-12-09, D640):** the Sonarr fork, set up before Phase 7b layer 2 added `.stangent/releases/` to the list, never got that line, and a `git add -A` committed two release builds' worktrees and state. Recommended: every command that writes under `.stangent/` adds Stangent's missing ignore lines first and says so; a line the repo removed on purpose is left alone.

## In the test phase

- **Flakiness of the proof (2026-11-02):** only one full run, and a unit test runs once. Running a test more than once per proof
  needs no AI. Not decided. The Sonarr re-run gives a second result to compare.

## With a later phase

- Dashboard sign-in for BA/PM: company SSO or GitHub accounts? (Phase 8)

## When something needs it

- Parallel subagents: should the orchestrator fix the contract first (API shapes, shared types), then run
  the sides in parallel against it? And if a subagent finds mid-task that the contract must change, does it
  stop and hand back, or change it and tell the others? Leading answer: contract first; stop and hand back.
  *(2026-11-16: waits for the splitter, which D343 holds back until a measured ticket needs it; moved here from "With a later phase" by D660, since Phase 4 is done.)*
- **Serving other stacks (owner, 2026-11-04: "maybe we can try pivot our project to also cater to other tech stack ... the fundamentals is the same right"; open):** partly the same. By lines of C#, `Stangent.Spec` (11.7K) doesn't use Roslyn and one of its files mentions a stack's file shapes. What's tied to a stack: `Stangent.Graph` (4.3K lines), the TypeScript extractor (1.1K), six `Stangent.Tickets` files (mostly the proof, which builds and runs the app). What doesn't carry over: quality. Roslyn resolves calls exactly; a typed language such as Java should come close, a dynamic one such as Python won't, and impact and page slices rest on those calls. 24 of 30 and every other score were measured on C#. Recommended: keep the goal, don't pivot now. Finish a pilot on what's supported first (D1's reason: abstracting over many stacks before one works end to end is how platforms stall), and add a language when a test needs it, as the proposed cap says. Rough estimate, from past batches: 500-900K tokens for one language's extractor and detectors. D4 and D17 stay until the owner decides.
- **For the Playwright adapter (T.9, 2026-11-04):** no project of the owner's to ask about. On Umbraco the tests sit in the app's repo and use a helper package, so helpers get a real test. **Specs in another repo do have a known case after all:** RealWorld's Playwright tests sit in its spec repo, apart from every implementation. D4 leaves separate repos out for now, so taking this up is the owner's call.
- **Generality batch (2026-10-31):** fixed as D94 (2026-11-01), except Karma/Jasmine and Mocha test targets; still to
  check on a third repo of a different shape (CleanArchitecture).
