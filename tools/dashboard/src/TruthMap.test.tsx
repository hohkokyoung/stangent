import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { TruthMap } from './TruthMap';
import type { Finding, Row, TruthMapData } from './types';

afterEach(cleanup);
// jsdom has no scrolling: "Open" scrolls its row into view a frame later, which can land while a later test waits.
Element.prototype.scrollIntoView ??= function () {};

const finding = (over: Partial<Finding>): Finding => ({
  kind: 'agreed', standing: 'confirmed', waiting: false, needsWords: false, fsd: 'A sentence.', app: [], controls: [], ruling: 'Confirmed',
  words: null, by: null, on: null, committed: null, ...over,
});
const row = (over: Partial<Row>): Row => ({
  key: 'S-1', number: '1.1', title: 'A section', whole: false, sectionStatus: 'settled', why: '', needsRuling: false, needsWords: false,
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
    // D681: the app's side of the finding, beside the FSD's.
    expect(detail.querySelector('.side-app')!.textContent).toContain('More than 10 items.');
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

  it('names a page inside one address once, by its title (D676)', () => {
    const onPage = (label: string, page: string, pageTitle: string) => ({ ...control(label, `${label}s.`, '/settings'), page, pageTitle });
    const row0 = row({ key: 'S-7', number: '9.1', title: 'Account', sectionStatus: 'words-needed',
      findings: [kept([onPage('Save', '#account', 'Account'), onPage('Reset', '#account', 'Account'), control('Help', 'Helps.', '/settings')])] });
    render(<TruthMap data={{ ...data, chapters: [{ number: '9', title: 'Settings', extra: false, rows: [row0] }] }} />);
    fireEvent.click(screen.getByRole('button', { name: /Account/ }));
    const detail = document.getElementById('row-S-7-detail')!;
    expect(detail.textContent!.match(/On the page “Account” \(\/settings#account\)/g)).toHaveLength(1);
    expect(detail.textContent).toContain('On /settings');
    expect(detail.textContent).toContain('“Reset” button: Resets.');
  });

  it('lists pages the FSD leaves out under the headings of the app\'s own menu (D679)', () => {
    const out = (key: string, title: string, group?: string) => row({ key, number: '', title, sectionStatus: 'settled', group });
    const rows = [out('m1', 'Metadata Controls', 'Import'), out('media', 'Media', 'Server'), out('oidc', 'OpenID Connect', 'Server'), out('help', 'Help', 'Other pages')];
    render(<TruthMap data={{ ...data, chapters: [{ number: '', title: 'Not in scope: pages the FSD leaves out', extra: true, rows }] }} />);
    const server = screen.getByRole('group', { name: 'Server' });
    expect(within(server).getAllByRole('button').map((b) => b.textContent)).toEqual(['MediaSettled', 'OpenID ConnectSettled']);
    expect(screen.getAllByRole('heading', { level: 4 }).map((h) => h.textContent)).toEqual(['Import', 'Server', 'Other pages']);
  });

  it('says under each row why it has its status (D680)', () => {
    const row0 = row({ key: 'S-3', title: 'Home', why: '2 findings, both answered by Planter PM on 18 Nov 2026.' });
    render(<TruthMap data={{ ...data, chapters: [{ number: '1', title: 'Home', extra: false, rows: [row0] }] }} />);
    expect(screen.getByRole('button', { name: /Home/ }).textContent).toContain('both answered by Planter PM on 18 Nov 2026');
  });

  it('under a filter, an opened row shows only the findings that answer it, the rest one click away (D680)', () => {
    const waiting = finding({ kind: 'differs', standing: 'blank', waiting: true, fsd: 'Waits.', ruling: 'Waiting for a ruling' });
    const done = finding({ fsd: 'Already agreed.' });
    const row0 = row({ key: 'S-5', title: 'Series details', sectionStatus: 'ruling-needed', needsRuling: true, findings: [waiting, done, done] });
    render(<TruthMap data={{ ...data, chapters: [{ number: '3', title: 'Series', extra: false, rows: [row0] }] }} />);
    fireEvent.click(screen.getByRole('button', { name: 'Ruling needed' }));
    fireEvent.click(screen.getByRole('button', { name: /Series details/ }));
    const detail = document.getElementById('row-S-5-detail')!;
    expect(detail.textContent).toContain('Waits.');
    expect(detail.textContent).not.toContain('Already agreed.');
    fireEvent.click(within(detail).getByRole('button', { name: 'Show the other 2 findings in this section' }));
    expect(detail.textContent).toContain('Already agreed.');
    // With no filter, everything shows and there is nothing to show more of.
    fireEvent.click(screen.getByRole('button', { name: 'All' }));
    expect(within(document.getElementById('row-S-5-detail')!).queryByRole('button', { name: /Show the other/ })).toBeNull();
  });

  it('says a ruling as one plain sentence, first in the finding (D680)', async () => {
    const { rulingSentence } = await import('./TruthMap');
    const said = (f: Parameters<typeof rulingSentence>[0]) => Object.values(rulingSentence(f)).join('');
    expect(said({ ruling: 'Ruled: the app is right', by: 'Planter PM', on: '2026-11-18', committed: true, waiting: false }))
      .toBe('Planter PM ruled on 18 Nov 2026: the app is right.');
    expect(said({ ruling: 'Confirmed', by: 'Pat', on: '2026-11-18', committed: false, waiting: false }))
      .toBe('Pat confirmed it on 18 Nov 2026. Not saved yet.');
    expect(said({ ruling: 'Waiting for a ruling', by: null, on: null, committed: null, waiting: true })).toBe('Waiting for a ruling');
    const row0 = row({ key: 'S-3', title: 'Home', findings: [finding({ kind: 'differs', fsd: 'Up to 50.', ruling: 'Ruled: the app is right', by: 'Planter PM', on: '2026-11-18', committed: true })] });
    render(<TruthMap data={{ ...data, chapters: [{ number: '1', title: 'Home', extra: false, rows: [row0] }] }} />);
    fireEvent.click(screen.getByRole('button', { name: /Home/ }));
    // D681: the ruling sits in the strip under the two sides.
    expect(document.querySelector('#row-S-3-detail .ruling-strip .finding-ruling')!.textContent).toBe('Planter PM ruled on 18 Nov 2026: the app is right.');
  });

  it('shows the FSD and the app side by side, saying so when a side has nothing (D681)', () => {
    const undocumented = finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, app: ['Shows a star.'], ruling: 'Waiting for a ruling', waiting: true });
    const agreed = finding({ kind: 'agreed', fsd: 'Shows a star.', app: [] });
    const row0 = row({ key: 'S-8', title: 'Stars', sectionStatus: 'ruling-needed', needsRuling: true, findings: [undocumented, agreed] });
    render(<TruthMap data={{ ...data, chapters: [{ number: '8', title: 'Browse', extra: false, rows: [row0] }] }} />);
    fireEvent.click(screen.getByRole('button', { name: /Stars/ }));
    const findings = document.querySelectorAll('#row-S-8-detail .finding');
    expect([...findings[0].querySelectorAll('.side')].map((s) => s.textContent)).toEqual(['The FSD saysSays nothing about this.', 'The app doesShows a star.']);
    expect(findings[0].querySelector('.ruling-strip')!.className).toBe('ruling-strip waiting');
    expect(findings[1].querySelector('.side-app')!.textContent).toBe('The app doesDoes what the FSD says.');
    // The kind heads its box: its tag, then the kind in plain words.
    expect(findings[0].querySelector('.finding-head')!.textContent).toBe("Not in the FSDThe app does it; the FSD doesn't say it.");
  });

  it('shows every row status in the same tinted tag shape (D683, owner: "same as this tagging shape")', () => {
    render(<TruthMap data={{ ...data, chapters: [{ number: '1', title: 'Home', extra: false, rows: [
      row({ key: 'a', title: 'Settled one', sectionStatus: 'settled' }), row({ key: 'b', title: 'Unchecked one', sectionStatus: 'not-checked', findings: [] })] }] }} />);
    expect(screen.getByRole('button', { name: /Settled one/ }).querySelector('.tag')!.className).toBe('tag tag-settled');
    expect(screen.getByRole('button', { name: /Unchecked one/ }).querySelector('.tag')!.className).toBe('tag tag-not-checked');
  });

  it('numbers the findings of an opened row, so they read as a list (D681)', () => {
    const row0 = row({ key: 'S-9', title: 'Numbered', findings: [finding({ fsd: 'One.' }), finding({ kind: 'differs', fsd: 'Two.' })] });
    render(<TruthMap data={{ ...data, chapters: [{ number: '1', title: 'Home', extra: false, rows: [row0] }] }} />);
    fireEvent.click(screen.getByRole('button', { name: /Numbered/ }));
    const list = document.querySelector('#row-S-9-detail ol.findings')!;
    expect([...list.querySelectorAll('.finding-n')].map((n) => n.textContent)).toEqual(['1', '2']);
  });

  it('keeps a list with no headings flat (D679)', () => {
    render(<TruthMap data={{ ...data, chapters: [{ number: '', title: 'Not in scope: pages the FSD leaves out', extra: true, rows: [row({ key: 'a', number: '', title: 'Media' })] }] }} />);
    expect(screen.queryAllByRole('heading', { level: 4 })).toHaveLength(0);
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
    expect(answeredWords({ by: 'Pat', on: '2026-11-18', committed: false, waiting: false })).toBe(' (Pat, 18 Nov 2026, not saved yet)');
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

describe('ruling from the page (D705, was D693\'s line for Claude)', () => {
  const waiting = { ...data, chapters: data.chapters.map((c) => ({ ...c, rows: c.rows.map((r) => ({
    ...r, findings: r.findings.map((f) => (f.waiting ? { ...f, question: 28 } : f)) })) })) };

  it('offers the answers under the waiting ruling, the FSD side first, and records the one clicked', async () => {
    const calls: unknown[][] = [];
    render(<TruthMap data={waiting} onAnswer={async (...a) => { calls.push(a); }} />);
    fireEvent.click(screen.getByRole('button', { name: /Reading list details/ }));
    const group = screen.getByRole('group', { name: 'Your answer' });
    expect(within(group).getAllByRole('button').map((b) => b.textContent))
      .toEqual(['The FSD is right: change the app', 'The app is right: change the FSD', 'In my own words']);
    expect(screen.queryByText(/stangent:rule/)).toBeNull();
    fireEvent.click(within(group).getByRole('button', { name: 'The app is right: change the FSD' }));
    await waitFor(() => expect(calls).toEqual([[[28], 'code', undefined]]));
  });

  it('asks for the sentence before recording an answer that needs one', async () => {
    const calls: unknown[][] = [];
    render(<TruthMap data={waiting} onAnswer={async (...a) => { calls.push(a); }} />);
    fireEvent.click(screen.getByRole('button', { name: /Reading list details/ }));
    fireEvent.click(screen.getByRole('button', { name: 'In my own words' }));
    const save = screen.getByRole('button', { name: 'Record answer' }) as HTMLButtonElement;
    expect(save.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText(/The rule, in your words/), { target: { value: 'At most 10 items.' } });
    fireEvent.click(save);
    await waitFor(() => expect(calls).toEqual([[[28], null, 'At most 10 items.']]));
  });

  it('says what refused an answer, in its words', async () => {
    render(<TruthMap data={waiting} onAnswer={async () => { throw new Error('the view was rebuilt since you read it'); }} />);
    fireEvent.click(screen.getByRole('button', { name: /Reading list details/ }));
    fireEvent.click(screen.getByRole('button', { name: 'The FSD is right: change the app' }));
    expect((await screen.findByRole('alert')).textContent).toContain('rebuilt');
  });

  it('gives the answers that fit the kind of question, and none when nothing waits or there is no number', async () => {
    const { answerChoices } = await import('./TruthMap');
    const say = (f: Parameters<typeof answerChoices>[0]) => answerChoices(f)?.map((a) => a.answer);
    const base = { needsWords: false, controls: [] };
    expect(say({ ...base, kind: 'not-in-app', standing: 'blank', waiting: true, question: 3 })).toEqual(['fsd', 'code', null]);
    expect(say({ ...base, kind: 'not-in-fsd', standing: 'blank', waiting: true, question: 4 })).toEqual(['keep', 'remove']);
    expect(answerChoices({ ...base, kind: 'not-in-fsd', standing: 'blank', waiting: true, question: 4 })![0].ask).toBeTruthy();
    expect(say({ ...base, kind: 'agreed', standing: 'unconfirmed', waiting: true, question: 5 })).toEqual(['yes', 'no']);
    expect(say({ ...base, kind: 'differs', standing: 'not-found', waiting: true, question: 6 })).toEqual(['drop', 'fsd', 'code', null]);
    // A keep still owing its sentence (D417) is answered with the sentence.
    expect(say({ kind: 'not-in-fsd', standing: 'blank', waiting: false, needsWords: true, controls: [], question: 8 })).toEqual(['keep']);
    expect(answerChoices({ ...base, kind: 'differs', standing: 'ruled', waiting: false, question: 7 })).toBeNull();
    expect(answerChoices({ ...base, kind: 'differs', standing: 'blank', waiting: true, question: null })).toBeNull();
  });

  it('offers Undo on an answer not saved yet, and Save when answers wait', async () => {
    const calls: unknown[][] = [];
    const drafted = { ...data, waiting: [], chapters: data.chapters.map((c) => ({ ...c, rows: c.rows.map((r) => ({
      ...r, findings: r.findings.map((f) => (f.waiting ? { ...f, waiting: false, question: 28, by: null, committed: false, ruling: 'Ruled: the app is right' } : f)) })) })) };
    render(<TruthMap data={drafted} unsaved={1} initialFilter="ruling" onAnswer={async (...a) => { calls.push(a); }} />);
    expect(screen.getByRole('link', { name: 'Review and save' }).getAttribute('href')).toBe('/save?doc=kavita-fsd');
    expect(screen.getByText(/1 answer is not saved yet/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /Reading list details/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Undo this answer' }));
    await waitFor(() => expect(calls).toEqual([[[28], 'clear']]));
  });

  it('offers to write new words again, never Undo, when the ruling under them was saved before', async () => {
    const { answerChoices } = await import('./TruthMap');
    const words = { kind: 'not-in-fsd' as const, standing: 'ruled', waiting: false, needsWords: false, controls: [], question: 9, by: 'Planter PM', committed: false };
    expect(answerChoices(words)?.map((c) => [c.answer, c.label])).toEqual([['keep', 'Write the words again']]);
    const drafted = { ...data, waiting: [], chapters: [{ ...data.chapters[0], rows: [row({ key: 'S-0018', number: '7.1', title: 'Reading lists screen',
      findings: [finding({ ...words, fsd: null, app: ['Selects a card.'], ruling: 'Ruled: kept, words written', on: '2026-11-18', words: 'Selects a card.' })] })] }] };
    render(<TruthMap data={drafted} onAnswer={async () => {}} />);
    fireEvent.click(screen.getByRole('button', { name: /Reading lists screen/ }));
    expect(screen.queryByRole('button', { name: /Undo/ })).toBeNull();
    expect(screen.getByRole('button', { name: 'Write the words again' })).toBeTruthy();
  });

  it('answers each control of a group shown as one on its own, with its own sentence', async () => {
    const { mergeFindings } = await import('./TruthMap');
    const c = (label: string) => ({ kind: 'button', label, code: null, screen: '/read', does: null });
    const f = (n: number, label: string) => finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, needsWords: true, ruling: 'Kept: words still to write',
      by: 'Pat', on: '2026-11-18', committed: true, controls: [c(label)], question: n });
    const merged = mergeFindings([f(1, 'Next'), f(2, 'Back')]);
    expect(merged.map((m) => m.parts?.map((p) => [p.question, p.controls[0].label]))).toEqual([[[1, 'Next'], [2, 'Back']]]);

    const calls: unknown[][] = [];
    const grouped = { ...data, waiting: [], chapters: [{ number: '', title: 'Not in any section', extra: true, rows: [row({
      key: 'undocumented', number: '', title: 'App behaviour the FSD doesn\'t cover', sectionStatus: 'words-needed', needsWords: true,
      findings: [f(1, 'Next'), f(2, 'Back')] })] }] };
    render(<TruthMap data={grouped} onAnswer={async (...a) => { calls.push(a); }} />);
    fireEvent.click(screen.getByRole('button', { name: /App behaviour/ }));
    const second = screen.getByRole('group', { name: 'Your answer (question 2)' });
    fireEvent.click(within(second).getByRole('button', { name: 'Write what it should do' }));
    fireEvent.change(screen.getByLabelText(/What should it do/), { target: { value: 'Goes back a page.' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(calls).toEqual([[[2], 'keep', 'Goes back a page.']]));
  });
});

describe('Open and pages left out (D694)', () => {
  it('opens the waiting row under "Ruling needed", so only what waits is shown', () => {
    render(<TruthMap data={data} />);
    fireEvent.click(screen.getByRole('button', { name: 'Open' }));
    expect(screen.getByRole('button', { name: 'Ruling needed' }).getAttribute('aria-pressed')).toBe('true');
    expect(screen.queryByRole('button', { name: /Reading lists screen/ })).toBeNull();
  });

  it('says "Out of scope" for a page the FSD leaves out, and names each unnumbered list by its own heading', () => {
    const extra = (title: string, r: Row) => ({ number: '', title, extra: true, rows: [r] });
    render(<TruthMap data={{ ...data, chapters: [
      extra('Not in any section', row({ key: 'undocumented', number: '', title: 'App behaviour the FSD doesn\'t cover' })),
      extra('Not in scope: pages the FSD leaves out', row({ key: 'not-in-scope:/x', number: '', title: 'Account', sectionStatus: 'out-of-scope' })),
    ] }} />);
    expect(screen.getByText('Out of scope')).toBeTruthy();
    expect(screen.getByRole('group', { name: 'Not in scope: pages the FSD leaves out' })).toBeTruthy();
    expect(screen.getByRole('group', { name: 'Not in any section' })).toBeTruthy();
  });
});
