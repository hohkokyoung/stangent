import type { Kind, Status } from './types';

// DESIGN.md's status words: the same word means the same thing on every page.
export const statusWords: Record<Status, string> = {
  'ruling-needed': 'Ruling needed',
  'words-needed': 'Words needed',
  settled: 'Settled',
  'not-checked': 'Not checked',
  'out-of-scope': 'Out of scope',
};

export const kindWords: Record<Kind, string> = {
  differs: 'Differs',
  'not-in-app': 'Not in the app',
  'not-in-fsd': 'Not in the FSD',
  'not-a-match': 'Not a match',
  agreed: 'Agreed',
};
