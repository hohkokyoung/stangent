// The truth map page's data as `stangent dashboard` serves it (src/Stangent.Dashboard/TruthMapPage.cs). The server
// decides every status; the page only draws them.

export type Status = 'ruling-needed' | 'words-needed' | 'settled' | 'not-checked' | 'out-of-scope';
export type Kind = 'differs' | 'not-in-app' | 'not-in-fsd' | 'not-a-match' | 'agreed';

/** A control the FSD doesn't mention, read back from the review's own sentence (D677). */
export interface Control {
  kind: string;
  label: string | null;
  code: string | null;
  screen: string;
  /** What it does, in the reviewer's words. */
  does: string | null;
  /** D676: the page of the screen it is on (`#account`) and that page's title, when one address shows several. */
  page?: string | null;
  pageTitle?: string | null;
}

export interface Finding {
  kind: Kind;
  standing: string;
  waiting: boolean;
  needsWords: boolean;
  /** D781: the PM's sentence has no section of the FSD to go in yet; counted in `needsWords`. */
  needsPlace?: boolean;
  /** The FSD's sentence, when the finding has one. */
  fsd: string | null;
  /** What the app does, in the review's words. */
  app: string[];
  /** Controls the FSD doesn't mention, when the finding is about them. */
  controls: Control[];
  /** Where it stands, in words: "Ruled: the app is right", "Waiting for a ruling". */
  ruling: string;
  /** The PM's own words, when a ruling has them. */
  words: string | null;
  /** D760: ruled so that the FSD changes, and it still has the old words: `owed` while nobody has said to what, `on-save` once
   * they have (the new sentence, or `takeOut`: the sentence goes), so the next Save changes it. */
  oldWords?: 'owed' | 'on-save' | null;
  takeOut?: boolean;
  /** D767: the section its sentence goes in at the save, when the PM picked one. */
  goesIn?: string | null;
  /** D760: its sentence is out of the FSD; the finding stays as the record of why. */
  takenOut?: boolean;
  /** Who answered and on what day (from git), and whether that answer is committed (final) or a draft. */
  by: string | null;
  on: string | null;
  committed: boolean | null;
  /** D693: the question's number in truth-map.json; null when it has none. */
  question?: number | null;
  /** D721: the ticket the ruling came from (its `jira:` line in rulings.yaml). */
  ticket?: string | null;
  /** The entry's identity (section and sentence or link), as a pulled ticket's bug proof names it. */
  entry?: string | null;
  /** The ruling as rulings.yaml stores it (`code-right`, `fsd-right`, `restated`, `keep`, `remove`), or null. */
  rulingCode?: string | null;
  /** D762: it has no answer of its own and goes with the answer on its whole feature: nothing waits here. */
  follows?: boolean;
  /** D762, D764: the behaviours it is about, by id: the one it links to, and those that start on a code line it cites. */
  flows?: string[];
  /** D762: the PM's own answer on a behaviour the review never listed: the behaviour's name says what it is, not a note. */
  own?: boolean;
  /** D724: the index of the section's sentence this finding quotes, when it quotes one. */
  sentence?: number | null;
  /** D803: every sentence of the section it speaks of, by index: one that spans two is on both pages. */
  sentences?: number[];
  /** D803: the code lines behind it ("src/a.ts:12"). */
  evidence?: string[];
}

/** D803: one part of a sentence as its own check answered it, with the lines that show it. */
export interface SentenceClaim { words: string; answer: 'does' | 'different' | 'missing' | 'cant-tell'; note: string; evidence: { at: string; text: string }[] }

export interface RowSentence {
  text: string;
  mark: Mark;
  /** D803: its page's address, the same while its words are; none for a title or a lead-in nothing speaks of. */
  id?: string | null;
  /** What it stands under, where it says little alone. */
  under?: string[];
  /** Its own check (D802): when, what each part came to, and whether the code it read changed since. Null when never checked alone. */
  check?: {
    answer: 'does' | 'different' | 'missing' | 'cant-tell' | 'no-claim'; why: string | null; claims: SentenceClaim[]; at: string; codeChanged: boolean | null;
    elsewhere: { doc: string; title: string; section: string; quote: string; note: string }[];
  } | null;
}

/** D724: a sentence's mark in The text tab. */
export type Mark = 'needs-you' | 'agreed' | 'ruled-app' | 'ruled-fsd' | 'ruled-words' | 'ruled' | 'not-a-match' | 'none';

export interface Row {
  key: string;
  number: string;
  title: string;
  /** The chapter's own sentences, apart from its sections. */
  whole: boolean;
  /** The row's one status word (not `status`: that name is kept for stored lifecycle state, StateChangesTests). */
  sectionStatus: Status;
  /** D680: why it has that status, in one line: "2 findings, both answered by Planter PM on 18 Nov 2026." */
  why: string;
  needsRuling: boolean;
  needsWords: boolean;
  differsOrMissing: boolean;
  findings: Finding[];
  /** D679: in "Not in scope", the heading the app's own menu lists this page under ("Server"; "Other pages" for none).
   * Absent when the list has no headings at all. */
  group?: string;
  /** D727 (1): the one count of what waits on the PM here (rulings waiting plus words owed). */
  need?: number;
  /** D724: the section's own sentences, each with its mark. */
  sentences?: RowSentence[];
  /** D733: the section's text laid out as the FSD page lays it out, for The text tab: no marks. */
  blocks?: ReadingBlock[];
  /** D727 (5): the code no section covers: its count is a backlog, shown grey, never "Needs you". */
  backlog?: boolean;
}

export interface Chapter {
  number: string;
  title: string;
  /** Not an FSD chapter: the code no section covers. */
  extra: boolean;
  rows: Row[];
}

export interface Waiting {
  key: string;
  number: string;
  title: string;
  what: string;
}

/** D762: a feature the FSD has no section for, with the one question on it and the rulings on what is in it. `leftOut`: the
 * project's own settings (`fsd.scope`) leave it out of the FSD, so nothing is asked. */
export interface Feature {
  id: string;
  title: string;
  screen: string | null;
  menu: string | null;
  /** Its title is a part of the app's code name. */
  part: boolean;
  leftOut: boolean;
  question: Finding;
  row: Row;
}

export interface TruthMapData {
  doc: string;
  title: string;
  project: string;
  commit: string | null;
  /** Whether the app's code changed after that commit (git; Stangent's own files left out); null when git can't tell. */
  codeChanged?: boolean | null;
  /** D813: where prod's code was read from (origin/main, main); null when the project has no prod branch yet. */
  prodRef?: string | null;
  /** D813: the branch `release.prod` names. */
  prodBranch?: string | null;
  sections: number;
  settled: number;
  waiting: Waiting[];
  chapters: Chapter[];
  /** D762: null or absent when the app's behaviours couldn't be read. */
  features?: Feature[] | null;
  /** D705: the map this page was built from, sent back with an answer so one given against an older map is refused. */
  mapId?: string;
}

/** D706: the FSD as last committed, laid out for reading (GET /api/fsd/<doc>). */
export type ReadingBlock =
  | { kind: 'sentences'; sentences: string[] }
  | { kind: 'list'; ordered: boolean; items: string[] }
  | { kind: 'table'; rows: string[][] }
  | { kind: 'picture'; caption: string };

export interface ReadingSection {
  id: string;
  level: number;
  number: string;
  title: string;
  blocks: ReadingBlock[];
}

export interface Reading {
  doc: string;
  title: string;
  /** The last commit that changed the chapters: its short id, day and author. Null when nothing is committed. */
  commit: string | null;
  date: string | null;
  by: string | null;
  /** The day this copy was made. */
  made: string;
  contents: Omit<ReadingSection, 'blocks'>[];
  front: ReadingBlock[];
  sections: ReadingSection[];
}

/** D705: where saving stands (GET /api/changes/<doc>). */
export interface Changes {
  doc: string;
  mapId: string;
  /** Answers written but not committed. */
  unsavedAnswers: number;
  /** Files under specs/fsd/<doc>/ a save would commit. */
  files: string[];
  words: {
    /** Rulings whose sentence Save changes or takes out (D760): the PM said to what (free). */
    own: number;
    /** Where each of those goes and whose ruling it is: who and when once saved, null for an answer not saved yet. */
    ownFrom?: { where: string; by: string | null; on: string | null; /** D764: a new sentence, not a changed one. */ adds?: boolean }[];
    /** Code no section covers, with the PM's words: each needs a section picked, on the truth map (D781). */
    toPlace: { question: number | null; title: string; words: string | null; page: string | null }[];
    /** Rulings that the app is right with no new sentence: the PM writes one, or an AI drafts it (paid). */
    toDraft: number;
    /** D781: the spending limit to suggest for them, and what it goes by: this FSD's last drafting run, else similar AI steps. */
    draftGuide?: { suggestedUsd: number; eachUsd: number; lastRun: { sentences: number; costUsd: number } | null } | null;
    sections: { id: string; number: string; title: string }[];
  };
  branch: string | null;
  /** The git name a save is made under; null when git has none. */
  user: string | null;
  draft: Draft | null;
  /** Whether this copy of Stangent can run the AI step. */
  aiScripts: boolean;
}

export interface Draft {
  state: 'running' | 'done' | 'failed';
  started: string;
  capUsd: number;
  exit: number | null;
  summary: string | null;
  error: string | null;
}

/** D705: what Save commits (POST /api/review/<doc>): fsd check's list and each changed sentence. */
export interface Review {
  ok: boolean;
  status: 'refused' | 'unchanged' | 'ready';
  changes: Record<'added' | 'removed' | 'renamed' | 'moved' | 'changed', { id: string; heading?: string; was?: string; now?: string }[]>;
  refused: { kind: string; message: string }[];
  warnings: { kind: string; message: string }[];
  /** D760: the PM's words that can't go into the FSD as they are: the sentence each was for, and why. */
  notGoingIn?: { quote: string | null; why: string }[];
  sentences: {
    file: string | null;
    under: string | null;
    before: string[];
    after: string[];
    /** The rulings the new words came from: who and when once saved (null: an answer not saved yet); drafted by AI or not. */
    from?: { by: string | null; on: string | null; drafted: boolean }[];
  }[];
}

export interface Saved {
  saved: boolean;
  commit?: string;
  by?: string;
  branch?: string;
  answers: number;
  summary: string;
}

export interface Docs {
  project: string;
  docs: { id: string; title: string }[];
}

// ---- the Tests page (D708) ---------------------------------------------------------------------------------------------

/** D708 (1): one word for how likely a test notices a break, decided by the server. */
export type Coverage = 'none' | 'very-low' | 'low' | 'medium' | 'high' | 'not-measured';
/** A priority as `tests answer` takes it; '' is none set (a behaviour then takes its area's). */
export type Priority = '' | 'critical' | 'important' | 'not-needed';

/** Whether an answer is as last committed, and who gave it when it is. */
export type Answered = { saved: boolean; by?: string; on?: string };

export type EdgeCase = Answered & {
  /** As `tests answer` takes it: "7.1 E6", or the AI's own "7.1 X1". */
  number: string;
  name: string;
  text: string;
  /** D774: critical or important is a real problem the app doesn't handle; not-needed is fine as it is. */
  answer: Exclude<Priority, ''> | null;
  note: string | null;
  /** One of the AI's own cases, beyond the six kinds code looks for (D634). */
  own: boolean;
  /** The code it cited has changed since. */
  stale: boolean;
  /** D742: how much it matters before the PM decides, null when worded before weights; `weightBy` says whose: code's (E3, E4) or the AI's. */
  weight?: 'serious' | 'minor' | null;
  weightWhy?: string | null;
  weightBy?: 'code' | 'ai' | null;
  /** D797, on one called critical or important: the key that never changes, the ticket it became (D796) and its address there. */
  key?: string; ticket?: string | null; url?: string | null;
  /** Tickets pulled on this machine whose own code it is in. */
  tickets?: string[];
};

/** D795: a project whose dashboard was opened on this machine. */
export type Project = { path: string; name: string; current: boolean };

export type Behaviour = Answered & {
  number: string;
  name: string;
  /** No business words yet: named by code from the button's text or the function it calls (D710). */
  codeName: boolean;
  /** D717: the writer's short name (about five words) for the row; `name` is the full sentence, shown when opened. */
  shortName?: string | null;
  /** D710: the screen it starts on, in words; the server sends behaviours in screen order. */
  screen: string;
  spec: string | null;
  coverage: Coverage;
  /** D709: what could go wrong at a high level, by code; none when it only shows things. */
  risks: ('access' | 'data' | 'outside')[];
  /** The risks in one sentence ("Worth testing: it saves data and checks who's allowed."), or null (D740). */
  risksSaid: string | null;
  priority: Priority;
  cases: EdgeCase[];
  /** D714 (3): the FSD sections whose sentences link this behaviour. */
  sections?: { doc: string; section: string; sentence: string }[];
  /** D713: the three parts, once the writer has worded the behaviour. */
  parts?: BehaviourParts;
  /** The behaviour's permanent id, as a sentence added for it is linked (D755). */
  id?: string;
  /** D755: no sentence links it: the sections it looks like it belongs to, by code, and why. A suggestion, never a link. */
  fits?: { doc: string; section: string }[];
  fitWhy?: string | null;
  /** D761: the feature it belongs to (`TestsData.groups`), as the grouping step decided, and why. Null and `grouped`: it belongs
   * nowhere; null and not: undecided. */
  group?: string | null;
  grouped?: boolean;
  groupWhy?: string;
  /** D762: a ruling means its tests go or change, with the app's code: the mark's word, the ruling it comes from, what happens to its
   * tests, and the test classes (`shared` ones also run other behaviours). `feature`: the ruling was on that whole feature. */
  testMark?: { kind: 'remove' | 'update'; word: string; why: string; todo: string; expect: string | null; feature: string | null; codeChanged: boolean; tests: string[]; shared: string[] };
  /** D757, D768: the rank it takes with none of its own, and whose: its section's or feature's, else the one its part of the app was
   * given before ranks went by feature; null when none has one. */
  inherits?: Priority;
  inheritsFrom?: 'section' | 'feature' | 'area' | null;
};

/** D768: a feature's rank, which covers everything in it. `number` is how an answer names it. */
export type FeatureRank = Answered & {
  number: string;
  priority: Priority;
  coverage: Coverage;
  said: string;
  suggested: Suggested | null;
};
/** D757: an FSD section's. `coverage` and `said` are of what its own sentences link to (D754), when they link to anything. */
export type SectionRank = FeatureRank & { doc: string; section: string };

/** How well a test checks one rule (D713): tested, partly, read not proven, not tested, not measured, handled in code. */
export type RuleMark = 'checks' | 'runs' | 'read' | 'none' | 'unmeasured' | 'handled';
/** D715: what kind of rule, set by code: who may do it, a check on what's typed or sent, or the rest. */
export type RuleTag = 'access' | 'input' | 'business';
export type BehaviourRule = {
  text: string; code: boolean; mark: RuleMark; tag?: RuleTag | null;
  /** D773: what an answer names it by ("7.1 R3f2a91bc"), the PM's own priority on it, and whether that is saved. */
  number?: string; priority?: Priority; saved?: boolean;
};
export type BehaviourParts = {
  does: BehaviourRule[];
  access: BehaviourRule[];
  handled: { kind: string; by: string }[];
  quiet: string[];
  moreHandled: number;
  /** D791: how many checks shared with other parts of the app are not among the rules. */
  moreShared?: number;
  /** D791: an AI has worded it and looked for its edge cases; false: the rules are the code's, and nothing is known of edge cases. */
  worded?: boolean;
  /** Answers on edge cases the code check refused, or that never came. */
  dropped?: number;
};

/** D709: code's suggested priority with its reason; never an answer until the PM uses it. */
/** `why` is the full reason with counts, for an opened row; `brief` the row's own, no counts. */
export type Suggested = { call: Exclude<Priority, ''>; why: string; brief: string };

export type TestArea = Answered & {
  number: string;
  name: string;
  coverage: Coverage;
  /** The counts behind the word, in one sentence. */
  said: string;
  priority: Priority;
  /** Null for an area with no behaviours of its own (shared code). */
  suggested: Suggested | null;
  /** D754: the same three for what's left of the area once its behaviours sit with a feature (D761). */
  left?: { coverage: Coverage; said: string; suggested: Suggested | null };
  behaviours: Behaviour[];
};

/** D761: one feature of the app: an FSD section (`doc`, `section`), or one the FSD has no section for, which the app has on a tab
 * of `screen` under its menu's heading `menu`, or as a `part` of its own (`title` is then the part's code name). */
export type FeatureGroup = { id: string; title: string; doc: string | null; section: string | null; screen: string | null; menu: string | null; part: boolean;
  /** D768: null for an FSD section, whose rank is in `sections`. */ rank?: FeatureRank | null };

export type TestsData = {
  mapId: string;
  areas: TestArea[];
  /** D796: the project's tracker, "Jira" or "YouTrack"; none, and an edge case is fixed by its own key. */
  tracker?: string | null;
  /** D757: each FSD section something the app does belongs to. */
  sections?: SectionRank[];
  /** D761: every feature that holds a behaviour, in the order they are listed. */
  groups?: FeatureGroup[];
  ranked: number;
  casesWaiting: number;
  /** Answers that differ from the last commit: Save commits them. */
  unsaved: number;
  user: string | null;
  branch: string | null;
};

export type TestsSaved = { saved: boolean; summary: string; commit?: string; by?: string; branch?: string; answers: number };

// ---- tickets (D721, D722) ---------------------------------------------------------------------------------------------

export interface LinkedTicket {
  key: string;
  title: string | null;
  /** The ticket in its own tracker, which alone says how far it is (D799); null when no real site is known. */
  url: string | null;
  /** When it was last pulled on this machine; null for one known only from a committed file. */
  pulled: string | null;
  /** The findings it is linked to: created from its ruling (D799), a ruling drawn from its reply, or the entry its bug proof stopped on. */
  entries: { entry: string; how: 'created' | 'ruling' | 'proof' }[];
  /** Stangent's question to the PM, posted on the ticket. */
  question: { at: string; by: string | null } | null;
  /** The latest comment after that question, Stangent's own left out. */
  comment: { author: string | null; created: string | null; text: string | null } | null;
  /** The question waits on the PM: its finding has no ruling yet. */
  waiting: boolean;
  /** Asked about nothing the FSD covers. */
  notCovered?: boolean;
  /** D722: rulings posted to it from the dashboard. */
  posted: { entry: string; by: string | null; at: string | null; commentId: string | null }[];
  /** D816: each environment whose branch is here, prod last, and whether a commit on it names the ticket. */
  where?: { env: string; branch: string; on: boolean; commit: string | null }[];
}

export interface TicketsData {
  doc: string;
  tickets: LinkedTicket[];
}
