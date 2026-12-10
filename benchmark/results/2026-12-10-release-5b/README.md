# Phase 7b bar 5b, the paid run (2026-12-10, D645, D646, D649)

`benchmark/releases/run_rewrites.py` on the pairs `pick_breaking.py` chose (`benchmark/releases/breaking.json`, committed before
the run), Sonnet 5.5 at medium effort, Sonarr's full suite with Phase 7's filter. Per pair: `uat` = A's parent plus a setup
commit, `dev` = uat + A (SON-1) + B (SON-2); valid when dev builds and uat's suite passes (D646); then the release stops before
SON-2 (`--rewrite`) or on its conflict, `release-run.sh rewrite` runs the adapter, and code checks it.

**Result: met.** 10 of 10 valid pairs' rewrites passed code's four checks (bar: at least 7); none failed, so none needed
refusing (the refusal is in `ReleaseAiTests`); $1.10 in all (bar: under $5); about 4 to 5 minutes a pair.

| B | What it is | Rewrite | Own tests |
|---|---|---|---|
| `781c0c4f67` | Trakt Smart Import List, built on SON-1's new base class | the generator written against uat's Trakt code, paging done itself | 12 passed |
| `2dc61580b0` | wildcard IPs in Allowed Hosts | the same parser, validation, filter and health check, onto uat's code | passed |
| `7ebb149bad` | media info migration in batches | migration 225 rewritten in batches over uat's models | none |
| `b949ab0971` | command body ignored on deserialising | the same one-line change in both resources | none |
| `bc7c87def0` | no response cache on auth endpoints | the same check, placed beside uat's older media cover code | none |
| `76e436005e` | anime from Simkl | the parser change applied to uat's parser | none |
| `dbb5c33f14` | restart fixes | its three edits by hand onto uat's code | none |
| `6421bb6218` | EAC3 web releases | EAC3 added to uat's regex, leaving out SON-1's H.266 part | passed |
| `85964fec18` | allowed hosts re-checked on config file changes | ⚠ a stand-in `AllowedHostsCheck` that always passes: the real class is SON-1's | none |
| `9cba4a29a2` | MiniProfiler only when enabled | a comment only: uat has no MiniProfiler (SON-1 added it), so nothing to guard | none |

Skipped by D646 (uat's suite already failing at that commit, before any rewrite): `f963a0d972`, `e9011011ed`, `10e445d556`
(the same four tests that fail on this Mac at older commits), `d2b791139a` (two allowed-hosts health check tests), `c125365c64`
(the test host crashed, exit -11).

**What it shows.** Eight rewrites are real ports onto the target's code, each saying what it did differently. Two pass every
check without being the ticket: `85964fec18` stubs the class the left-out commit created, and `9cba4a29a2` changes nothing that
runs. Both say so in their summary, which the person reads before accepting; code can't tell (D628's known gap: checked for
running, not for being right). Proposed in `improvements.md` RL.3: let the adapter answer "can't without the other ticket".

**Harness faults found on the way, each fixed and committed before the pairs it touched ran:** the ledger reset between pairs;
`stangent.yaml` ignored by the clone; a "conflicts" pair that also had a dependency finding stopped at `decision_needed` (now
answered with `--rewrite`, resumed keeping settled pairs; nothing had been spent on those). `show-*.md` first held the stop's summary
cut at 800 characters (the harness read Markdown as JSON): RL.5 fixed the harness (`stangent_md`, tested by
`benchmark/releases/test_run_rewrites.py`) and the ten files were made again on 2026-12-10 with `release show --format md`
(read-only) on each release's saved state, by the build of that day (so the stop no longer lists the rewrite choice once one
was made, RL.3).

Files: `results.json` (each pair, its checks and the adapter's summary), `rewrite-*.log` (the driver), `show-*.md`.
