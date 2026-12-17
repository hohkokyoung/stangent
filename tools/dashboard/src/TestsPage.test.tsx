import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AreaView, behaviourLine, caseSaid, leadOf, priorityWho, riskLine, rulesLine } from './TestsPage';
import type { Behaviour, EdgeCase, TestArea, TestsData } from './types';
import { pick, choicesOf } from './testSelect';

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
        behaviour({ number: '1.1', name: 'Edit', spec: 'The list\'s owner sees an Edit button.', risks: ['access', 'data'],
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
describe('what the code knows before an AI has worded a behaviour (D791)', () => {
  const rule = (text: string, mark: 'none' | 'checks' = 'none') => ({ text, code: false, mark });
  const bare = { access: [], handled: [], quiet: [], moreHandled: 0, moreShared: 0, worded: false };

  it('opens to the rules it has, says what it leaves out, and claims nothing about edge cases', () => {
    const b = behaviour({ number: '7.1', name: 'Delete', parts: { ...bare, does: [rule('The usual way, start to finish'), rule('Refuses the request.')], moreShared: 3, dropped: 1 } });
    view(data({ areas: [area({ name: 'Users', behaviours: [b] })] }), 'Users');
    expect(screen.getByText('2 of its 2 rules not tested.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /Delete/ }));
    expect(screen.getByText('Refuses the request.')).toBeTruthy();
    expect(screen.getByText('Not listed: 3 shared with other parts of the app; 1 edge-case answer from the AI that didn\'t hold up.')).toBeTruthy();
    expect(screen.queryByText('Edge cases')).toBeNull();
  });

  it('has no arrow when the usual way is all there is: the row says that already', () => {
    view(data({ areas: [area({ name: 'Users', behaviours: [behaviour({ name: 'Delete', parts: { ...bare, does: [rule('The usual way, start to finish')] } })] })] }), 'Users');
    expect(screen.queryByRole('button', { name: /Delete/ })).toBeNull();
    expect(screen.queryByText(/Its 1 rule/)).toBeNull();
  });

});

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

  it('says a behaviour\'s own risk on its row, plainly (D770)', () => {
    expect(riskLine("Worth testing: it saves data and checks who's allowed.")).toBe("Saves data and checks who's allowed.");
    expect(riskLine('Changes saved data.')).toBe('Changes saved data.');
  });

  it('says where its tests stand in one sentence under its name, and sets its priority by its number', async () => {
    const { onAnswer } = view();
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Reading Lists');
    expect(screen.getByText(/Tests: Low\. A test checks 2 of the 49 measured ways/)).toBeTruthy();
    expect(screen.getByText('Priority set by Planter PM on 18 Nov 2026.')).toBeTruthy();
    pick(screen.getByRole('combobox', { name: 'Priority for Reading Lists' }), '');
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('1', 'clear'));
  });

  it('suggests a priority with its reason while none is set, and uses it in one click (D709)', async () => {
    const { onAnswer } = view(data(), 'Collections');
    expect(screen.getByText('Code suggests Critical: 2 behaviours change saved data and decide who may do it.')).toBeTruthy();
    // Never chosen for the PM: the select stays "Not set" until they act.
    expect((screen.getByRole('combobox', { name: 'Priority for Collections' }) as HTMLButtonElement).value).toBe('');
    fireEvent.click(screen.getByRole('button', { name: 'Use Critical' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('2', 'critical'));
    cleanup();
    view();
    expect(screen.queryByRole('button', { name: /^Use / })).toBeNull();
    expect(screen.getByText('Code suggests Important: 6 behaviours decide who may do it.')).toBeTruthy();
  });

  it('says what refused an answer beside the control', async () => {
    view(data(), 'Collections', vi.fn(async () => { throw new Error('The pages you read are numbered for map 9eb6022b; today\'s is 1234abcd.'); }));
    pick(screen.getByRole('combobox', { name: 'Priority for Collections' }), 'critical');
    expect((await screen.findByRole('alert')).textContent).toContain('numbered for map');
  });

  it('lists its behaviours one row each, with the screen, the risk, the FSD sentence and its own priority in sight (D770)', async () => {
    const { onAnswer } = view();
    expect(screen.getByText('Names come from the app\'s buttons and code until an AI writes plain ones.')).toBeTruthy();
    expect([...document.querySelectorAll('.behaviour-name')].map((x) => x.textContent)).toEqual(['Edit On “Reading list detail”', 'Add a series to a reading list. On “Reading list detail”']);
    // Nothing folds away a single sentence.
    expect(screen.queryByRole('button', { name: /^Edit/ })).toBeNull();
    expect(screen.getByText(/The FSD: “The list's owner sees an Edit button\.”/)).toBeTruthy();
    expect([...document.querySelectorAll('.tests-head > span')].map((x) => x.textContent)).toEqual(['Behaviour', 'Tests', 'Priority']);
    expect([...document.querySelectorAll('.tests-cell')].map((x) => x.textContent)).toEqual(['Tests: Very low', 'Tests: Low']);
    expect(screen.getByText('Changes saved data and decides who may do it.')).toBeTruthy();
    const own = screen.getByRole('combobox', { name: 'Priority for Edit' });
    expect(choicesOf(own)[0]).toBe('Same as this part of the app (Critical)');
    pick(own, 'not-needed');
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('1.1', 'not-needed'));
  });

  it('opens a behaviour to its three parts, each rule marked tested or not (D713)', () => {
    const parts = { does: [{ text: 'The usual way, start to finish', code: false, mark: 'runs' as const }, { text: 'Refuses a list name already taken', code: false, mark: 'none' as const }],
      access: [{ text: 'Only the list\'s owner may edit it', code: false, mark: 'checks' as const }], handled: [{ kind: 'Empty input', by: 'The title is required' }], quiet: ['Too long text'], moreHandled: 0 };
    const b = behaviour({ number: '1.1', name: 'Edit', codeName: false, parts });
    expect(rulesLine(b)).toBe('1 of its 3 rules not tested.');
    // D771: one code can't measure isn't called untested.
    const marks = (...m: ('checks' | 'runs' | 'none' | 'handled')[]) => rulesLine(behaviour({ parts: { ...parts, does: m.map((mark) => ({ text: 'x', code: false, mark })), access: [] } }));
    expect([marks('checks', 'checks'), marks('checks'), marks('runs', 'handled'), marks('none'), rulesLine(behaviour())])
      .toEqual(['All 2 rules are tested.', 'Its 1 rule is tested.', '0 of its 2 rules tested.', 'Its 1 rule is not tested.', '']);
    view(data({ areas: [area({ name: 'Reading Lists', behaviours: [b] })] }));
    fireEvent.click(screen.getByRole('button', { name: /^Edit/ }));
    expect(screen.getAllByRole('heading', { level: 3 }).map((h) => h.textContent)).toEqual(['Edge cases', 'What the app does', 'Who may do it']);
    const rules = [...document.querySelectorAll('.rule')].map((r) => r.textContent);
    expect(rules).toEqual(['The usual way: EditPartly tested', 'Refuses a list name already takenNot tested', 'Only the list\'s owner may edit itTested']);
    expect(screen.getByText((_, el) => el?.tagName === 'P' && el.textContent === 'Checked, no problem found: empty input (The title is required); too long text.')).toBeTruthy();
  });

  it('says each rule\'s tag, set by code, but not "Access" under "Who may do it" (D715, D770)', () => {
    const parts = { does: [{ text: 'The usual way, start to finish', code: false, mark: 'runs' as const, tag: null },
      { text: 'An empty name is refused', code: false, mark: 'none' as const, tag: 'input' as const }],
      access: [{ text: 'Only the list\'s owner may edit it', code: false, mark: 'checks' as const, tag: 'access' as const }], handled: [], quiet: [], moreHandled: 0 };
    view(data({ areas: [area({ name: 'Reading Lists', behaviours: [behaviour({ number: '1.1', name: 'Edit', codeName: false, parts })] })] }));
    fireEvent.click(screen.getByRole('button', { name: /^Edit/ }));
    expect([...document.querySelectorAll('.rule')].map((r) => r.textContent)).toEqual(
      ['The usual way: EditPartly tested', 'Input check: An empty name is refusedNot tested', 'Only the list\'s owner may edit itTested']);
  });

  it('lists a behaviour\'s edge cases first, named as such, each with its state and the flag every rule has (D774)', async () => {
    const serious = edge({ number: '3.1 X1', name: 'A file posing as an image', own: true, text: 'It could carry harmful code.',
      weight: 'serious', weightWhy: 'Harmful code could reach every reader', weightBy: 'ai' });
    const fine = edge({ number: '3.1 X2', name: 'An image in another format', own: true, answer: 'not-needed', text: 'If the image is a WebP file, it may not load.',
      weight: 'minor', weightWhy: 'Few covers are WebP.', weightBy: 'ai' });
    const b = behaviour({ number: '3.1', name: 'Choose a new cover image for the series from a file or a link.', shortName: 'Select an image',
      codeName: false, risksSaid: 'Worth testing: it saves data.', cases: [serious, fine] });
    expect(behaviourLine(b)).toBe('1 edge case to decide, looks serious.');
    expect(behaviourLine({ ...b, cases: [{ ...serious, answer: 'critical' }, fine] })).toBe('1 critical edge case.');
    const { onAnswer } = view(data({ areas: [area({ number: '3', name: 'Series', behaviours: [b] })] }), 'Series');
    // D717: the short name on the row, the full sentence once opened; the named cases stand in for the generic line.
    fireEvent.click(screen.getByRole('button', { name: /^Select an image/ }));
    expect(screen.getByText('Choose a new cover image for the series from a file or a link.')).toBeTruthy();
    expect(screen.queryByText('Worth testing: it saves data.')).toBeNull();
    expect(screen.getByRole('heading', { level: 3, name: 'Edge cases' })).toBeTruthy();
    expect(screen.getByText('Found by an AI. You decide if each matters.')).toBeTruthy();
    const rows = [...screen.getByRole('list', { name: /Edge cases for/ }).children];
    expect(rows.map((x) => x.querySelector('strong')!.textContent)).toEqual(['A file posing as an image.', 'If the image is a WebP file']);
    expect(rows.map((x) => x.querySelector('.dot-word')!.textContent)).toEqual(['To decide', 'Fine as it is']);
    expect(screen.getByText('Looks serious. Harmful code could reach every reader.')).toBeTruthy();
    const flag = screen.getByRole('combobox', { name: 'Priority for the edge case: A file posing as an image' });
    expect(choicesOf(flag)).toEqual(['Not decided', 'Critical', 'Important', 'Not needed: fine as it is']);
    pick(flag, 'critical');
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 X1', 'critical'));
  });

  it('gives each rule its own priority (D773)', async () => {
    const parts = { does: [{ text: 'The usual way, start to finish', code: false, mark: 'none' as const, number: '1.1 Raaaaaaaa', priority: 'critical' as const, saved: false }],
      access: [{ text: 'Only the owner may edit it', code: false, mark: 'none' as const, number: '1.1 Rbbbbbbbb', priority: '' as const, saved: true }], handled: [], quiet: [], moreHandled: 0 };
    const { onAnswer } = view(data({ areas: [area({ name: 'Reading Lists', behaviours: [behaviour({ number: '1.1', name: 'Edit', codeName: false, parts })] })] }));
    fireEvent.click(screen.getByRole('button', { name: /^Edit/ }));
    const rule = (text: string) => screen.getByRole('combobox', { name: `Priority for the rule: ${text}` }) as HTMLButtonElement;
    expect([rule('The usual way').value, rule('Only the owner may edit it').value]).toEqual(['critical', '']);
    expect(choicesOf(rule('Only the owner may edit it'))[0]).toBe('Same as the behaviour');
    // What each flag covers, on hover: the behaviour's all its rules, a rule's only itself.
    const says = (name: string) => screen.getByRole('combobox', { name }).dataset.says;
    expect([says('Priority for Edit'), says('Priority for the rule: Only the owner may edit it')]).toEqual(['Set the priority for all its rules', 'Give it its own priority']);
    pick(rule('Only the owner may edit it'), 'important');
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('1.1 Rbbbbbbbb', 'important'));
  });

  it('finds the start of a sentence that says which case it is about, and leaves one it can\'t tell as it is (D774)', () => {
    const lead = (t: string) => leadOf(t)?.[0] ?? null;
    expect(lead("If saving the change fails, the user gets a message that the list couldn't be updated.")).toBe('If saving the change fails');
    expect(lead("When adding, if any of the series is in a library the user can't see or is above their age limit, the app answers that it doesn't exist."))
      .toBe("When adding, if any of the series is in a library the user can't see or is above their age limit");
    expect(lead('If the name, the date or the place is empty, the form is refused.')).toBe('If the name, the date or the place is empty');
    expect(lead('If signed out, the page asks for a sign-in.')).toBe('If signed out');
    expect(lead("A series already on the list isn't added a second time.")).toBe('A series already on the list');
    expect(lead('Clicking the star several times quickly sends add and remove requests that may finish in any order.')).toBeNull();
    expect(lead("Only the list's owner, or a viewer of someone who shares their profile, may load it.")).toBeNull();
    expect(lead('It may not load.')).toBeNull();
    // Nothing is lost or added: the two parts are the sentence.
    expect(leadOf('If signed out, the page asks for a sign-in.')!.join('')).toBe('If signed out, the page asks for a sign-in.');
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

  it('says on its row that an edge case waits, closed until opened (D770)', async () => {
    const { onAnswer } = view(data(), 'Want To Read');
    expect(screen.getByText(/An edge case waits on you\./)).toBeTruthy();
    expect(screen.queryByRole('list', { name: /Edge cases for/ })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /1 edge case to decide/ }));
    const box = screen.getByRole('list', { name: /Edge cases for Take a series off/ });
    expect(within(box).getByText(/Clicking the star several times quickly/)).toBeTruthy();
    // Nothing to write before it is called a real problem.
    expect(screen.queryByRole('button', { name: 'Say what should happen instead' })).toBeNull();
    pick(within(box).getByRole('combobox'), 'not-needed');
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'not-needed'));
  });

  it('takes what should happen instead on a real problem, and keeps it when the PM ranks it again (D774)', async () => {
    const show = (c: EdgeCase) => data({ casesWaiting: 0, areas: [area({ name: 'Want To Read', behaviours: [behaviour({ number: '3.1', name: 'Toggle', cases: [c] })] })] });
    const open = () => fireEvent.click(screen.getByRole('button', { name: /^Toggle/ }));
    const first = view(show(edge({ answer: 'important', saved: false })), 'Want To Read');
    open();
    fireEvent.click(screen.getByRole('button', { name: 'Say what should happen instead' }));
    fireEvent.change(screen.getByLabelText('What should happen instead? (optional)'), { target: { value: 'It should toggle once.' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(first.onAnswer).toHaveBeenCalledWith('3.1 E6', 'important', 'It should toggle once.'));
    cleanup();
    const { onAnswer } = view(show(edge({ answer: 'important', note: 'once', by: 'Pat', on: '2026-12-01' })), 'Want To Read');
    open();
    expect(screen.getByText('Not handled')).toBeTruthy();
    expect(screen.getByText('Decided by Pat on 1 Dec 2026. What should happen instead: “once”')).toBeTruthy();
    const flag = screen.getByRole('combobox', { name: /Priority for the edge case/ });
    pick(flag, 'critical');
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'critical', 'once'));
    pick(flag, '');
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'clear'));
  });

  it('words who answered, the whole area\'s answer and a priority not saved', () => {
    expect(caseSaid(edge({ answer: 'not-needed', by: 'Pat', on: '2026-12-01' }))).toBe('Decided by Pat on 1 Dec 2026.');
    expect(caseSaid(edge({ answer: 'not-needed', ofArea: true, by: 'Pat', on: '2026-12-01' }))).toBe('Decided by Pat for this whole part of the app on 1 Dec 2026.');
    expect(caseSaid(edge({ answer: 'important', note: 'It should toggle once.', saved: false }))).toBe('What should happen instead: “It should toggle once.”');
    expect(caseSaid(edge())).toBe('');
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
