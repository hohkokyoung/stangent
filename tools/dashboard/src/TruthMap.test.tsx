import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { MainView } from './MainPage';
import { Writes, type Answer } from './TruthMap';
import type { Finding, Row, TruthMapData } from './types';

// The findings' box and answers (D681, D705), on the main page's section view (D723–D729). Tests of the old one-page list
// (its notice, one status word per row, rows opening in place, the "why" line, numbered findings, tinted row tags) were
// dropped on purpose: D724, D725, D727 and D729 replaced that page with this one.

afterEach(cleanup);
beforeEach(() => history.replaceState(null, '', '/truth-map'));
Element.prototype.scrollIntoView ??= function () {};

const finding = (over: Partial<Finding>): Finding => ({
  kind: 'agreed', standing: 'confirmed', waiting: false, needsWords: false, fsd: 'A sentence.', app: [], controls: [], ruling: 'Confirmed',
  words: null, by: null, on: null, committed: null, ...over,
});
const row = (over: Partial<Row>): Row => ({
  key: 'S-1', number: '1.1', title: 'A section', whole: false, sectionStatus: 'settled', why: '', needsRuling: false, needsWords: false,
  differsOrMissing: false, findings: [finding({})], need: 0, ...over,
});

// Shaped like Kavita's: one ruling waiting in 7.2, words owed in 7.1, a section nothing was compared with.
const data: TruthMapData = {
  doc: 'kavita-fsd', title: 'Kavita FSD', project: 'Kavita', commit: 'f4abc65', sections: 4, settled: 1, waiting: [],
  chapters: [
    {
      number: '7', title: 'Reading lists', extra: false,
      rows: [
        row({ key: 'S-0018', number: '7.1', title: 'Reading lists screen', sectionStatus: 'words-needed', needsWords: true, need: 1,
          findings: [finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, app: ['Selects a card.'], needsWords: true, ruling: 'Kept, needs words' })] }),
        row({ key: 'S-0019', number: '7.2', title: 'Reading list details', sectionStatus: 'ruling-needed', needsRuling: true, differsOrMissing: true, need: 1,
          findings: [finding({ kind: 'differs', standing: 'blank', waiting: true, fsd: 'More than 25 items.', app: ['More than 10 items.'], ruling: 'Waiting for a ruling', question: 28 })] }),
      ],
    },
    { number: '8', title: 'Browse', extra: false, rows: [row({ key: 'S-0021', number: '8.1', title: 'People', sectionStatus: 'not-checked', findings: [] }), row({ key: 'S-0022', number: '8.2', title: 'Person page' })] },
  ],
};

/** The main page opened on one section's tab, as the address says (`?section=…&tab=…`). */
function open(map: TruthMapData, section: string, tab = 'rulings', answer: Answer = async () => {}, unsaved = 0) {
  history.replaceState(null, '', `/truth-map?section=${section}&tab=${tab}`);
  return render(
    <Writes.Provider value={answer}>
      <MainView map={map} changes={unsaved ? { doc: map.doc, mapId: 'm', unsavedAnswers: unsaved, files: [], words: { own: 0, toPlace: [], toDraft: 0, sections: [] }, branch: 'main', user: 'Pat', draft: null, aiScripts: false } : null}
        tests={null} tickets={[]} />
    </Writes.Provider>,
  );
}
const only = (r: Row): TruthMapData => ({ ...data, chapters: [{ number: r.number.split('.')[0], title: 'Chapter', extra: false, rows: [r] }] });
const show = (choice: string) => {
  fireEvent.click(screen.getByRole('button', { name: /^Show/ }));
  fireEvent.click(within(screen.getByRole('group', { name: 'Show in this tab' })).getByRole('button', { name: new RegExp(`^${choice}`) }));
};

describe('a section\'s findings', () => {
  it('shows a section with nothing compared plainly', () => {
    open(data, 'S-0021', 'text');
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('8.1 People');
    expect(screen.getByText(/Not checked: no code was found to compare/)).toBeTruthy();
  });

  it('shows the FSD and the app side by side, saying so when a side has nothing (D681), its status a dot and a word (D729)', () => {
    const undocumented = finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, app: ['Shows a star.'], ruling: 'Waiting for a ruling', waiting: true });
    const agreed = finding({ kind: 'agreed', fsd: 'Shows a star.', app: [] });
    open(only(row({ key: 'S-8', number: '8.4', title: 'Stars', sectionStatus: 'ruling-needed', needsRuling: true, need: 1, findings: [undocumented, agreed] })), 'S-8');
    show('All');
    const findings = document.querySelectorAll('.finding');
    expect([...findings[0].querySelectorAll('.side')].map((s) => s.textContent)).toEqual(['The FSD saysSays nothing about this.', 'The app doesShows a star.']);
    expect(findings[0].querySelector('.ruling-strip')!.className).toBe('ruling-strip waiting');
    expect(findings[1].querySelector('.side-app')!.textContent).toBe('The app doesDoes what the FSD says.');
    expect(findings[0].querySelector('.finding-head')!.textContent).toBe("Needs your rulingThe app does it; the FSD doesn't say it.");
    expect(findings[0].querySelector('.finding-head .dot')!.className).toBe('dot dot-accent');
    expect(findings[1].querySelector('.finding-head')!.textContent).toBe('AgreedThe app does what the FSD says.');
  });

  it('says a ruling as one plain sentence in the strip under the two sides (D680)', () => {
    open(only(row({ key: 'S-3', number: '1', title: 'Home', findings: [finding({ kind: 'differs', standing: 'ruled', fsd: 'Up to 50.', ruling: 'Ruled: the app is right', rulingCode: 'code-right', by: 'Planter PM', on: '2026-11-18', committed: true })] })), 'S-3');
    expect(document.querySelector('.ruling-strip .finding-ruling')!.textContent).toBe('Planter PM ruled on 18 Nov 2026: the app is right.');
    expect(document.querySelector('.finding-head')!.textContent).toContain('Ruled: the app is right');
  });

  it('puts what waits first and narrows the tab with Show, saying how many it hides (D726, D729)', () => {
    const waiting = finding({ kind: 'differs', standing: 'blank', waiting: true, fsd: 'Waits.', ruling: 'Waiting for a ruling' });
    const done = finding({ fsd: 'Already agreed.' });
    open(only(row({ key: 'S-5', number: '3.1', title: 'Series details', sectionStatus: 'ruling-needed', needsRuling: true, need: 1, findings: [done, waiting, done] })), 'S-5');
    const panel = screen.getByRole('tabpanel');
    expect(panel.textContent).toContain('Waits.');
    expect(panel.textContent).not.toContain('Already agreed.');
    expect(screen.getByText('2 more are hidden by the filter. Choose All to see them.')).toBeTruthy();
    show('All');
    expect(panel.querySelectorAll('.finding')[0].textContent).toContain('Waits.');
    expect(panel.textContent).toContain('Already agreed.');
    expect(screen.queryByText(/hidden by the filter/)).toBeNull();
  });

  it('says so when the app changed since the comparison', () => {
    open({ ...data, codeChanged: true }, 'S-0019');
    expect(screen.getByText(/some rulings may be out of date/)).toBeTruthy();
    cleanup();
    open({ ...data, codeChanged: false }, 'S-0019');
    expect(screen.queryByText(/out of date/)).toBeNull();
  });
});

describe('controls the FSD doesn\'t mention', () => {
  const control = (label: string | null, does: string, screenAt = '/book') => ({ kind: 'button', label, code: label ? null : 'closeReader', screen: screenAt, does });
  const kept = (controls: ReturnType<typeof control>[]) =>
    finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, needsWords: true, ruling: 'Kept: words still to write', by: 'Pat', on: '2026-11-18', committed: true, controls });

  it('names the screen once and each control in one short line', () => {
    open(only(row({ key: 'S-9', number: '4.2', title: 'Book reader', sectionStatus: 'words-needed', need: 1, findings: [kept([control('Next', 'Goes to the next chapter.'), control(null, 'Closes the reader.')])] })), 'S-9');
    const panel = screen.getByRole('tabpanel');
    expect(panel.textContent).toContain('“Next” button: Goes to the next chapter.');
    expect(panel.textContent).toContain('Button with no label (closeReader): Closes the reader.');
    expect(panel.textContent!.match(/On \/book/g)).toHaveLength(1);
  });

  it('names a page inside one address once, by its title (D676)', () => {
    const onPage = (label: string, page: string, pageTitle: string) => ({ ...control(label, `${label}s.`, '/settings'), page, pageTitle });
    open(only(row({ key: 'S-7', number: '9.1', title: 'Account', sectionStatus: 'words-needed', need: 1,
      findings: [kept([onPage('Save', '#account', 'Account'), onPage('Reset', '#account', 'Account'), control('Help', 'Helps.', '/settings')])] })), 'S-7');
    const panel = screen.getByRole('tabpanel');
    expect(panel.textContent!.match(/On the page “Account” \(\/settings#account\)/g)).toHaveLength(1);
    expect(panel.textContent).toContain('On /settings');
    expect(panel.textContent).toContain('“Reset” button: Resets.');
  });

  it('lists pages the FSD leaves out as one line, each page under the heading of the app\'s own menu (D679)', () => {
    const out = (key: string, title: string, group?: string) => row({ key, number: '', title, sectionStatus: 'out-of-scope', group,
      findings: [finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, app: [`${title} things.`], ruling: 'Not in scope: nothing to answer' })] });
    const rows = [out('m1', 'Metadata Controls', 'Import'), out('media', 'Media', 'Server'), out('oidc', 'OpenID Connect', 'Server')];
    open({ ...data, chapters: [...data.chapters, { number: '', title: 'Not in scope: pages the FSD leaves out', extra: true, rows }] }, 'not-in-scope');
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Pages the FSD leaves out');
    expect(screen.getAllByRole('heading', { level: 3 }).map((h) => h.textContent)).toEqual(['Import', 'Server']);
    expect(screen.getAllByRole('heading', { level: 4 }).map((h) => h.textContent)).toEqual(['Metadata Controls', 'Media', 'OpenID Connect']);
    expect(screen.getAllByText('Out of scope').length).toBe(3);
  });
});

describe('helpers kept from the truth map page', () => {
  it('shows routes and backticked names as code and leaves odd backticks alone', async () => {
    const { Inline } = await import('./TruthMap');
    const { container } = render(<p><Inline text={'the button on /lists/:readingListId. Removes all.'} /></p>);
    expect(container.querySelector('code')?.textContent).toBe('/lists/:readingListId');
    expect(container.textContent).toBe('the button on /lists/:readingListId. Removes all.');
    cleanup();
    const named = render(<p><Inline text="a button with no label (`openFilter` in the code)" /></p>);
    expect(named.container.querySelector('code')?.textContent).toBe('openFilter');
    cleanup();
    expect(render(<p><Inline text="one ` alone" /></p>).container.textContent).toBe('one ` alone');
  });

  it('says a ruling as one plain sentence, who answered, when, and whether it is only a draft', async () => {
    const { rulingSentence, answeredWords } = await import('./TruthMap');
    const said = (f: Parameters<typeof rulingSentence>[0]) => Object.values(rulingSentence(f)).join('');
    expect(said({ ruling: 'Ruled: the app is right', by: 'Planter PM', on: '2026-11-18', committed: true, waiting: false })).toBe('Planter PM ruled on 18 Nov 2026: the app is right.');
    expect(said({ ruling: 'Confirmed', by: 'Pat', on: '2026-11-18', committed: false, waiting: false })).toBe('Pat confirmed it on 18 Nov 2026. Not saved yet.');
    expect(said({ ruling: 'Waiting for a ruling', by: null, on: null, committed: null, waiting: true })).toBe('Waiting for a ruling');
    expect(answeredWords({ by: 'Pat', on: '2026-11-18', committed: true, waiting: false })).toBe(' (Pat, 18 Nov 2026)');
    expect(answeredWords({ by: 'Pat', on: '2026-11-18', committed: false, waiting: false })).toBe(' (Pat, 18 Nov 2026, not saved yet)');
    expect(answeredWords({ by: null, on: null, committed: null, waiting: true })).toBe('');
  });

  it('shows the status and ruling once for findings that stand the same way, keeping every control', async () => {
    const { mergeFindings } = await import('./TruthMap');
    const c = (label: string, at: string) => ({ kind: 'button', label, code: null, screen: at, does: null });
    const k = (cs: ReturnType<typeof c>[]) => finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, needsWords: true, ruling: 'Kept', controls: cs });
    const merged = mergeFindings([k([c('A', '/a')]), k([c('B', '/other')]), finding({})]);
    expect(merged).toHaveLength(2);
    expect(merged[0].controls.map((x) => x.label)).toEqual(['A', 'B']);
  });
});

describe('ruling from the page (D705)', () => {
  it('offers the answers under the waiting ruling, the FSD side first, says what each changes, and records the one clicked', async () => {
    const calls: unknown[][] = [];
    open(data, 'S-0019', 'rulings', async (...a) => { calls.push(a); });
    const group = screen.getByRole('group', { name: 'Your answer' });
    expect(within(group).getAllByRole('button').map((b) => b.textContent))
      .toEqual(['The FSD is right: change the app', 'The app is right: change the FSD', 'In my own words']);
    expect(screen.getByText(/“The FSD is right” asks for the app to change/)).toBeTruthy();
    // D735: the draft line repeated what the ruling line and the save bar say, so it is gone.
    expect(screen.queryByText(/draft until you review and save/)).toBeNull();
    // D736: one question, no toggle: its answers are always shown.
    expect(screen.queryByRole('button', { name: /answers/ })).toBeNull();
    fireEvent.click(within(group).getByRole('button', { name: 'The FSD is right: change the app' }));
    await waitFor(() => expect(calls).toEqual([[[28], 'fsd', undefined]]));
  });

  // D760 (the owner): "the app is right" no longer records in one click: the FSD's sentence must change with it.
  it('opens the FSD\'s sentence to change when the app is right, and records it only once it is changed (D760)', async () => {
    const calls: unknown[][] = [];
    open(data, 'S-0019', 'rulings', async (...a) => { calls.push(a); });
    fireEvent.click(screen.getByRole('button', { name: 'The app is right: change the FSD' }));
    const field = screen.getByLabelText(/Change the FSD's sentence/) as HTMLTextAreaElement;
    const record = screen.getByRole('button', { name: 'Record answer' }) as HTMLButtonElement;
    expect([field.value, record.disabled]).toEqual(['More than 25 items.', true]);
    fireEvent.change(field, { target: { value: 'More than 10 items.' } });
    fireEvent.click(record);
    await waitFor(() => expect(calls).toEqual([[[28], 'code', 'More than 10 items.']]));
  });

  it('can leave the old words for now, and then says the FSD still has them and asks for the new sentence (D760)', async () => {
    const calls: unknown[][] = [];
    open(data, 'S-0019', 'rulings', async (...a) => { calls.push(a); });
    fireEvent.click(screen.getByRole('button', { name: 'The app is right: change the FSD' }));
    expect(screen.getByText(/an AI can draft new ones under a spending limit/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Leave the old words for now' }));
    await waitFor(() => expect(calls).toEqual([[[28], 'code', undefined]]));
    cleanup();

    const owed = finding({ kind: 'differs', standing: 'ruled', question: 58, fsd: 'Larger than 500 MB.', ruling: 'Ruled: the app is right', rulingCode: 'code-right',
      by: 'Test PM', on: '2026-12-15', committed: true, needsWords: true, oldWords: 'owed' });
    open(only(row({ key: 'S-0026', number: '9.2', title: 'Preferences', sectionStatus: 'words-needed', need: 1, findings: [owed], sentences: [{ text: 'Larger than 500 MB.', mark: 'needs-you' }] })),
      'S-0026', 'rulings', async (...a) => { calls.push(a); });
    expect(document.querySelector('.subtitle')!.textContent).toBe('A sentence to change in the FSD waits on you. Its one sentence still has the old words.');
    expect(document.querySelector('.finding-head')!.textContent).toContain('FSD still to change');
    expect(document.querySelector('.old-words')!.textContent).toBe('The FSD still has the old words.');
    expect(screen.queryByRole('button', { name: 'Change' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Write the new sentence' }));
    fireEvent.change(screen.getByLabelText(/Change the FSD's sentence/), { target: { value: 'Larger than 100 MB.' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(calls[1]).toEqual([[58], 'code', 'Larger than 100 MB.']));
  });

  it('offers to take the sentence out when the app doesn\'t do it, or to write a new one (D760)', async () => {
    const calls: unknown[][] = [];
    const gap = finding({ kind: 'not-in-app', standing: 'blank', waiting: true, question: 53, fsd: 'Two-factor sign-in.', ruling: 'Waiting for a ruling' });
    const account = (f: Finding) => only(row({ key: 'S-0025', number: '9.1', title: 'Account', findings: [f] }));
    open(account(gap), 'S-0025', 'rulings', async (...a) => { calls.push(a); });
    fireEvent.click(screen.getByRole('button', { name: 'The app is right: change the FSD' }));
    expect(screen.queryByRole('textbox')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Write a new sentence' }));
    expect((screen.getByLabelText(/Change the FSD's sentence/) as HTMLTextAreaElement).value).toBe('Two-factor sign-in.');
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    fireEvent.click(screen.getByRole('button', { name: 'The app is right: change the FSD' }));
    fireEvent.click(screen.getByRole('button', { name: 'Take it out of the FSD' }));
    await waitFor(() => expect(calls).toEqual([[[53], 'code', undefined, true]]));
    cleanup();

    // Ruled before, the old words still there: one click.
    const ruled = { ...gap, waiting: false, standing: 'ruled', ruling: 'Ruled: the app is right', rulingCode: 'code-right', by: 'Test PM', on: '2026-12-15', committed: true };
    open(account({ ...ruled, needsWords: true, oldWords: 'owed' }), 'S-0025', 'rulings', async (...a) => { calls.push(a); });
    fireEvent.click(screen.getByRole('button', { name: 'Take the sentence out of the FSD' }));
    await waitFor(() => expect(calls[1]).toEqual([[53], 'code', undefined, true]));
    cleanup();

    // Asked for, not saved: said, and it can still be left.
    open(account({ ...ruled, committed: false, oldWords: 'on-save', takeOut: true }), 'S-0025');
    expect(document.querySelector('.old-words')!.textContent).toBe('The FSD still has this sentence. Saving takes it out.');
    expect(screen.getByRole('button', { name: 'Leave the old words for now' })).toBeTruthy();
    cleanup();

    // Done: what it said, and nothing to answer.
    open(account({ ...ruled, takenOut: true, ruling: 'Ruled: the app is right, and the sentence was taken out of the FSD' }), 'S-0025');
    expect(document.querySelector('.side-fsd')!.textContent).toBe('The FSD saidTwo-factor sign-in.');
    expect(document.querySelector('.finding-head')!.textContent).toBe("Taken out of the FSDThe FSD said it; the app doesn't do it.");
    expect(within(document.querySelector('.ruling-strip') as HTMLElement).queryByRole('button')).toBeNull();
  });

  it('asks for the sentence before recording an answer that needs one', async () => {
    const calls: unknown[][] = [];
    open(data, 'S-0019', 'rulings', async (...a) => { calls.push(a); });
    fireEvent.click(screen.getByRole('button', { name: 'In my own words' }));
    const save = screen.getByRole('button', { name: 'Record answer' }) as HTMLButtonElement;
    expect(save.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText(/The rule, in your words/), { target: { value: 'At most 10 items.' } });
    fireEvent.click(save);
    await waitFor(() => expect(calls).toEqual([[[28], null, 'At most 10 items.']]));
  });

  it('says what refused an answer, in its words', async () => {
    open(data, 'S-0019', 'rulings', async () => { throw new Error('the view was rebuilt since you read it'); });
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
    expect(say({ kind: 'not-in-fsd', standing: 'blank', waiting: false, needsWords: true, controls: [], question: 8 })).toEqual(['keep']);
    expect(answerChoices({ ...base, kind: 'differs', standing: 'ruled', waiting: false, question: 7 })).toBeNull();
    expect(answerChoices({ ...base, kind: 'differs', standing: 'blank', waiting: true, question: null })).toBeNull();
  });

  it('names a keep owing its sentence "Add it to the FSD" (D727 (4), was "Write what it should do")', async () => {
    const { answerChoices } = await import('./TruthMap');
    expect(answerChoices({ kind: 'not-in-fsd', standing: 'blank', waiting: false, needsWords: true, controls: [], question: 8 })![0].label).toBe('Add it to the FSD');
    expect(answerChoices({ kind: 'not-in-fsd', standing: 'blank', waiting: true, needsWords: false, controls: [], question: 8 })!.map((c) => c.label))
      .toEqual(['Add it to the FSD', 'Take it out of the app']);
  });

  it('offers Undo on an answer not saved yet, and Save when answers wait', async () => {
    const calls: unknown[][] = [];
    const drafted = { ...data, chapters: data.chapters.map((c) => ({ ...c, rows: c.rows.map((r) => ({
      ...r, findings: r.findings.map((f) => (f.waiting ? { ...f, waiting: false, by: null, committed: false, ruling: 'Ruled: the app is right', rulingCode: 'code-right' } : f)) })) })) };
    open(drafted, 'S-0019', 'rulings', async (...a) => { calls.push(a); }, 1);
    expect(screen.getByRole('link', { name: 'Review and save' }).getAttribute('href')).toBe('/save?doc=kavita-fsd');
    expect(screen.getByText(/1 answer is not saved yet/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Undo this answer' }));
    await waitFor(() => expect(calls).toEqual([[[28], 'clear']]));
  });

  it('offers to write new words again, never Undo, when the ruling under them was saved before', async () => {
    const { answerChoices } = await import('./TruthMap');
    const words = { kind: 'not-in-fsd' as const, standing: 'ruled', waiting: false, needsWords: false, controls: [], question: 9, by: 'Planter PM', committed: false };
    expect(answerChoices(words)?.map((c) => [c.answer, c.label])).toEqual([['keep', 'Write the words again']]);
    open(only(row({ key: 'S-0018', number: '7.1', title: 'Reading lists screen',
      findings: [finding({ ...words, fsd: null, app: ['Selects a card.'], ruling: 'Ruled: kept, words written', on: '2026-11-18', words: 'Selects a card.' })] })), 'S-0018');
    expect(screen.queryByRole('button', { name: /Undo/ })).toBeNull();
    expect(screen.getByRole('button', { name: 'Write the words again' })).toBeTruthy();
  });

  it('offers "Change" on a saved ruling, giving its answers again (D727 (4))', async () => {
    const calls: unknown[][] = [];
    open(only(row({ key: 'S-3', number: '1', title: 'Home', findings: [finding({ kind: 'differs', standing: 'ruled', question: 4, fsd: 'Up to 50.', ruling: 'Ruled: the app is right', rulingCode: 'code-right', by: 'Planter PM', on: '2026-11-18', committed: true })] })), 'S-3', 'rulings', async (...a) => { calls.push(a); });
    expect(screen.queryByRole('group', { name: 'Your answer' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Change' }));
    fireEvent.click(screen.getByRole('button', { name: 'The FSD is right: change the app' }));
    await waitFor(() => expect(calls).toEqual([[[4], 'fsd', undefined]]));
  });

  it('takes a control\'s description as its sentence in one click, or opens it to edit (D737)', async () => {
    const { draftOf } = await import('./TruthMap');
    const c = (label: string, does: string | null) => ({ kind: 'button', label, code: null, screen: '/read', does });
    expect(draftOf([c('Read', 'Read button for the chapter.'), c('Incognito', 'Read in incognito')])).toBe('Read button for the chapter. Read in incognito.');
    expect(draftOf([c('Read', 'Reads.'), c('Back', null)])).toBeUndefined();
    const kept = finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, needsWords: true, ruling: 'Kept: words still to write',
      by: 'Pat', on: '2026-11-18', committed: true, controls: [c('Next', 'Goes to the next page.')], question: 3 });
    const calls: unknown[][] = [];
    open(only(row({ key: 'S-5', number: '1', title: 'Home', findings: [kept] })), 'S-5', 'rulings', async (...a) => { calls.push(a); });
    expect(screen.queryByRole('button', { name: 'Add it to the FSD' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Add this description to the FSD as it is' }));
    await waitFor(() => expect(calls).toEqual([[[3], 'keep', 'Goes to the next page.']]));
  });

  it('answers each control of a group shown as one on its own, with its own sentence', async () => {
    const { mergeFindings } = await import('./TruthMap');
    const c = (label: string) => ({ kind: 'button', label, code: null, screen: '/read', does: null });
    const f = (n: number, label: string) => finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, needsWords: true, ruling: 'Kept: words still to write',
      by: 'Pat', on: '2026-11-18', committed: true, controls: [c(label)], question: n });
    const merged = mergeFindings([f(1, 'Next'), f(2, 'Back')]);
    expect(merged.map((m) => m.parts?.map((p) => [p.question, p.controls[0].label]))).toEqual([[[1, 'Next'], [2, 'Back']]]);

    const calls: unknown[][] = [];
    const grouped = { ...data, chapters: [...data.chapters, { number: '', title: 'Not in any section', extra: true, rows: [row({
      key: 'undocumented', number: '', title: 'App behaviour the FSD doesn\'t cover', sectionStatus: 'words-needed', needsWords: true, need: 2, backlog: true,
      findings: [f(1, 'Next'), f(2, 'Back')] })] }] };
    open(grouped, 'undocumented', 'rulings', async (...a) => { calls.push(a); });
    // D736: the whole strip folds behind one toggle (several questions start hidden); D735: no note repeated per control.
    expect(screen.queryByRole('group', { name: /Your answer/ })).toBeNull();
    const toggle = screen.getByRole('button', { name: 'Show 2 answers' });
    fireEvent.click(toggle);
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(screen.getAllByRole('group', { name: /Your answer/ })).toHaveLength(2);
    expect(screen.queryByText(/Your sentence goes into the FSD/)).toBeNull();
    const second = screen.getByRole('group', { name: 'Your answer (question 2)' });
    fireEvent.click(within(second).getByRole('button', { name: 'Add it to the FSD' }));
    fireEvent.change(screen.getByLabelText(/What should it do/), { target: { value: 'Goes back a page.' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(calls).toEqual([[[2], 'keep', 'Goes back a page.']]));
  });
});
