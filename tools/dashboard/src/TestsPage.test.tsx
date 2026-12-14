import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AreaView, behaviourLine, caseSentence, priorityWho } from './TestsPage';
import type { Behaviour, EdgeCase, TestArea, TestsData } from './types';

afterEach(cleanup);
Element.prototype.scrollIntoView ??= function () {};

const edge = (over: Partial<EdgeCase> = {}): EdgeCase => ({
  number: '3.1 E6', name: 'The same action twice, fast', saved: true, ofArea: false, own: false, stale: false, answer: null, note: null,
  text: 'Clicking the star several times quickly may leave the list wrong.', ...over,
});
const behaviour = (over: Partial<Behaviour> = {}): Behaviour => ({
  number: '1.1', name: 'Edit', codeName: true, screen: 'Reading list detail', spec: null, coverage: 'very-low', risks: [], risksSaid: null, priority: '',
  saved: true, cases: [], ...over,
});
const area = (over: Partial<TestArea> = {}): TestArea => ({
  number: '1', name: 'An area', coverage: 'none', said: 'No test checks any of the 3 measured ways through this code.', priority: '', saved: true,
  suggested: null, behaviours: [], ...over,
});

// Shaped like Kavita's test map: Reading Lists low, Collections very low, Want To Read with the one edge case waiting.
const data = (over: Partial<TestsData> = {}): TestsData => ({
  mapId: '9eb6022b', ranked: 1, casesWaiting: 1, unsaved: 0, user: 'Planter PM', branch: 'main',
  areas: [
    area({ number: '1', name: 'Reading Lists', coverage: 'low', priority: 'critical', by: 'Planter PM', on: '2026-11-18',
      suggested: { call: 'important', why: '6 behaviours decide who may do it.', brief: 'Decides who may do it.' },
      said: 'A test checks 2 of the 49 measured ways through this code. Tests run 9 of them without checking what they do, and 38 have no test.',
      behaviours: [
        behaviour({ number: '1.1', name: 'Edit', spec: 'The list’s owner sees an Edit button.', risks: ['access', 'data'],
          risksSaid: 'Changes saved data and decides who may do it.' }),
        behaviour({ number: '1.2', name: 'Add a series to a reading list.', codeName: false, coverage: 'low', priority: 'important', by: 'Pat', on: '2026-12-01' }),
      ] }),
    area({ number: '2', name: 'Collections', coverage: 'very-low',
      suggested: { call: 'critical', why: '2 behaviours change saved data and decide who may do it.', brief: 'Changes saved data and decides who may do it.' } }),
    area({ number: '3', name: 'Want To Read', coverage: 'very-low',
      behaviours: [behaviour({ number: '3.1', name: 'Take a series off your Want to Read list.', codeName: false, cases: [edge()] })] }),
    area({ number: '4', name: 'Home', coverage: 'not-measured', said: 'No coverage run has measured the 2 ways through this code yet.' }),
  ],
  ...over,
});

/** One area on the main page (D714, D719), as the list's "Open" shows it. */
const view = (d: TestsData = data(), name = 'Reading Lists', onAnswer = vi.fn(async () => {}),
  onSave = vi.fn(async () => ({ saved: true, summary: '', answers: 1, by: 'Planter PM', branch: 'main', commit: 'abc1234' }))) => {
  const a = d.areas.find((x) => x.name === name)!;
  render(<AreaView area={a} data={d} title={a.name} onAnswer={onAnswer} onSave={onSave} />);
  return { onAnswer, onSave };
};

// The Tests page's table of areas, its priority filter and its notice were dropped on purpose (D714, D719: the areas are
// lines in the main page's list, each opening its own view). What an area shows and how the PM answers there is kept.
describe('an area of the app (D708, D714)', () => {
  it('says a risk sentence every behaviour of a screen shares once, under the screen, and a different one where it differs (D739)', () => {
    const risk = 'Changes saved data and decides who may do it.';
    const d = data({ areas: [area({ number: '9', name: 'Series', behaviours: [
      behaviour({ number: '9.1', name: 'Rate', risksSaid: risk }), behaviour({ number: '9.2', name: 'Review', risksSaid: risk }),
    ] })] });
    view(d, 'Series');
    expect(screen.getAllByText(risk)).toHaveLength(1);
    // With the shared risk said above them, these behaviours have nothing to open: no chevron, no button (D739).
    expect(screen.queryByRole('button', { name: /Rate/ })).toBeNull();
    expect(screen.queryByRole('button', { name: /Review/ })).toBeNull();
    expect(screen.getByText('Rate')).toBeTruthy();
  });

  it('says where its tests stand in one sentence under its name, and sets its priority by its number', async () => {
    const { onAnswer } = view();
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Reading Lists');
    expect(screen.getByText(/Tests: Low\. A test checks 2 of the 49 measured ways/)).toBeTruthy();
    expect(screen.getByText('Priority set by Planter PM on 18 Nov 2026.')).toBeTruthy();
    fireEvent.change(screen.getByRole('combobox', { name: 'Priority for Reading Lists' }), { target: { value: '' } });
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('1', 'clear'));
  });

  it('suggests a priority with its reason while none is set, and uses it in one click (D709)', async () => {
    const { onAnswer } = view(data(), 'Collections');
    expect(screen.getByText('Code suggests Critical: 2 behaviours change saved data and decide who may do it.')).toBeTruthy();
    // Never chosen for the PM: the select stays "Not set" until they act.
    expect((screen.getByRole('combobox', { name: 'Priority for Collections' }) as HTMLSelectElement).value).toBe('');
    fireEvent.click(screen.getByRole('button', { name: 'Use Critical' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('2', 'critical'));
    cleanup();
    view();
    expect(screen.queryByRole('button', { name: /^Use / })).toBeNull();
    expect(screen.getByText('Code suggests Important: 6 behaviours decide who may do it.')).toBeTruthy();
  });

  it('says what refused an answer beside the control', async () => {
    view(data(), 'Collections', vi.fn(async () => { throw new Error('The pages you read are numbered for map 9eb6022b; today\'s is 1234abcd.'); }));
    fireEvent.change(screen.getByRole('combobox', { name: 'Priority for Collections' }), { target: { value: 'critical' } });
    expect((await screen.findByRole('alert')).textContent).toContain('numbered for map');
  });

  it('lists its behaviours under their screen, each opening to its FSD sentence and its own priority', async () => {
    const { onAnswer } = view();
    expect(screen.getByText(/Named from the app’s buttons and code until an AI describes them/)).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Reading list detail' })).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /^Edit/ }));
    expect(screen.getByText(/The FSD: “The list’s owner sees an Edit button\.”/)).toBeTruthy();
    expect(screen.getByText('Changes saved data and decides who may do it.')).toBeTruthy();
    const own = screen.getByRole('combobox', { name: 'Priority for Edit' }) as HTMLSelectElement;
    expect(own.options[0].textContent).toBe('Same as the area (Critical)');
    fireEvent.change(own, { target: { value: 'not-needed' } });
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('1.1', 'not-needed'));
  });

  it('opens a behaviour to its three parts, each rule marked tested or not (D713)', () => {
    const parts = { does: [{ text: 'The usual way, start to finish', code: false, mark: 'runs' as const }, { text: 'Refuses a list name already taken', code: false, mark: 'none' as const }],
      access: [{ text: 'Only the list\'s owner may edit it', code: false, mark: 'checks' as const }], handled: [{ kind: 'Empty input', by: 'The title is required' }], quiet: ['Too long text'], moreHandled: 0 };
    const b = behaviour({ number: '1.1', name: 'Edit', codeName: false, parts });
    expect(behaviourLine(b)).toBe('3 rules: 1 tested, 2 not.');
    view(data({ areas: [area({ name: 'Reading Lists', behaviours: [b] })] }));
    fireEvent.click(screen.getByRole('button', { name: /^Edit/ }));
    expect(screen.getAllByRole('heading', { level: 4 }).map((h) => h.textContent)).toEqual(['What the app does', 'Who may do it', 'What could go wrong']);
    const rules = [...document.querySelectorAll('.rule')].map((r) => r.textContent);
    expect(rules).toEqual(['The usual way, start to finishPartly tested', 'Refuses a list name already takenNot tested', 'Only the list\'s owner may edit itTested']);
    expect(screen.getByText((_, el) => el?.tagName === 'P' && el.textContent === 'Already handled by the app: empty input (The title is required).')).toBeTruthy();
    expect(screen.getByText('Judged no real risk here: too long text.')).toBeTruthy();
  });

  it('says each rule\'s tag, set by code (D715)', () => {
    const parts = { does: [{ text: 'The usual way, start to finish', code: false, mark: 'runs' as const, tag: null },
      { text: 'An empty name is refused', code: false, mark: 'none' as const, tag: 'input' as const }],
      access: [{ text: 'Only the list\'s owner may edit it', code: false, mark: 'checks' as const, tag: 'access' as const }], handled: [], quiet: [], moreHandled: 0 };
    view(data({ areas: [area({ name: 'Reading Lists', behaviours: [behaviour({ number: '1.1', name: 'Edit', codeName: false, parts })] })] }));
    fireEvent.click(screen.getByRole('button', { name: /^Edit/ }));
    expect([...document.querySelectorAll('.rule')].map((r) => r.textContent)).toEqual(
      ['The usual way, start to finishPartly tested', 'Input check: An empty name is refusedNot tested', 'Access: Only the list\'s owner may edit itTested']);
  });

  it('names a behaviour\'s risks one by one with their weight, and the PM changes one in a click (D740, D742)', async () => {
    const serious = edge({ number: '3.1 X1', name: 'A file posing as an image', own: true, answer: 'gap', text: 'It could carry harmful code.',
      weight: 'serious', weightWhy: 'Harmful code could reach every reader', weightBy: 'ai' });
    const minor = edge({ number: '3.1 X2', name: 'An image in another format', own: true, answer: 'fine', note: 'rare', text: 'A WebP image may not load.',
      weight: 'minor', weightWhy: 'Few covers are WebP.', weightBy: 'pm' });
    const b = behaviour({ number: '3.1', name: 'Choose a new cover image for the series from a file or a link.', shortName: 'Select an image',
      codeName: false, risksSaid: 'Worth testing: it saves data.', cases: [serious, minor] });
    expect(behaviourLine(b)).toBe('1 serious risk.');
    const { onAnswer } = view(data({ areas: [area({ number: '3', name: 'Series', behaviours: [b] })] }), 'Series');
    // D717: the short name on the row, the full sentence once opened; the named risks stand in for the generic line.
    fireEvent.click(screen.getByRole('button', { name: /^Select an image/ }));
    expect(screen.getByText('Choose a new cover image for the series from a file or a link.')).toBeTruthy();
    expect(screen.queryByText('Worth testing: it saves data.')).toBeNull();
    expect(screen.getByText('Serious')).toBeTruthy();
    expect(screen.getByText(/Harmful code could reach every reader\. The AI's weight; you can change it\./)).toBeTruthy();
    expect(screen.getByText(/Your weight\./)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Mark as minor' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 X1', 'gap', undefined, 'minor'));
    // Changing the answer keeps the PM's own weight.
    fireEvent.click(screen.getAllByRole('button', { name: 'Change answer' })[1]);
    fireEvent.click(screen.getAllByRole('button', { name: 'Fine as it is' })[0]);
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 X2', 'fine', undefined, 'minor'));
  });

  it('folds a big area by screen, each screen opening to its behaviours (D710)', () => {
    const many = Array.from({ length: 13 }, (_, i) => behaviour({ number: `1.${i + 1}`, name: `Behaviour ${i + 1}`, screen: i < 12 ? 'Cbl manager' : 'Change email' }));
    many[12] = { ...many[12], cases: [edge({ number: '1.13 E6' })] };
    view(data({ areas: [area({ name: 'Customize', behaviours: many })] }), 'Customize');
    const cbl = screen.getByRole('button', { name: /Cbl manager/ });
    expect(cbl.getAttribute('aria-expanded')).toBe('false');
    expect(cbl.textContent).toContain('12 behaviours');
    // A screen with an edge case waiting starts open.
    expect(screen.getByRole('button', { name: /Change email/ }).getAttribute('aria-expanded')).toBe('true');
    expect(screen.getAllByRole('combobox', { name: /Priority for Behaviour/ })).toHaveLength(1);
    fireEvent.click(cbl);
    expect(screen.getAllByRole('combobox', { name: /Priority for Behaviour/ })).toHaveLength(13);
  });

  it('opens the behaviour with an edge case waiting and records "a real problem" with what should happen', async () => {
    const { onAnswer } = view(data(), 'Want To Read');
    expect(screen.getByText(/An edge case waits for your answer\./)).toBeTruthy();
    const box = screen.getByRole('list', { name: /Edge cases for Take a series off/ });
    expect(within(box).getByText(/Clicking the star several times quickly/)).toBeTruthy();
    // Equal weight (DESIGN.md rule 8): two secondary buttons, named by what they mean.
    const real = within(box).getByRole('button', { name: 'A real problem' });
    expect(real.className).toBe(within(box).getByRole('button', { name: 'Fine as it is' }).className);
    fireEvent.click(real);
    fireEvent.change(within(box).getByLabelText('What should happen instead? (optional)'), { target: { value: 'It should toggle once.' } });
    fireEvent.click(within(box).getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'gap', 'It should toggle once.'));
  });

  it('records "fine as it is" in one click', async () => {
    const { onAnswer } = view(data(), 'Want To Read');
    fireEvent.click(screen.getByRole('button', { name: 'Fine as it is' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'fine', undefined));
  });

  it('says an answer in a sentence, offers a change and taking it back', async () => {
    const answered = data({
      casesWaiting: 0, unsaved: 1,
      areas: [area({ name: 'Want To Read', behaviours: [behaviour({ number: '3.1', name: 'Toggle', cases: [edge({ answer: 'gap', note: 'once', saved: false })] })] })],
    });
    const { onAnswer } = view(answered, 'Want To Read');
    fireEvent.click(screen.getByRole('button', { name: /^Toggle/ }));
    expect(screen.getByText((_, el) => el?.className === 'finding-ruling' && el.textContent === 'Answered: a real problem: “once”. Not saved yet.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Change answer' }));
    fireEvent.click(screen.getByRole('button', { name: 'Take the answer back' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'clear', undefined));
  });

  it('keeps the PM\'s note when they change an answer', async () => {
    const answered = data({
      casesWaiting: 0,
      areas: [area({ name: 'Want To Read', behaviours: [behaviour({ number: '3.1', name: 'Toggle', cases: [edge({ answer: 'gap', note: 'once', by: 'Pat', on: '2026-12-01' })] })] })],
    });
    const { onAnswer } = view(answered, 'Want To Read');
    fireEvent.click(screen.getByRole('button', { name: /^Toggle/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Change answer' }));
    fireEvent.click(screen.getByRole('button', { name: 'A real problem' }));
    expect((screen.getByLabelText('What should happen instead? (optional)') as HTMLTextAreaElement).value).toBe('once');
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'gap', 'once'));
  });

  it('words who answered, the whole area\'s answer and a priority not saved', () => {
    expect(caseSentence(edge({ answer: 'fine', by: 'Pat', on: '2026-12-01' }))).toEqual({ lead: 'Pat said on 1 Dec 2026: ', decision: 'fine as it is', tail: '.' });
    expect(caseSentence(edge({ answer: 'fine', ofArea: true, by: 'Pat', on: '2026-12-01' })).lead).toBe('Pat answered for the whole area on 1 Dec 2026: ');
    expect(caseSentence(edge({ answer: 'gap', note: 'It should toggle once.', saved: false })).tail).toBe(': “It should toggle once.” Not saved yet.');
    expect(priorityWho({ priority: 'critical', saved: false })).toBe('Priority not saved yet.');
    expect(priorityWho({ priority: '', saved: false })).toBe('Priority taken off. Not saved yet.');
    expect(priorityWho({ priority: '', saved: true })).toBe('');
  });

  it('marks an answer not saved, and Save commits them as the PM', async () => {
    const d = data({ unsaved: 2 });
    d.areas[1] = area({ number: '2', name: 'Collections', coverage: 'very-low', priority: 'important', saved: false });
    const { onSave } = view(d, 'Collections');
    expect(screen.getByText('Not saved')).toBeTruthy();
    const bar = screen.getByRole('region', { name: 'Not saved yet' });
    expect(bar.textContent).toContain('2 answers are not saved yet.');
    expect(bar.textContent).toContain('a commit by Planter PM on main. Nothing is pushed.');
    fireEvent.click(within(bar).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(onSave).toHaveBeenCalled());
  });

  it('keeps Save off and says how when git has no name', () => {
    view(data({ unsaved: 1, user: null }));
    const bar = screen.getByRole('region', { name: 'Not saved yet' });
    expect((within(bar).getByRole('button', { name: 'Save' }) as HTMLButtonElement).disabled).toBe(true);
    expect(bar.textContent).toContain('git config --global user.name');
  });

  it('shows no bar when everything is saved', () => {
    view(data({ unsaved: 0 }));
    expect(screen.queryByRole('region', { name: 'Not saved yet' })).toBeNull();
  });
});
