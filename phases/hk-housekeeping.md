---
phase: hk
name: housekeeping
status: done
consumes: {}
provides: {}
---

# Housekeeping

**Grilled 2026-12-10 (D658).** Before the guardrail gaps (`improvements.md` §13), bring the project's own records back in
step with the code. Free: no paid step, no AI in a benchmark clone. Owner: "lets do ABCD"; every pick below that isn't the
owner's is my call under the standing rule ("follow ur call, just keep going"), stated so the owner can overrule.

## The plan

**A. Clear every "needs review" (D20 step 4).** The ten phases `stangent phases check` lists as stale: 1a, 1b, 1c, 1d, 2a, 2b,
2c, 3, r2, r3. For each contract a phase consumes at an old version (`cli-conventions` 3 → 4, `telemetry-event` 2 → 3,
`code-graph` 4 or 6 → 7, `source-document` 3 → 4, `ticket-bundle` 2 → 3, `bug-proof` 1 → 2, and any other the check names):
read the decision that bumped it for what changed, find the phase's code that reads those fields (grep), and either confirm it
doesn't read them or fix the reader at its root. Then bump the phase's `consumes`, run its targeted tests, write a dated
"Reviewed 2026-12-…" line in its phase file (as D608 did for 5, 6, tm), and set its status back to what it was before
(done, or in progress for 1d → see C). Bar: `phases check` lists no stale phase; each phase's targeted tests pass; the full
suite once, at the end.

**B. The paperwork.** (1) `roadmap.md` "Where we are": rewritten to today in a few lines (what is done, what is parked, what
is next), the old dated bullets left to the phase reports and decisions they already point to, nothing dropped that lives
nowhere else. (2) "What's next": the 2026-11-04 list, never confirmed, replaced by today's order: this phase, then grill the
guardrail gaps G.1–G.3, then the audit gaps (D638), then Phase 8. (3) "Checks owed": each item still owed kept; each made moot
by a cut (D342, D323, D381) moved out with why. (4) `questions.md`: each open question whose subject was cut, built or
answered moves to `decisions/answered-questions.md` with a one-line reason and the decision that settled it; still-live ones
stay, re-sorted (D136). (5) The owed live checks of Phase 7b (a real GitLab deploy result, D644; Jira's own move): set aside by
the owner, kept as known gaps in 7b's report, waiting on nothing.

**C. The two half-open phases.** r4 (pages): "in progress" since layer 4 was parked (D323) → **done, with known gaps**: gates 1
and 2 pass, gate 3 not passed, layer 4 parked with its first fixes listed; an end-of-phase report if it has none. 1d (agent
fitness): part 2 "to be grilled or dropped" → **dropped**: Phase 4 built and measured the agents with the graph since
(D343–D484), which is what part 2 was to find out; 1d done with part 1 reported.

**D. Old git worktrees** (owner: "i dont care the worktrees if they are already in main or already not needed"). A worktree
goes when its branch's tip is already in `main` and it has no uncommitted or untracked change: `git worktree remove`, then
`git branch -d` (which refuses an unmerged branch). Every other one is listed with why it stays (unmerged commits, local
changes), for the owner. Never the worktree of a session still working, nor a remote branch. The main checkout's
`.claude/handoff.md` index is updated to match.

**Fresh check (D158):** one narrow agent at the end, over A's verdicts only ("this phase reads nothing that changed"), about
60–100K tokens. No contract changes unless a review finds a reader to fix; then that contract's consumers per D20.

## End-of-phase report (2026-12-10)

1. **What was built.** No new command and no contract change. Ten phase files reviewed, each with a dated "Reviewed
   2026-12-10" section and `consumes` on current versions (D659). One test added:
   `TruthVerdictTests.A_ruling_written_into_the_fsd_reads_right_in_the_bundle_and_the_question`, which closes Phase 3's open
   check from phase fs. `roadmap.md`'s top, "Checks owed" and `questions.md` rewritten to today (D660). r4's end-of-phase report
   written. Worktrees cleaned (D661).
2. **Benchmark results.** None run. This phase is free and runs no AI in a benchmark clone.
3. **Decisions.** D658 (the plan), D659 (part A), D660 (B and C), D661 (D), D662 (the fresh check).
4. **Known gaps.**
   - Template files are on the map since v7 (D370), but three layers don't use them yet: no 📜 history hint (HK.1), no flow step
     (HK.2), not in a page bundle (HK.3). Nothing reads them wrongly. Listed in `improvements.md` §16.
   - 2c is "done" in the status list, though it was cut (D342), because the list has no "cut".
   - r2 and r3 stay in progress: their bars are partly unmet. Closing them is not in this phase.
   - Kept worktrees: four clean ones whose sessions are still open, and five with local changes. `phase2c-spec`'s branch stays
     because git refused to delete it. They are listed in the main checkout's `.claude/handoff.md`.
   - 7b's two live checks (D644; Jira's own move) are set aside by the owner, not dropped.
5. **Impact on other phases.** No contract changed. `phases check` lists no stale phase and no problem.
6. **Follow-ups.** Grill the guardrail gaps G.1–G.3, then the audit gaps (D638), then Phase 8. To remove the four kept clean
   worktrees: archive their sessions first.

**Tests.** The ten phases' targeted classes pass (749 tests, plus 40 benchmark tests). The full suite once at the end: 2,630 tests, 0 failed (9m 37s).
