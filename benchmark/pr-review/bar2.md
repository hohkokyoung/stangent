# Phase 6's PR review: bar 2, posting (D544)

Frozen 2026-11-30, before any run and before the posting code was written. Free, no AI.

**Where:** a private scratch repo on the owner's GitHub account, `stangent-pr-scratch`, made with `gh repo create
--private` on the owner's yes (2026-11-30, "Yes, new session"); never public. It holds a tiny C# app and a test project.
Stangent's own files for it (`stangent.yaml`, the code graph, coverage, flows) are built locally in the clone and never
pushed. Every write goes to that repo only, through the owner's own `gh` sign-in; no token is stored.

**The runs**, all with `stangent pr review --base <base> --head <branch> --pr <n> --post`:

1. **Post.** `main` holds the app and its tests. A branch changes the app and changes one existing test's expectation
   (an assert's value), pushed, a PR opened. Run 1.
2. **Second push.** A second commit on the branch changes another existing test's expectation; pushed. Run 2. Then run 3
   with nothing new pushed.
3. **Rebase.** A commit on `main` adds lines above the test line run 1 flagged, so that line's number moves. The branch is
   rebased onto it and force-pushed. The graph is rebuilt at the new `main`. Run 4, with the new base.
4. **Fork.** A real fork PR needs a second GitHub account, which the owner hasn't got set up for this, so the fork refusal
   is checked with saved API answers instead: the PR answer saved from run 1, with its head repo changed to another
   owner's (and, a second case, removed, as GitHub shows a deleted fork). Said so in the result.

**What's read back:** GitHub's own answers after each run (`gh api` on the PR's reviews and review comments), saved
under `benchmark/results/2026-11-30-pr-post/`.

## Pass, each part

| Part | Pass when |
|---|---|
| (a) posts | after run 1: exactly one review by Stangent, state `COMMENTED` (never approve, never request changes); its body is the summary; one line comment per line finding whose line is in the PR's diff, each on its `path:line` on the head side (`side` `RIGHT`); a finding whose line isn't in the diff is in the summary instead, said so |
| (b) a second push edits the summary | after run 2: the summary review is the same review (same id), its body changed to describe the new head; run 1's line comments aren't posted again; the new finding is posted once. After run 3: nothing new posted at all |
| (c) a line shifted by a rebase isn't reposted | after run 4: run 1's flagged test line now sits at a different line number on the head, and no second comment carries its finding; the count of Stangent line comments on the PR is what it was after run 2 |
| (d) a fork PR is refused with a clear message | on both saved fork answers: exit code non-zero, error code `fork_pr`, a message that names the fork and says why nothing is posted; no write call made |

**Fail on any part:** D138's one fix attempt, then the same frozen runs on a fresh PR in the same repo.

The scratch repo stays after the run; deleting it is the owner's call, asked.
