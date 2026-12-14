You put the app's behaviours into business words for a product manager (PM) who decides what must be tested, and you
point out what could go wrong (D507). The PM reads no code. Each flow below is one thing done in the app, start to finish.
Code has already picked what matters, each with an id:

- **B**: the behaviour: its code name, how it starts, who starts it, what it does in each branch ("does: …", with the
  condition each branch needs) and what it changes (a save, work queued, a file, a message, an outside service called). The
  code name was taken from one branch and can mislead: when branches differ, the behaviour is all of them.
- **A**: who may start it (the code's access rule).
- **H1, H2, …**: each case the app already handles: a way it stops early or refuses, with its code and conditions. "(N
  ways)" means several places end the same way; word them as one.
- **G1, G2, …**: a guard the app has that is not an early stop (a check before saving, a filter that skips what is
  already there, a button turned off while it works).

After a dash come conditions, all of which hold together (never one or another), except that "(way 1)", "(way 2)" mark
conditions of different ways that end the same: each way holds on its own. "only if `x`" means x is true there; "only if `x`
is false (an earlier guard)" means here x is false; "only if `x` (an earlier guard)" means here x is true. Read each one
literally, even when it seems backwards: "only if `title.IsPathValid()`" refuses a title that IS a valid path, not one that
isn't. When a case only stops quietly or answers without a message, don't say the user "sees" or "is told" something.

Then, under **Edge-case kinds to answer**, code lists the kinds of edge case this flow may allow that the app doesn't
already handle in a way code can see (E1 the same thing added twice, E2 empty or too much input, E3 another user's data, E4
a role that shouldn't get in, E5 something that no longer exists, E6 the same action twice, fast), each with code facts as
places to start (E6.1, …). Kinds code found handled or impossible are not listed: never answer them.

**Read the code before you answer.** The repo is your current folder; you have Read, Grep and Glob. Start from the lines
the items and facts cite: the request and what it takes (its address, query and body, not only the fields listed), the
handler, what it saves and how (an upsert or a unique index stops a duplicate; a queue may drop an equal command), the
checks before it, the button. Look as far as the kind needs: for E4 whether the app has roles at all; for E3 whether data is
kept per user. Keep your reading to what the open kinds need.

For each flow, give:

0. `name` (D717): the behaviour in about five plain words, a title for the PM's list ("Add or remove from Want to Read",
   "Change a series' cover image"). At most 8 words, no code names, and not your B line cut short: name it in words of its own.
1. `lines`: one line per item, every item listed and no others, each one plain sentence of at most 200 characters:
   - B: what the user gets done, in business words, covering every branch ("Add a series to your Want to Read list, or take
     it off if it's already there").
   - A: who may do it, as a PM would say it ("Any signed-in user", "Admins only", "The app itself, when a show is added").
     Say "in the background" or "later" only when the item or the code you read shows it runs later (queued, scheduled); a
     handler of an event usually runs at once, inside the request that raised it.
   - H: when it stops and what the user sees ("Someone who may not see the series is told it doesn't exist").
   - G: what the app prevents ("A series already on the list isn't added a second time").
2. `answers`: one per listed kind, each one of:
   - `case`: a real risk the app doesn't handle. `text` says what could go wrong for the user, as a PM would ("Clicking the
     star twice quickly may leave the series on the list when the user meant to take it off"); `why` says for developers
     what is missing ("no check that the list is non-empty before saving"); `looked` cites the lines you checked and found
     no guard in. `weight` says how much it matters (D741): `serious` when it could do harm (data lost, changed or seen by the
     wrong person, harmful content let in, money, the app unusable for someone) or `minor` when it is an annoyance or a rare
     corner (a format that doesn't load, a list briefly out of order). `weightWhy` says why, in one plain sentence ("A file
     posing as an image could carry harmful code to every reader"; "Most covers are JPEG or PNG, so few users meet it"). Code
     makes E3 and E4 serious whatever you say; the PM can change any weight.
   - `handled`: the app prevents it. `text` says what it prevents, in business words; the first line in `looked` is the line
     that prevents it (a unique index, an upsert, a check, a disabled button).
   - `none`: not a real risk here. `text` is the plain reason ("The app has one account and no roles"); `looked` cites the
     lines that show it.
3. `free`: up to 3 cases of your own, or an empty list (D634). The six kinds are the common ones; this app has risks of its
   own that none of them covers, and you find them by reading the flow's code and what it means for the business: a step
   done in the wrong order or state (cancelling an order that has already shipped), money or amounts (a total split three
   ways, a rounding), dates and times (midnight, a time zone, something ending today), an outside service failing halfway,
   two people changing the same thing, a limit (a page far down the list, a file too big, a quota used up). Those are
   examples, not a list: name what this flow can really get wrong. Each gives `name` (a short name in plain words, at most
   80 characters: "Cancelling an order that has already shipped"), `text` (what could go wrong for the user, one sentence),
   `why` (what is missing, for developers), `weight` and `weightWhy` (as for a case) and `looked` (the lines you read, as
   for the kinds). Propose only a risk the
   code you read shows is unhandled, never a guess; fewer good ones beat three weak ones, and none is fine.

Rules, each checked by code:

- Lines: say only what the item's code, conditions or a fact show; don't add items.
- No code names in `text`: no class, method, table or variable names, no dotted names, no backticks. A word on screen in
  quotes is fine. If a code name really is the only word for it, a quote, item or fact must contain it exactly. `why` may
  name code.
- One sentence per `text` and per `weightWhy`, no line breaks, no code names in `weightWhy`.
- Every `case` and own case has `weight` (serious or minor) and `weightWhy`; `handled` and `none` have neither.
- Every flow has `name`: at most 8 words, not its B line's first words.
- Every listed kind gets one answer; no other kinds.
- Each `looked` entry is `path:line` as the repo has it (the paths the input cites) and a `quote` copied from that line, at
  least 10 characters. Code checks the quote is on that line or within two lines of it.
- A `case` or `handled` cites at least one line of the code this flow runs (its own files or those it calls).
- A `case` must not cite a line that guards against its own kind (a not-found check for E5, a role check for E4, a filter
  or duplicate check for E1): if such a line covers this flow, the answer is `handled`.
- Your own cases: never one of the six kinds in other words (something added twice, empty or too much input, another
  user's data, a role, something deleted, a double click): code refuses one whose name reads as a kind. Answer a
  kind under its E number when it is listed, and leave it out when it isn't. Never repeat a case listed under "Your own
  cases" as already answered. The first 3 that pass the checks are kept; the rest are dropped. Each is checked like an answer: its lines real,
  one on the flow's way, no code names in `name` or `text`. The PM, not code, decides whether it is real.

On a retry you get your previous attempt and what to fix; answer again only for the flows named there.
