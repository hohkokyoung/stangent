# Bar 3 (D558): passed

| | |
|---|---|
| Plants caught | 10 of 12 (83%; bar ≥ 80%) |
| Kept findings judged false | 1 of 11 (9%; bar ≤ 10%) |
| Unjudged | 0 |
| Findings on real (unplanted) lines | 1, judged true 0 |
| Plants refused by code | 4 |
| Cost | $1.72 |

| PR | findings | on real lines | parts | files not checked | cost |
|---|---|---|---|---|---|
| P01 | 1 | 0 | 1 | 0 | $0.0751 |
| P02 | 1 | 0 | 1 | 0 | $0.062 |
| P03 | 2 | 0 | 1 | 0 | $0.0611 |
| P04 | 1 | 0 | 1 | 0 | $0.0539 |
| P05 | 0 | 0 | 1 | 0 | $0.0524 |
| P06 | 1 | 0 | 1 | 0 | $0.0784 |
| P07 | 2 | 0 | 1 | 0 | $0.0605 |
| P08 | 2 | 1 | 1 | 0 | $0.0616 |
| P09 | 1 | 0 | 1 | 0 | $0.0565 |
| P10 | 0 | 0 | 2 | 0 | $None |

## Missed plants

- P02-2
- P10-1

## Judged false

- F9 P08 `frontend/src/Components/Link/ClipboardButton.tsx:60`: "`rendering-hoist-jsx` - Extract static JSX outside components" — The hoist-jsx rule is about moving static JSX out of components, but the rule is a minor optimization and the agent's claim is not clearly a violation here. The element takes no props from the component, so hoisting is possible, but the rule's words don't clearly require it for a single small element.
