import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { TruthMap } from './TruthMap';
import type { Finding, Row, TruthMapData } from './types';

afterEach(cleanup);

const finding = (over: Partial<Finding>): Finding => ({
  kind: 'agreed', standing: 'confirmed', waiting: false, needsWords: false, fsd: 'A sentence.', app: [], controls: [], ruling: 'Confirmed',
  words: null, by: null, on: null, committed: null, ...over,
});
const row = (over: Partial<Row>): Row => ({
  key: 'S-1', number: '1.1', title: 'A section', whole: false, sectionStatus: 'settled', needsRuling: false, needsWords: false,
  differsOrMissing: false, findings: [finding({})], ...over,
});

// Shaped like Kavita's: one ruling waiting in 7.2, words owed in 7.1, a section nothing was compared with.
const data: TruthMapData = {
  doc: 'kavita-fsd', title: 'Kavita FSD', project: 'Kavita', commit: 'f4abc65', sections: 4, settled: 1,
  waiting: [{ key: 'S-0019', number: '7.2', title: 'Reading list details', what: 'The FSD and the app disagree.' }],
  chapters: [
    {
      number: '7', title: 'Reading lists', extra: false,
      rows: [
        row({ key: 'S-0018', number: '7.1', title: 'Reading lists screen', sectionStatus: 'words-needed', needsWords: true,
          findings: [finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, app: ['Selects a card.'], needsWords: true, ruling: 'Kept, needs words' })] }),
        row({ key: 'S-0019', number: '7.2', title: 'Reading list details', sectionStatus: 'ruling-needed', needsRuling: true, differsOrMissing: true,
          findings: [finding({ kind: 'differs', standing: 'blank', waiting: true, fsd: 'More than 25 items.', app: ['More than 10 items.'], ruling: 'Waiting for a ruling' })] }),
      ],
    },
    { number: '8', title: 'Browse', extra: false, rows: [row({ key: 'S-0021', number: '8.1', title: 'People', sectionStatus: 'not-checked', findings: [] }), row({ key: 'S-0022', number: '8.2', title: 'Person page' })] },
  ],
};

describe('the truth map page', () => {
  it('says where things stand in one line, with one figure', () => {
    render(<TruthMap data={data} />);
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Truth map');
    expect(screen.getByText(/1 of 4 sections are settled/)).toBeTruthy();
  });

  it('shows each section once with one status word', () => {
    render(<TruthMap data={data} />);
    const name = (n: string) => screen.getByRole('button', { name: new RegExp(n) });
    expect(name('Reading list details').textContent).toContain('Ruling needed');
    expect(name('Reading lists screen').textContent).toContain('Words needed');
    expect(name('People').textContent).toContain('Not checked');
    expect(name('Person page').textContent).toContain('Settled');
  });

  it('opens a row in place to its findings in words', () => {
    render(<TruthMap data={data} />);
    const head = screen.getByRole('button', { name: /Reading list details/ });
    expect(head.getAttribute('aria-expanded')).toBe('false');
    fireEvent.click(head);
    expect(head.getAttribute('aria-expanded')).toBe('true');
    const detail = document.getElementById(head.getAttribute('aria-controls')!)!;
    expect(within(detail).getByText('Differs')).toBeTruthy();
    expect(detail.textContent).toContain('In the app: More than 10 items.');
    expect(detail.textContent).toContain('Waiting for a ruling');
  });

  it('says a section with nothing compared plainly', () => {
    render(<TruthMap data={data} />);
    fireEvent.click(screen.getByRole('button', { name: /People/ }));
    expect(screen.getByText('Stangent found no code to compare these sentences with.')).toBeTruthy();
  });

  it('filters to the sections that need a ruling', () => {
    render(<TruthMap data={data} />);
    fireEvent.click(screen.getByRole('button', { name: 'Ruling needed' }));
    expect(screen.getByRole('button', { name: 'Ruling needed' }).getAttribute('aria-pressed')).toBe('true');
    expect(screen.queryByRole('button', { name: /Person page/ })).toBeNull();
    expect(screen.getByRole('button', { name: /Reading list details/ })).toBeTruthy();
    expect(screen.queryByRole('heading', { name: /Browse/ })).toBeNull();
  });

  it('names the one ruling that waits, and Open opens its row', () => {
    render(<TruthMap data={data} />);
    expect(screen.getByText('Ruling needed in 7.2 Reading list details.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Open' }));
    expect(screen.getByRole('button', { name: /Reading list details/ }).getAttribute('aria-expanded')).toBe('true');
  });

  it('shows no notice when nothing waits', () => {
    render(<TruthMap data={{ ...data, waiting: [] }} />);
    expect(screen.queryByRole('button', { name: 'Open' })).toBeNull();
  });
});

describe('code names in the review\'s words', () => {
  it('shows routes as code', async () => {
    const { Inline } = await import('./TruthMap');
    const { container } = render(<p><Inline text={'the button on /lists/:readingListId. Removes all.'} /></p>);
    expect(container.querySelector('code')?.textContent).toBe('/lists/:readingListId');
    expect(container.textContent).toBe('the button on /lists/:readingListId. Removes all.');
  });

  it('shows backticked names as code and leaves odd backticks alone', async () => {
    const { Inline } = await import('./TruthMap');
    const { container } = render(<p><Inline text="a button with no label (`openFilter` in the code)" /></p>);
    expect(container.querySelector('code')?.textContent).toBe('openFilter');
    cleanup();
    const odd = render(<p><Inline text="one ` alone" /></p>);
    expect(odd.container.textContent).toBe('one ` alone');
  });
});

describe('controls the FSD doesn\'t mention', () => {
  const control = (label: string | null, does: string, screen = '/book') => ({ kind: 'button', label, code: label ? null : 'closeReader', screen, does });
  const kept = (controls: ReturnType<typeof control>[]) =>
    finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, needsWords: true, ruling: 'Kept: words still to write', by: 'Pat', on: '2026-11-18', committed: true, controls });

  it('names the screen once and each control in one short line', () => {
    const row0 = row({ key: 'S-9', number: '4.2', title: 'Book reader', sectionStatus: 'words-needed', findings: [kept([control('Next', 'Goes to the next chapter.'), control(null, 'Closes the reader.')])] });
    render(<TruthMap data={{ ...data, chapters: [{ number: '4', title: 'Readers', extra: false, rows: [row0] }] }} />);
    fireEvent.click(screen.getByRole('button', { name: /Book reader/ }));
    const detail = document.getElementById('row-S-9-detail')!;
    expect(detail.textContent).toContain('“Next” button: Goes to the next chapter.');
    expect(detail.textContent).toContain('Button with no label (closeReader): Closes the reader.');
    expect(detail.textContent!.match(/On \/book/g)).toHaveLength(1);
    expect(detail.textContent).not.toContain("doesn't mention");
  });

  it('shows the tag and ruling once for findings that stand the same way, keeping every control', async () => {
    const { mergeFindings } = await import('./TruthMap');
    const merged = mergeFindings([kept([control('A', 'a.')]), kept([control('B', 'b.', '/other')]), finding({})]);
    expect(merged).toHaveLength(2);
    expect(merged[0].controls.map((c) => c.label)).toEqual(['A', 'B']);
  });

  it('says who answered, when, and whether it is only a draft', async () => {
    const { answeredWords } = await import('./TruthMap');
    expect(answeredWords({ by: 'Pat', on: '2026-11-18', committed: true, waiting: false })).toBe(' (Pat, 18 Nov 2026)');
    expect(answeredWords({ by: 'Pat', on: '2026-11-18', committed: false, waiting: false })).toBe(' (Pat, 18 Nov 2026, not committed yet, a draft)');
    expect(answeredWords({ by: null, on: null, committed: null, waiting: true })).toBe('');
  });
});

describe('whether the rulings may be out of date', () => {
  it('says so when the app changed since the comparison, and says it still stands when not', () => {
    render(<TruthMap data={{ ...data, codeChanged: true }} />);
    expect(screen.getByText(/some rulings may be out of date/)).toBeTruthy();
    cleanup();
    render(<TruthMap data={{ ...data, codeChanged: false }} />);
    expect(screen.getByText(/every ruling still stands/)).toBeTruthy();
  });
});
