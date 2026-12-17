---
description: Check FSD sentences against the code (D802), each with its own answer and reason.
argument-hint: "<doc id> [--section S] [--line ID]..."
allowed-tools: Bash(stangent fsd:*), Bash(*fsd-sentences-run.sh:*)
---

Check the FSD's sentences that nothing speaks of yet, a section's in one AI call (D802, D806). Code checks that every claim is the sentence's
own words and that every cited line holds the code quoted, and works out the sentence's answer. Never judge a sentence
yourself, and never edit `specs/fsd/<doc>/sentences.json`: it's generated.

**The checker runs through the batch driver (D161),** never as a subagent in this session. If it stops with
`ai_settings_missing`, tell the person to set `ai: { model: …, effort: … }` in `stangent.yaml` (or pass `--model` and
`--effort` for one run) and stop: don't choose either yourself.

It costs money: a call is capped by `fsd.sentenceBudget` (30 turns, $0.30 by default) and a third more for
each further sentence in it. Run it with `--estimate` first, say
how many sentences and calls it would make and what that could cost at most, and ask before running it.

```bash
${CLAUDE_PLUGIN_ROOT}/scripts/fsd-sentences-run.sh --max-cost "$STANGENT_MAX_COST" $ARGUMENTS
```

Then run `stangent fsd rulings <doc>` and `stangent fsd rulings-check <doc>`, and report from
`stangent fsd sentences <doc> --format text`: how many the app does, does differently, doesn't do, and can't be told, and each
one that differs with its reason. Say plainly that each answer rests on an AI's reading of the code.
