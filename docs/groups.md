# Features: where each behaviour belongs (D761)

One step says which feature each behaviour of the app belongs to, with its tests. Everything that reads it only displays the
answer: the dashboard decides nothing (`docs/dashboard.md`).

```bash
stangent groups        # every feature with its behaviours, who decided each and why, and what is undecided; reads only, free
```

**A feature** is a section of the FSD, or something the app has that no section is about. Being in one never says the FSD covers a
behaviour: only a sentence that links to it does (D754).

**Code decides, in this order, the first that answers** (`BehaviourGroups`, the same every run, each with its reason):
1. A sentence of a section links to it (two sections: the first in the FSD).
2. It matches one section: the review placed it, or its screen, tab or part of the app is that section's (`TestPages.Fits`, `docs/tests.md`).
   Two or three that fit: the tab decides (3); with no one tab, undecided, with each named.
3. It's on one tab of a screen whose one address shows several (`docs/inventory.md`, pages inside one address): that tab is a feature, told apart by its address, since two
   may share a title. On two tabs and nowhere else: undecided between those. On none, or also on another screen: never guessed into one.
4. It's in a part of the app (`specs/areas.yaml`) with a screen of its own, no tabs, and a name no heading of the FSD has.

**An AI decides the rest, and its answer stands:**

```bash
plugin/scripts/groups-run.sh --max-cost 0.5   # paid: groups decide → stangent-grouper → groups decide-check
```

`groups decide` writes one question (`GroupDecider`): every feature, one that holds nothing yet included, with what the FSD says of it and some of what it holds, and each undecided
behaviour with how it starts, its code line and what it does. The AI has no tools. `groups decide-check` takes an answer only when the
behaviour was asked about, the feature exists (one of those code narrowed it to, when it did), a new feature's name isn't one's
already, and the reason is one plain sentence. One retry for the rest, then they stay undecided. The answers are in `specs/groups-ai.json`: commit it.
A behaviour is asked about again only when it reads differently itself (its name, start, steps or the features it could be; not line numbers), and code's answer,
once it has one, wins over an AI's. So the grouping is the same every run.

**A person's answer wins over both**, in `specs/groups.yaml`; what code decides isn't saved, since it decides the same each time:

```yaml
behaviours:
  click-other: 'S-0012'          # an FSD section ("<fsd> S-0012" when two FSDs have it)
  job-cleanup: nowhere           # it truly belongs to no feature
  click-login: 'Signing in'      # a feature by name or id; a name none has yet makes one
```

A behaviour that is gone, a section that isn't there, a name two features share or a line that doesn't read is refused.

**Needs** `specs/inventory.json` from a graph with tab facts (`stangent graph build`, then `stangent inventory`); without it no tab is a feature.

**Kavita (2026-12-16):** 272 behaviours: 13 by a sentence, 211 by code, 48 by an AI ($0.19 over three runs), none undecided; 53 features, 32 of them
not in the FSD; 2 behaviours belong nowhere. Claude read all 50 first answers: one was wrong (a dialog two tabs open, put on a third), for a fact code had and
didn't pass on; it does since, and the answer is right.

## Where each ruling belongs (D762)

The same step says which feature each ruling on code no FSD section covers sits with (`rulings` in `stangent groups`), by what it links to, never by its
words: its behaviour's feature; the tab it is on (the section's, when everything the app does on that tab is one section's); the screen it is on when that is
one feature; else the feature of the behaviours that start in its folder, when they are all of one. A control drawn on several tabs is listed once, on
the first. None of these: no feature.

**The answer on a whole feature** is an entry of `rulings.yaml` keyed `feature:<id>` (`OwnRulings`), made only when the PM answers: a question nobody
answered is never saved, it is asked because the feature is there.

```bash
stangent fsd rule-on <doc> feature:<id> remove|clear                                  # free; commits nothing
stangent fsd write <doc> --section S-0028 --flow feature:<id> --words "…"             # its sentence in the FSD instead
```

What stays in the app gets a sentence: there is no answer that keeps it and says nothing (D763). Writing one for a feature ruled out
changes that ruling. A feature given a sentence is that section's from then on, with its behaviours
and rulings. A review run again keeps these entries.

**Not asked:** a feature whose tab, or every screen, `fsd.scope` doesn't name.

## What a ruling means for the tests (D762)

Marked from the moment of the ruling, changed with the app's code, never before (`TestMarks`, worked out each time, never saved):

| Ruling | Mark |
|---|---|
| take it out of the app (the behaviour, or its whole feature) | its tests are to be removed; a test that also runs something else stays, "Tests to check" |
| the FSD is right, or a new rule in the PM's words | its tests need updating, with the sentence they should check |
| the app is right, keep | none |

A behaviour's own ruling wins over its feature's. The mark goes when the behaviour does, or when the next FSD review finds the app does what the sentence says; for a
new rule written into the FSD, when the app's code behind it changes. If the code changed and the mark still stands, it says to see that the tests did too. Shown on
the dashboard's Tests tab and the PR review (`docs/pr.md`).

**Kavita (2026-12-16):** 280 rulings on code no section covers: 278 have their feature, 2 none. 38 features the FSD lacks: 34 asked, 4 left out by `fsd.scope`.

**Ranks go by it (D768):** one per feature, and with them the paid steps, the gap-test runs and the PR review (`docs/tests.md`). The numbers of behaviours and edge cases ("3.7 E6") stay by part of the app (D792):
only a typed command uses them, and no saved answer does. The fix loop doesn't read the marks: it still
changes no existing test.
