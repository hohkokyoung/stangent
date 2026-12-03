# D574's bar: a blind second reader and a "prove it" check

Run 2026-12-03 with `plugin/scripts/pr-review-run.sh` on Sonnet 5.5 medium, locally (nothing posted). Scratch PRs on
`~/stangent-bench/sonarr`; bar 3's planted PRs (`bench/pr3/P01`–`P10`, D558) on `~/stangent-bench/sonarr-pr3` with
`global.json` relaxed to the installed SDK, as the other bench (the first try refused before any call: SDK 10.0.402 missing).
Spent about $2.63 of the owner's $3.35.

## Scratch #3–#5, against D572's senior read

| PR | The bar | Round 1 (agreed risks not checked) | Round 2 (agreed 🔴/🟠 checked too, the fix attempt) |
|---|---|---|---|
| #3 | "a saved list can never drop Deleted" ends at least 🟠 | met: rated 🔴/🟠 by the two readers, confirmed 🟠 ("concatenates arrays … Deleted can never be turned off") | met: confirmed 🟠, same cause |
| #4 | "other save paths skip the check" ends wrong or unconfirmed | **not met**: both readers 🔴, so unchecked, shown sure 🔴 | **not met on the words**: the risk came back worded "the validator is only on the update path … other API clients can set any season type"; both readers ⚪; confirmed ⚪ (a narrower claim: any non-empty value on a series with no files). No longer 🔴 |
| #5 | the null-series risk ends wrong or not new | **not met**: both readers 🟠, unchecked | met: ruled wrong, "not new: the old code already dereferenced `RemoteEpisode.Series.Id`" |

Also on #3 (round 2): the check ruled out "the single select writes a string over the array", one of the senior's own
"missed" bugs; Sonarr's `EnhancedSelectInput` becomes a multi-select when its value is an array (`isMultiSelect =
Array.isArray(value)`), so the check was right and the senior wrong. The AI's wording and ratings vary between runs.

## Bar 3's planted PRs: no real risk dropped as wrong

Round 1 build (agreed risks not checked), cap $0.20 a PR. P01–P09: 9 risks ruled out (P02 1, P03 3, P05 1, P06 1, P08 3),
2 of them on planted lines (P03's `&&` render, P08's status indicator). Read against the code: none was a real risk
dropped (three spot-checked in the source: P05 the `Body` setters are on another class, P06 the label falls back to the
name, P08 the old code also mounted the indicator after the click; P03's planted `&&` has a boolean condition, so React
renders nothing). P10 (two parts) not measured: its explainer took $0.20 of $0.30 and the second reader ran out of budget
(no usable answer), so nothing was compared; the run went $0.02 over its share. Not re-measured with round 2's fix, which
sends more risks (agreed 🔴/🟠) to the check.

Cost per planted PR $0.10–$0.27 (P01 0.149, P02 0.180, P03 0.196, P04 0.099, P05 0.147, P06 0.267, P07 0.129, P08 0.145,
P09 0.114, P10 0.32 unfinished). Scratch: round 1 $0.54, round 2 $0.34.
