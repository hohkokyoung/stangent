import type { ReactNode } from 'react';

/** What a status word asks of the reader. */
export type StatusKind = 'waits' | 'write' | 'problem' | 'weak' | 'done' | 'neutral';

/** The look follows what the word means, never a colour picked beside it (D808): two words of one colour can ask for opposite
 * things. A word not here is neutral: a fact, with nothing to do about it. */
const kinds: Record<Exclude<StatusKind, 'neutral'>, readonly string[]> = {
  waits: ['Needs your ruling', 'To confirm', 'To decide'],
  write: ['FSD still to change', 'Words needed'],
  problem: ['Differs', 'Not handled', 'Not tested', 'None', 'Very low', 'Deploy failed', 'Tests to be removed', 'Tests to check', 'Tests need updating', 'Needs a test'],
  weak: ['Low', 'Partly tested', 'Read, not proven'],
  done: ['Agreed', 'Done', 'Passing', 'Fine as it is', 'Tested', 'High'],
};

export const statusKind = (word: string): StatusKind =>
  (Object.keys(kinds) as (keyof typeof kinds)[]).find((k) => kinds[k].includes(word)) ?? 'neutral';

/** D808: a status on every page: its word on a tint, small corners. `before` is what the word is about, where no column says it. */
export function Status({ word, before }: { word: string; before?: ReactNode }) {
  return <span className={`status status-${statusKind(word)}`}>{before}{word}</span>;
}
