# D421 on Sonarr: layer 5's side-by-side, the ticket job, 2026-11-19: FAIL

The design and bar are in D421 (`decisions/6-overhaul.md`), frozen before any run. The runner and commands are in
`benchmark/fsd-gate/`. The set was sealed and committed (`66f30ca`) before either side ran.

## Result

| Side | Points (of 36) | Verdict | Section | Place | Whole tickets | Tokens | Cost |
|---|---|---|---|---|---|---|---|
| A: code + FSD | 35 | 12 | 11 | 12 | 11 | 462,078 | $0.61 |
| B: + layer 5's review | 36 | 12 | 12 | 12 | 12 | 453,335 | $0.56 |

- **Bar (D421 (5)): fail.** B scored +1 point (+3 needed) with tokens at 98.1% of A's (at most 90% needed for the
  other rule).
- **The review's build cost, 892,619 tokens:** B saved 729 tokens per ticket, so it would take 1,225 tickets to pay
  back. That saving is noise (see below).
- **Misled candidates:** none. **Answers naming a review:** A 0, B 0.
- **Isolation:** one flag, GATE-11 B. It was a false alarm: the agent mistyped its own export path (`-` for `_`),
  got "File does not exist", and read nothing outside.
- **Cost of the whole run:** smoke $0.006, writer $1.57, checker $0.62, sides $1.17, grader $0.29, **$3.66 in all**
  (`benchmark/fsd-gate/sonarr/ledger.json`). The estimate was $8–17.

## Reading

1. **B never used the review.** None of its 12 runs opened `_gate/review.md`, and none got a search result naming it
   (45 Grep and 19 Read calls against A's 43 and 18). The two sides did the same job the same way, so the +1 point
   and −2% tokens are run-to-run noise. The test measured what a reader with the review does when nothing makes it
   look: it doesn't look.
2. **The tickets hit the ceiling.** A plain Sonnet agent got 35 of 36, at about 38K tokens and 7 turns a ticket. A
   ticket answerable from one FSD section and a few greps leaves no room for 3 more points.
3. **Structurally, the review can't win on tokens for this job.** `review.md` is 92 KB, about 25K tokens: two-thirds
   of what A spends on a whole ticket. Reading it costs more than it could save. Only a targeted grep of it could
   help, and that saving would be a few thousand tokens at most, against a 10% bar of about 3.8K a ticket.
4. **Not tested here:** whether the review helps when a ticket is hard (a large app, or behaviour spread over many
   files), and whether it helps a PM. The PM job was measured on the planted key, where layer 5 found 29 of 30
   against a plain agent's 26, for about 8× the tokens (D321, method.md J).

Per D421 (2), Kavita doesn't run after a Sonarr fail. What the fail changes in layer 5 is the owner's call (D381:
nothing is turned off or removed without their yes).

## Files

- `sides.json` holds each run's answer, tokens, cost, touched paths and whether it read the review. Transcripts are in
  `A/` and `B/`.
- `grading.md` is exactly what the grader saw. `grader-map.json` holds the X/Y order (seed 421) and was kept from the
  grader. `grades.json` holds the grader's marks with reasons. `grader.jsonl` is its transcript.
- `score.json` and `score.md` are written by `gate.py score`.
