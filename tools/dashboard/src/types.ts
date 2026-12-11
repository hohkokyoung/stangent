// The truth map page's data as `stangent dashboard` serves it (src/Stangent.Dashboard/TruthMapPage.cs). The server
// decides every status; the page only draws them.

export type Status = 'ruling-needed' | 'words-needed' | 'settled' | 'not-checked';
export type Kind = 'differs' | 'not-in-app' | 'not-in-fsd' | 'not-a-match' | 'agreed';

/** A control the FSD doesn't mention, read back from the review's own sentence (D677). */
export interface Control {
  kind: string;
  label: string | null;
  code: string | null;
  screen: string;
  /** What it does, in the reviewer's words. */
  does: string | null;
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
}

export interface Row {
  key: string;
  number: string;
  title: string;
  /** The chapter's own sentences, apart from its sections. */
  whole: boolean;
  /** The row's one status word (not `status`: that name is kept for stored lifecycle state, StateChangesTests). */
  sectionStatus: Status;
  needsRuling: boolean;
  needsWords: boolean;
  differsOrMissing: boolean;
  findings: Finding[];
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
}

export interface Docs {
  project: string;
  docs: { id: string; title: string }[];
}
