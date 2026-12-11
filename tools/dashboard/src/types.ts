// The truth map page's data as `stangent dashboard` serves it (src/Stangent.Dashboard/TruthMapPage.cs). The server
// decides every status; the page only draws them.

export type Status = 'ruling-needed' | 'words-needed' | 'settled' | 'not-checked';
export type Kind = 'differs' | 'not-in-app' | 'not-in-fsd' | 'not-a-match' | 'agreed';

export interface Finding {
  kind: Kind;
  standing: string;
  waiting: boolean;
  needsWords: boolean;
  /** The FSD's sentence, when the finding has one. */
  fsd: string | null;
  /** What the app does, in the review's words. */
  app: string[];
  /** Where it stands, in words: "Ruled: app kept", "Waiting for a ruling". */
  ruling: string;
  /** The PM's own words, when a ruling has them. */
  words: string | null;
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
  sections: number;
  settled: number;
  waiting: Waiting[];
  chapters: Chapter[];
}

export interface Docs {
  project: string;
  docs: { id: string; title: string }[];
}
