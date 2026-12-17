# Tickets (Phase 3: contracts `ticket-bundle`, `bug-proof`, `ticket-update`)

A Jira ticket becomes a checked context bundle for the developer's Claude Code (D69). Code does everything it can;
each AI step gets one input file, returns JSON in a schema, and is checked by code before anything uses it (D18, D60).

```
stangent ticket pull <KEY>          the ticket, comments, attachments           code
stangent ticket points <KEY>        where the work starts                       code → AI picker only if code finds none → you
stangent ticket bundle <KEY>        pages, FSD sections, impact, pointers       code
stangent ticket prove <KEY>         a failing test before any fix (bugs)        AI writes the test → code builds and runs it
stangent ticket draft <KEY> …       questions / resolution comment              AI words it → code checks every claim
stangent ticket post <KEY> <draft>  posts it under your own login               you
```

In Claude Code: `/stangent:ticket <KEY>` runs pull → points → bundle and offers the rest. For batches and CI:
`plugin/scripts/ticket-run.sh [--prove] [--questions] [--resolution <range>] <KEY>...`.

## Jira (D73, D82)

- stangent is an MCP client of Atlassian's MCP server **v2**, `https://mcp.atlassian.com/v2/mcp`, through the official C#
  MCP SDK, calling tools by name from code. v1 has no attachment download.
- `stangent jira login` signs in through the browser (OAuth 2.1, dynamic client registration, redirect to
  `http://127.0.0.1:47813/callback`), asking only for Jira's scopes (`read:jira:agent-interface`,
  `write:jira:agent-interface`, `search:jira:agent-interface`, plus identity and `offline_access`). The token container
  (refresh token and registered client) goes to the OS keychain: service `stangent.jira`, account
  `oauth:mcp.atlassian.com/v2/mcp`. Later runs refresh silently.
- Unattended runs: `stangent jira login --api-token --email <you>` prompts for an API token (or reads it from stdin) and
  keeps it in the keychain; CI sets `STANGENT_JIRA_API_TOKEN` instead. An organization admin must allow API tokens
  (Atlassian Administration → Connectors → Atlassian MCP server → Authentication).
- Secrets never go on a command line, in a file or in an error message, and only to an https Atlassian host:
  `tickets.endpoint` elsewhere is refused (`untrusted_endpoint`).
- `stangent jira tools | call <tool> --args <json> | download <attachment id> --cloud-id <site> --out <file>` are for
  debugging.
- Calls used: `getJiraIssue` (`view: "full"`), `executeRead` → `listJiraIssueComments` (when more than the 20 embedded
  comments) and `downloadJiraIssueAttachment` (a short-lived URL code fetches, https on an Atlassian host only),
  `addOrEditJiraIssueComment`. Nothing else is written: no transitions, no field edits (D74).

## YouTrack (D642)

A second tracker beside Jira, through YouTrack's REST API (not its MCP: Stangent's own code reads tickets, so MCP's
managed sign-in buys nothing, and REST changes less). Live ticket tests use YouTrack until the owner says otherwise.

- `adapters.tickets: youtrack` picks it; `tickets.site` is the address (`acme.youtrack.cloud`, or
  `https://yt.example.com/youtrack` self-hosted). HTTPS only; plain HTTP only for `localhost`.
- `stangent youtrack login [--site <site>]` asks for a permanent token (YouTrack: Profile → Account Security → New
  token) without echoing it, or reads it from stdin; checks it with `/api/users/me`; keeps it in the OS keychain
  (service `stangent.youtrack`, account = the site's address). A wrong token is never saved. `youtrack logout` removes it.
- The token goes only to the site's own origin. Redirects aren't followed. An attachment URL on another origin is
  refused (`untrusted_endpoint`).
- Calls used: `GET /api/issues/{key}` with the fields Stangent names; `GET …/comments` 100 at a time (deleted ones left
  out); `GET …/attachments` for a signed URL, then the file; `POST …/comments` to post (sent once, never retried);
  for `release tickets`, the `State` field's values as the moves, and a move sets the field (`POST /api/issues/{key}` with
  the State field's type and the value). A read that
  times out or gets a 5xx is tried once more.
- Fields: status is `State`, type `Type`, priority `Priority`, versions `Affected versions`
  (`tickets.youtrack.stateField`, `typeField`, `priorityField`, `versionsField` rename them); labels are the issue's
  tags; every other custom field goes into `fields` by name. Times are written as UTC ISO times. Text YouTrack doesn't
  mark as Markdown has format `youtrack-wiki` and is kept as written. A missing State or Type fails with
  `youtrack_unexpected_output`, naming the setting.
- Write a ticket's parts as real headings (YouTrack's toolbar, or its Markdown mode): its visual editor stores a typed
  `## Steps` as `\## Steps`, plain text, which `ticket pull` doesn't see as a part.
- Posts are marked Markdown (`usesMarkdown`). A network failure or an answer that isn't JSON is an error
  (`youtrack_unreachable`, `youtrack_unexpected_output`); a post that times out says to check the ticket before
  trying again, since YouTrack may have taken it.
- `release tickets` (D654; `release jira` is its old name) and its messages name YouTrack; `release.tickets.status` is the
  setting (`release.jira.status` still read). A ruling drafted from a YouTrack reply shows in the PM view as "on KEY by
  author"; `rulings.yaml` keeps its `jira:` key. YouTrack has no named moves, so `release tickets` offers every other State value, each with a note that YouTrack's
  workflow may still refuse it; a refused move shows as `moveError` after `--post`, its comment already posted.

## The adapter and replay (D24, D73, D77)

Every step reads and writes through `IIssueTracker`. The Jira backend saves each raw tool result with its hash under
`.stangent/tickets/<KEY>/raw/`; the parser reads only the fields it names, and a missing or changed field fails with
`jira_unexpected_output` instead of quietly emptying the ticket. `tickets.replay: <folder>` (or `adapters.tickets: file`)
reads tickets from saved results in the same layout (`<KEY>/raw/*.json`, `<KEY>/attachments/<id>/<file>`): a replayed
pull gives the same `ticket.json`, byte for byte, as the live one. YouTrack's answers are saved as
`youtrackIssue.json` and `youtrackComments-<skip>.json`; the replay reads either tracker's, per ticket folder, and the
ticket file's `source` says which (D642). `tickets.projects` refuses keys from other projects.

## Pull (D72, D75)

`.stangent/tickets/<KEY>/ticket.json` (git-ignored): the ticket's fields, the description and comments (a body Jira
sends as HTML is turned by code into the Markdown it would otherwise have sent: links, images, list numbers, task ticks
and code marks kept, D102), and every attachment saved with its hash. Text files go in up to `tickets.attachmentChars`;
`.docx` goes through 2b's converter, flat if it has no headings, and if it can't be opened it's listed with `notConverted`, so an attachment never stops the pull; a workbook, a zip and files inside a document go through the same path (D123), saved under `attachments/<id>/converted/` with a `converted.json`, and reach `ticket.json` and the AI steps (D381: always; this was the `ticket-excel-text` switch, off by default); images and anything else are listed with where they're mentioned; files over
100 MB are listed, not downloaded. For a bug (`tickets.bugTypes`): steps, expected, actual, version and environment from
the field `tickets.fields` names, Jira's own environment and affects-version fields, or a labelled part of the
description (`### Expected Behavior`, `**Actual:**`); the missing ones are listed.

**`Ruling:` replies** (truth map layer 5, D364, D374; code only): pull's output gains `rulings` once
a questions draft holding the PM's question ("Reply with a line starting `Ruling:`") has been posted. It reads the
comments after that post (by their place after it; by time when Jira no longer lists it), leaving out stangent's own
posts, for lines starting `Ruling:` (bold, italic or backtick marks and a `-` or `1.` bullet allowed; a quoted `>` line
isn't one). Both tones' posted questions count, from the first. `Ruling: the code is right` (`code right`, `code`), `the FSD is
right` (`fsd right`, `fsd`), `keep`, `remove`, and for a match `yes` or `no`, give that ruling; a fixed word with more after
it ("yes, it does that", "keep it, thanks") is listed and asked back; any other text is the rule in the PM's words
(`restated`). On a contradicted ticket ("Should the rule change?") `yes` or `no` is listed: the reply must give the rule.
The entry the question was about is the latest proof attempt's `verdict.entry`, used only while a posted question is still
the one that verdict writes (otherwise: "the bug proof has changed since the question was posted"). The ruling goes into `specs/fsd/<doc>/rulings.yaml` the way `fsd rule`
writes it (only that entry's lines change), with `jira: { key, comment, author, created }`, **uncommitted**: the output
says so, and that a person confirms it by committing; until then the entry backs no ticket (the bundle lists it with
`usable: false`, "drafted from a Jira reply … isn't committed yet"). When nothing covered the ticket (`entry` null), or the
reply gives the rule in words about a match, the ruling becomes an entry of the ticket's own, undocumented, keyed
`ticket:<KEY>` (in the match's section, else with the code no section covers), on the ticket's file and symbol points; a
review refresh keeps it as it is, never "not found again". Listed with why, nothing written: a `Ruling:` with nothing
after it, two different `Ruling:` lines in one comment, a reply that doesn't fit the question (`keep` on a conflict,
`the FSD is right` when nothing in the FSD covers it, a bare `keep` or `the code is right` on code the FSD doesn't
mention, which asks back for the sentence of what it should do, D417), people whose latest replies disagree (each person's latest reply
replaces their earlier ones), a proof that no longer stops on the truth map, a "not covered" ticket in a repo with
several FSDs, an entry a refresh removed, and a reply drafted before that a person has since taken out of `rulings.yaml`
(recorded in `.stangent/tickets/<KEY>/rulings-drafted.json`; delete it to draft again). A reply already in `rulings.yaml`
reads `already`. A ruling from Jira counts as committed only when its `ruling`, `statement` and `jira` lines all are. When
someone answers the entry again with `fsd rule`, its `jira` line goes (the answer is theirs now); a ticket's own entry can
be removed with `fsd rule <doc> <n> drop`. Anything that stops the reading is reported as `failed`, never a failed pull.
States: `not-asked`, `waiting`, `listed`, `drafted`, `already`, `failed`. Then: read the diff, commit, `stangent fsd rulings-check <doc>`, and prove the
ticket again (`ticket bundle`, `ticket prove`, or `ticket-run.sh --prove`).

**Answers to the test writer's questions** (D471; code only): when a feature's test writer asked instead of writing tests
(D453), code wrote its checked questions as a comment draft, `drafts/feature-<tone>.json` (`ticket-update` v1, kind
`feature`, no AI call), which a person posts with `stangent ticket post <KEY> feature`. Pull's output then gains
`answers`: every comment after the posted one, stangent's own posts and a copy of the questions left out, read at its
current text, so an edited reply counts as edited. A line `Answer N:` (bold, italic, a `-` or `1.` bullet allowed) answers
question N, `Answer N: yes` takes its proposal, `Answers: yes to all` takes every one; a number with no question is
listed (`notRead`). A reply with no such line goes to the writer whole, in the person's own words. Each person's latest
answer to a question counts; people whose latest answers differ are listed (`differ`) and nothing is taken. States:
`not-posted`, `waiting`, `open` (some questions still unanswered and no reply in own words), `listed`, `answered`,
`failed` (never a failed pull). Once `answered`, `stangent feature tests <KEY>` with no hint writes the tests from them
(the writer gets each answer with who gave it in which comment), and the record keeps `answeredIn` (the comments, the
authors), shown by `feature show`. A posted draft whose questions are no longer open is refused as `draft_stale`. Stangent's
own posted comments are never quotable by a criterion or a question.

### Every version kept (AU.1, D699)

A live pull keeps the ticket as pulled under `.stangent/tickets/<KEY>/pulls/<version>/` (its `ticket.json` and the
tracker's raw answers), never deleting an earlier one; `pulls/log.jsonl` has one line a pull, so a pull that changed
nothing adds only its time. The version is the start of the hash of `ticket.json`, which code writes byte for byte the
same for the same ticket and files, so an edited description, comment or attachment is a new version. A comment carries
the tracker's `updated` time when it differs from `created` (Jira and YouTrack both give it); an unedited ticket is
written exactly as before. A ticket pulled before versions were kept has that copy kept (`found`, timed by its file) on
its next pull. The bug proof's attempts, the fix (its state, `agent-run.json` and report), the bundle and every draft
record `ticketVersion`, the version they worked from. A replay keeps no version: it rereads an old answer.

`stangent ticket history <KEY> [--format md]` lists the pulls and, from each version to the next, what changed: summary,
status, type, priority, the description's lines removed and added, comments added, edited (with the tracker's edit time)
and deleted, attachments added, removed and changed. All from the kept files; nothing is read live.

## Starting points (D101; D70 as the fallback)

- **The file finder** (always, D381; only `ai.enabled: false` stops it): `stangent-file-finder`, a headless coding agent, gets the
  ticket (summary, description, comments, text attachments) and searches the repo itself, read-only: Read, Grep and Glob
  inside the repo, never `.stangent/` or `.git/` (permission rules the driver passes; an allow rule on the repo bounds
  Grep and Glob too). It returns up to 10 files, most likely first, each with a quote from the ticket, a line copied
  from the file and a one-sentence reason. Code checks each file is in the repo, each quote is in the ticket word for
  word (at least 4 words, or a whole line) and each line is in its file (at least 12 characters, and two words or a whole line, D103); one
  retry with the errors. After it, files that pass are kept and the rest are listed under `ai.rejected`, never dropped
  silently, and shown in the bundle ("Named, not shown in code"). An import or namespace line is no evidence. Capped by
  `tickets.findBudget` (30 turns, $1; a retry gets what's left). The driver runs it in a throwaway git worktree of the
  commit checked out, so it never sees `.stangent/`, untracked files or build output; code checks paths against the
  files git tracks there (exact case) and lines against git's copy. Recorded with its input hash (the instructions and
  the ticket) and the commit it searched: an unchanged ticket makes no AI call, and once the code moves on the answer is
  kept and marked `stale`; `stangent ticket points <KEY> --refind` searches again.
- **Code's signals, when the finder can't run** (`ai.enabled: false`, or it failed): stack-trace frames
  (.NET, also async and lambda frames; script frames by file) in the ticket or a text attachment → methods, by file and
  line or by name; URL paths → route pages and endpoint pages; quoted screen names, page titles and FSD section titles
  (through `specs/trace.yaml`) → pages; symbol names that exist in the graph. With the finder on they're only leads in
  the ticket it reads.
- **No starting point at all** (none found, none passed the checks, or all removed): the bundle says "No confident
  starting point", and the questions draft must ask the reporter where it happens (`where` is listed as missing).
- **You:** `--add` / `--remove` a page, a symbol or a file (its path in the repo); replayed on every run and recorded
  with git's `user.name`.
- **Outside the code (D83):** parts whose cause lives where the repo doesn't: `server`, `network`, `deployment`,
  `data`, `third-party`, `other`. The file finder may return up to 3 (`outside`, each quoted from the ticket and
  checked word for word); you add one with `--add-outside "network: times out behind the proxy"` and remove an area's
  with `--remove-outside network` (or `all`). Screens, APIs and app-level security bugs are in the code, never outside.
  With some outside part and no starting point, the bundle says "None in the code" instead of "No confident starting
  point", and `where` isn't asked.

## The bundle (D71, D101)

`bundle.json` (validated against `schemas/ticket-bundle.v3.json`; v3 adds `truth`, below; D794, in place: `knownCases`, the edge cases the PM called critical or important on the flows this ticket's code is on, and `source` may be `youtrack` or `stangent`; D760, in place: `takenOut` on an entry whose sentence the PM took out of the FSD) and `bundle.md`: the ticket and attachments; the
starting points with their reasons (a found file with its ticket quote, its line and the finder's reason, labelled as an
unchecked guess and left out of the reproducer's input, D107); the reference pages that explain
them, each saying which found files it explains (its statements cite code in the file, or the file is in its slice),
after your own and code's page points; the FSD sections linked to the included pages with each link's state and
whether a person decided it (the old route's findings are no longer shown, D388; `findings` is always `false`); the impact answer from the
starting points within 2 lines (the found files' code, symbol points, page points' citations); pointers to files and
symbols, the found files first. **No source code.** Over `tickets.bundleChars` (compact JSON): first the impact
answer's item lists go (counts kept, `cap.impactTrimmed`; `stangent graph impact` lists them), then the lowest-ranked
page becomes a pointer (a page point keeps its cited files as pointers; a page that only explains a file doesn't). The
starting points are never cut; a bundle still over with every page cut says so (`cap.over`). Missing and stale pages
are flagged (`/stangent:spec-generate`), never generated here. `finder` records the commit the finder searched and
whether HEAD has moved on since (judged when the bundle is built). Same inputs and the same commit checked out → the
same bytes.

**Where the value goes** (`valuePath`, v3 widened in place, D458, D459): from the data the starting points hold,
forward through the graph to where it leaves the app, as `stangent graph value` walks it (`docs/code-graph.md`), places
`V1`, `V2`, … each 🟡. The data: a found file's quoted line gives the smallest point holding it, data itself or the data
it reads that the line names (`RuleFor(c => c.Host).ValidHost();` → `Host`, not the `ApiKey` beside it; all it reads when
the line names none); a file added by hand, every property, field and setting in it; a symbol point, itself, a method's
data or a type's own. Page points aren't walked (`notWalked`). Never cut by the cap (at most 25 places); `bundle.md`
prints it after the impact answer. A bundle built before D458 has none and reads as none. The feature test writer
answers every place, and the fixer gets it by default (`docs/fix.md`).

**The truth map's entries** (`truth`, v3; truth map layer 4, D361, D372; always on since D381):
from every `specs/fsd/<doc>/truth-map.json`, each entry one of whose evidence lines is in a ticket file (a file point,
a symbol point's file, a file a page point's statements cite; not the impact answer's), as `T1`, `T2`, … with its
state, standing, ruling, the PM's words, confidence, who ruled, the review's notes and its lines, whether it **can back
a ticket** (ruled, a confirmed match, or an unconfirmed match of high confidence; never blank, flagged, not found
again, not a match, or an unconfirmed medium or low match, D366 (4)), and the full text of each section they sit in.
A sentence a feature wrote into the FSD on its branch (D426 (4), `specs/fsd/<doc>/features/<KEY>.json`, `docs/fix.md`)
joins the list when one of the files carrying the feature is a ticket file (`via: file`) or its section is among the
ticket's (`via: section`): standing `pending`, which never backs a ticket, until the commit holding it is on the default
branch, then `confirmed`; it carries `feature` (the key, its branch, the tests it came from).
**Also through flows and screens (D410):** the ticket's own code is the method each file point's quoted line sits in
(the smallest graph node below a type holding it; none when the line is in no method, or reads the same in two) and each symbol point's span; the flows with a step on a line inside it (from
`specs/flows/index.json`), plus the flows that continue into a shared one among them (one hop), are listed as
`reach.flows`. An entry whose link is one of those flows, or the screen a screen-opens flow among them opens, applies
too. Each entry's `via` says how: `file`, `flow:<id>` or `screen:<id>`; `bundle.md` prints "Found through …" for the
last two. When the code sits in more than 5 flows (shared ones aside), `reach.tooMany` is true and only file matches
count: the code is shared too widely to tell which screen the ticket is about. Example: KAVR-8's finder named
`GenreRepository.cs`; the backing rule cites only the Browse Genres template, and reaches the ticket through
`screen-opens-browse-genres`, which walks `GetBrowseableGenre`. No flows built: file matches only, as before. A flow file or index line that doesn't read is skipped.
`state`: `none` (the repo has no truth map: nothing about the FSD is judged, as before); `built` (no entries:
nothing the PM agreed covers the ticket's files). `off` is no longer written (D381); a bundle built before it with `off` is read
as no truth map. The sections' text is the committed FSD's (D380), as `fsd rulings-check` wrote it into `truth-map.json`. `bundle.md` prints them under "The truth map (what the PM agreed)".

## The bug proof (D75, D76, D81)

- **Targets, by code:** .NET test projects (xUnit, NUnit, MSTest) referencing the projects of the code at the
  starting points, whatever their kind (D89: a page point counts as its entry, so a handler picked as a page is that
  handler; when no unit test covers that code, the code the point pages run, from their slices, is tried next); the
  Jest or Vitest package holding their frontend files; Playwright when `tickets.app` says how to build, start and seed the
  app (`tickets.app.specDir`, default `e2e/stangent`). None: **not provable here**, recorded with no AI call.
- **Outside the code (D83):** with no starting point and some part outside the code, proof is skipped: `not-provable`,
  `outside: true`, no AI call. Remove a wrong part (`ticket points --remove-outside`) and the next run tries. With a code
  point too, the reproducer runs; its `not-provable` is then accepted without the push-back retry, marked `outside`.
- **`stangent-bug-reproducer`** (multi-turn) may edit only in the targets' folders and run only their build and test
  commands (permission rules in `result.next.limits`), within `tickets.proveBudget` (default $1, 30 turns) **per attempt**
  (a turn is a model round, what Claude Code's `--max-turns` limits; the driver counts them, D104):
  a retry runs under what's left, and `check --step prove --usage <result>` sums both calls. In Claude Code,
  `/stangent:ticket` runs it through `ticket-run.sh`, so the rules and caps always apply. Rules use absolute paths and
  each command starts back in the repo (D89), so a `cd` in the agent's shell doesn't change what they allow.
- **Setup failures (D89):** when Claude Code refused something those rules allow (its `permission_denials`: a write they
  allow, or a command line made only of allowed commands and `cd`s) and the test doesn't reproduce the bug, the attempt is `failed` with `setupBlocked: true`: no retry, `check` exits with
  `setup_blocked`, and `ticket-run.sh` stops the batch. The next run tries the ticket again. An app whose start command
  fails (exits non-zero) is reported at once with that command's error, not after `readySeconds`. A test runner that
  can't run at all (D90: a run with no result, and the runner lists no tests for the project) is a setup failure the
  same way (`runner-error`); if it lists tests, the test crashed the host or was misnamed, and the reproducer retries. The start command
  should stay in the foreground: stangent stops the app by stopping it.
- **Code checks:** the test file is in an allowed folder; the named assertion is on its line; the expected-result quote
  is in the ticket word for word; it compiles; and it **fails on that assertion** (TRX, Jest/Vitest and Playwright
  reports read by code; an exception in setup, a timeout or another assertion isn't proof; a mock's own check, such
  as Moq's `Verify`, is an assertion, D90). Playwright runs 3 times.
- **Its own new test only (D447 (a), D448).** After every call, first try and retry alike, code compares the checkout
  with HEAD: each tracked file changed since `prove` was prepared must be the reproducer's own test file (a file a
  person had already changed before, left as it was, is theirs and passes). In an existing test file the change may only
  add lines: a line at HEAD changed or removed (`0.20m` → `0.30m`) is refused, and so are lines added inside an existing
  test's body (between two of its lines, or right after its first line when that line opens the body, as
  `test('x', () => {` does; only when the code graph read that file as HEAD has it). Any other existing file changed is
  refused. The refusal goes to the retry like any other check. Not seen: a checkout outside git, an untracked or
  git-ignored existing file (another ticket's proof under `e2e/stangent/`), a line added right before an existing test's
  last line, and body edits when the graph has no span for that test. The own file is compared with HEAD, so a person's
  uncommitted edits in that same file read as changes: commit them first. The feature test writer gets the same check
  (`docs/fix.md`).
- **The verdict** (truth map layer 4, D361, D364, D372; a truth map built): it comes before the test check (D408): with
  no test target but an entry that can back the ticket, the reproducer gives the verdict only and returns `stopped`;
  backed is then recorded `not-provable` with its verdict and no test. With no entry that
  can back the ticket, no verdict is asked for: **the ticket is the temporary truth (D702)**, the reproducer writes the test
  from the ticket's own words (`# No agreed rule yet` in its input), and the attempt keeps the unclear verdict (the entry it
  stopped on, or none: not covered) with `temporaryTruth: true`. With no test target as well, nothing is asked of an AI:
  `not-provable`, `noProof: unclear`. Otherwise the reproducer reads `bug-reproducer-output` v2 and gives
  `verdict` (`backed`, `contradicted`, `unclear`) with the entry (`T1` …) and words from it (its FSD sentence, the PM's
  words, its section's text, the review's note), word for word. Code checks the entry is in the input and the quote in
  it (one retry), that backed and unclear come with the test and contradicted with outcome `stopped`, and makes it **unclear**
  (`forced`, `said` kept) when the cited entry can't back a ticket. A verdict that goes against its entry's ruling
  (backed on "the code is right" or "keep"; contradicted on "the FSD is right", "remove" or "not a match") gets the
  retry, with one exception (D411): **backed on a "keep" entry whose quote is at least four of the PM's own words in
  it** stands, since "keep this code" on undocumented code keeps the feature and the words say how it should work; the
  input and `bundle.md` say so. Every other pairing keeps the check. Contradicted writes no test and runs none:
  `not-provable`, `noProof: contradicted`, `verdict` on the attempt (`bug-proof` v2). **Unclear goes on to the test
  (D702)**, the ticket as the temporary truth: `temporaryTruth: true` beside its verdict; a forced unclear the reproducer
  stopped on gets the retry, told to write the test. Either way the questions draft still asks the PM
  (`BugProof.TruthQuestion`), and the fix report says "No ruling yet". Backed goes on to
  the test as before, its verdict kept, `pmConfirmed: false` on an unconfirmed high match. Off, the reproducer reads
  exactly what it read before (v1).
- **Outcomes** (`bug-proof.json`): `reproduced` (with the other tests already failing at that commit, the baseline),
  `not-reproduced` (the test passes, or the attempt hit its cap; `noProof` says which, D106: `ran-out`, `test-passed`, `flaky`),
  `not-reproduced-flaky`, `not-provable`, `failed` (no
  valid test after one retry). Every written test names the ticket's actual result word for word (`actualQuote`); a
  reproduced one also names the words of its failure that show it (`shows`: in the whole message, not in the test's own
  source). Code checks both are real. `reproduced` shows the code differs from what the reporter expected, not that it's
  a bug (D96): code can't tell a bug from intended behaviour, so it stays a person's call. `--confirm` records the
  developer confirming the failure is the reported problem and a bug (D95, D96); until then the proof is advice, and
  the question writer is told not to call it a bug (an instruction, not a code check). A later attempt clears it. `--hint "…"` makes a new attempt; every attempt is kept.
- **`--verify` on the fix branch (D105):** `verification.result` says what the test did: `passed` (it passes, no test
  outside the baseline fails), `new-failures` (it passes, others started failing), `same-failure` (it fails with the words
  its proof named in `shows`; a proof with no `shows` compares the message without its stack), `different-failure` (it
  fails, those words gone: the reported failure looks gone and something else fails), `not-compiled` (`reason` says whether
  the error is in the test) or `not-run` (a timeout, no test found, a runner error, the test file not on the branch). `testChanged` says the test was edited
  after the proof; `othersChecked` is false when no full run judged the other tests (Playwright has none). Code describes what happened, not why: a person reads anything but a pass, and a pass can still be for the
  wrong reason (SONB-26).

## Drafts and posting (D74)

**The PM's question** (truth map layer 4, D364, D372): after a proof stopped as contradicted or
unclear, the questions draft's writer is told why and that code adds the question; code appends it to the checked text,
quoting the rule ("**For the PM:** the FSD's §1 Orders says “…”, and nobody has ruled whether the code or the FSD is
right (the code: `Core/OrderService.cs:5`). Which is right?"; no code names in the client tone), then "Reply with a
line starting `Ruling:` …". Which entry it asks about stays in `bug-proof.json`'s verdict; `ticket pull` reads the
reply back (layer 5, "`Ruling:` replies" under Pull).

`stangent ticket draft <KEY> --kind questions|resolution [--tone internal|client] [--pr base..head --pr-url …]`: code
gathers the facts (missing fields, clashes' candidates, the proof; or the PR's files, the pages and FSD sections it
reaches, the proof); `stangent-question-writer` / `stangent-summary-writer` returns the comment as parts
(`draft-output` v2, D98): each part is one sentence or line with the ids of the claims it makes, and each claim is linked.
Code checks every link, quotes word for word, that each part holds one sentence, that a questions draft asks for every
missing field and mentions a bug that wasn't reproduced when a test really ran (an attempt that only ran out can't be linked, D106), and that a `client` draft has no backticks, paths, ids or code
names, and that each claim backs one part. A part that states something with no claim is left out, not a failed draft
(D97); a pure ask (a question or "Please …" with no reason or fact in it), a greeting that is nothing else and a short
heading or lead-in need none. Code joins the kept parts into Markdown. Recorded in `drafts/<kind>-<tone>.json`
(`ticket-update` v1: `dropped` lists what was left out, `unchecked` what was kept with no claim) and `.md` (under "Left
out" and "Kept with no claim"). `stangent ticket post <KEY> <kind>[-<tone>]` posts the text
under your own login and records who and when; never twice without `--again`, and not if what the draft was made from has
changed or can't be worked out (`draft_stale`, which gives the command to make it again) without `--stale` (D108). A resolution
compares with its PR's range, so pass fixed commits: a relative range moves with a later commit.

**The feature's questions** (D471): the one draft code writes alone. When the test writer asks (D453), `feature tests-check`
writes `drafts/feature-<tone>.json` and `.md` from the checked questions (each with its proposal and the ticket's words,
then how to answer: `Answer 1: yes`, `Answer 1: <your answer>`, `Answers: yes to all`, or any reply). `stangent ticket post
<KEY> feature` posts it like any draft; it counts as current while those questions are still the open ones. The replies come
back on pull (`answers`, under Pull).

## Settings (`stangent.yaml`)

```yaml
tickets:
  site: acme.atlassian.net          # or the cloudId
  endpoint: https://mcp.atlassian.com/v2/mcp
  auth: oauth                       # or apiToken (with email)
  email: you@acme.com
  projects: [PROJ]
  bugTypes: [Bug]
  fields: { steps: Steps to Reproduce, expected: Expected Result, actual: Actual Result }
  tone: internal                    # or client
  bundleChars: 40000
  attachmentChars: 8000
  textFiles: [src/App/Localization/en.json]   # UI texts: a string in the code that is a key here reads as its text (D87)
  replay: benchmark/tickets/x/raw   # read saved results instead of Jira
  app: { build: …, start: …, url: http://localhost:8989, seed: …, readySeconds: 120, specDir: e2e/stangent, playwrightDir: e2e }
  proveBudget: { usd: 1, turns: 30 }
  dotnetArgs: ""                    # added to the proof's dotnet build/test; SolutionDir, NuGetAudit and Windows targeting come from the repo unless set here (D94)
  rank: { summaryWeight: 2, phraseBoost: 2, depthDecay: 0.35, winnerRatio: 1.5, lengthNorm: 0.1 }   # page ranking weights (D87, D94); unset keeps these
  youtrack: { stateField: State, typeField: Type, priorityField: Priority, versionsField: Affected versions }   # D642, with adapters.tickets: youtrack
```

For YouTrack: `adapters: { tickets: youtrack }` and `tickets.site: acme.youtrack.cloud`; `endpoint`, `auth` and `email`
are Jira's and unused.

Playwright runs with `.stangent.playwright.config.ts`, which stangent writes beside the repo's own config
(`playwrightDir`) on every run: the repo's config as it is, with the base URL set to `app.url`, `specDir` reachable,
and the repo's `webServer` off, since stangent starts the app (D94). `app.start` should stay in the foreground.

### The ticket's story: `stangent audit <KEY>` (AU.3, D698)

`stangent audit <KEY> [--format md]` reads only. In time order: every pull and its version, every run whose command named
the ticket (from `.stangent/runs.jsonl`: who, the command, calls, dollars, any stop and why), every state change whose id
names it (proof outcomes, steps, fix runs, drafts posted), every post to the ticket word for word (`.stangent/posted.jsonl`, AU.7), and every earlier run kept when a new one started. Then which
ticket version each proof attempt, fix or feature run and draft used, with ⚠ on any made before the ticket changed
(`stangent ticket history <KEY>` shows what changed).

