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
  /** Who answered and on what day (from git), and whether that answer is committed (final) or a draft. */
  by: string | null;
  on: string | null;
  committed: boolean | null;
  /** D693: the question's number in truth-map.json; null when it has none. */
  question?: number | null;
  /** D705: every question a merged group stands for (listed controls shown as one), each with its own controls, so each
   * control gets its own answer and sentence. */
  parts?: { question: number; controls: Control[] }[];
}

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

export interface TruthMapData {
  doc: string;
  title: string;
  project: string;
  commit: string | null;
  /** Whether the app's code changed after that commit (git; Stangent's own files left out); null when git can't tell. */
  codeChanged?: boolean | null;
  sections: number;
  settled: number;
  waiting: Waiting[];
  chapters: Chapter[];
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
    /** Rulings with the PM's own words, ready to write into the FSD (free). */
    own: number;
    /** Where each of those goes and whose ruling it is: who and when once saved, null for an answer not saved yet. */
    ownFrom?: { where: string; by: string | null; on: string | null }[];
    /** Code no section covers, with the PM's words: each needs a section picked. */
    toPlace: { question: number | null; title: string; words: string | null; page: string | null }[];
    /** Rulings that the app is right: an AI drafts each sentence (paid). */
    toDraft: number;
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
  answer: 'gap' | 'fine' | null;
  note: string | null;
  /** Answered for the kind across the whole area (in Claude Code); a behaviour's own answer wins. */
  ofArea: boolean;
  /** One of the AI's own cases, beyond the six kinds code looks for (D634). */
  own: boolean;
  /** The code it cited has changed since. */
  stale: boolean;
};

export type Behaviour = Answered & {
  number: string;
  name: string;
  /** No business words yet: named by code from the button's text or the function it calls (D710). */
  codeName: boolean;
  /** D710: the screen it starts on, in words; the server sends behaviours in screen order. */
  screen: string;
  spec: string | null;
  coverage: Coverage;
  /** D709: what could go wrong at a high level, by code; none when it only shows things. */
  risks: ('access' | 'data' | 'outside')[];
  /** The risks in one sentence ("Changes saved data and decides who may do it."), or null. */
  risksSaid: string | null;
  priority: Priority;
  cases: EdgeCase[];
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
  behaviours: Behaviour[];
};

export type TestsData = {
  mapId: string;
  areas: TestArea[];
  ranked: number;
  casesWaiting: number;
  /** Answers that differ from the last commit: Save commits them. */
  unsaved: number;
  user: string | null;
  branch: string | null;
};

export type TestsSaved = { saved: boolean; summary: string; commit?: string; by?: string; branch?: string; answers: number };
