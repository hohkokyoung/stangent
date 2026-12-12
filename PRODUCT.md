# Product

Read by impeccable (the `ui-design` pack's "after" stage) before it designs or critiques any of Stangent's own pages.
Its source is `DESIGN.md` ("Who it's for", the nine rules) and the owner's answers of 2026-12-12 (D692).

## Register

product

## Users

A PM and developers, at work, in daylight, with a task to finish. The PM rules on differences between the FSD (the
client's written spec) and the app, and gets missing words written into the FSD. Developers follow tests, releases and
the app map. Both open the dashboard to see what waits on them, act on it, and leave.

## Product Purpose

Stangent compares a project's FSD with its code, tests and releases, and the dashboard shows the result locally
(`stangent dashboard` on 127.0.0.1, read only for now). It exists so a person can see at a glance where things stand and
what needs their decision. Success: the PM finds the one ruling that waits on them in seconds and understands both sides
without reading code.

## Brand Personality

Calm, exact, familiar. A work tool: nothing on a page is there to impress. Plain words, the PM's words; statuses said
in words; one loud thing per page, or none.

## Anti-references

- Anything that "feels AI": identical rounded cards as the page's structure, coloured side borders, capsule pills,
  ALL-CAPS eyebrows, big-number heroes, Inter, emoji icons, monospace as a "technical" costume (DESIGN.md rule 7).
- A quiz page: question titles, verdict words ("Mostly not."), "Your job" boxes.
- A dense coverage report: serif body, tiny grey labels, meaning carried by small colour marks, struck-through text,
  rows of numbers.

No outside app is used as a reference; pages are judged against DESIGN.md's nine rules.

## Design Principles

1. Lead with the person's job; what Stangent found comes second.
2. First glance, then open: one line per item, detail opens in place.
3. Few numbers; status is a word, colour only backs it up.
4. Decisions are fair: both sides of a ruling look the same.
5. Plain words, never internal codes.

## Accessibility & Inclusion

WCAG 2.2 AA: text contrast at least 4.5:1 (the tokens give 6.5:1 or more), every action usable by keyboard with a
visible focus, screen-reader names on controls and statuses, nothing carried by colour alone, motion off under
`prefers-reduced-motion`, readable at 375px wide. Text no smaller than 13px.
