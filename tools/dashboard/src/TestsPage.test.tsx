import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { caseSentence, keepArea, priorityWho, TestsView } from './TestsPage';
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

const view = (d: TestsData = data(), onAnswer = vi.fn(async () => {}), onSave = vi.fn(async () => {})) => {
  render(<TestsView data={d} project="Kavita" onAnswer={onAnswer} onSave={onSave} />);
  return { onAnswer, onSave };
};

describe('Tests page (D708)', () => {
  it('leads with the coverage table: one word per area and its priority, one figure in words', () => {
    view();
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Test coverage');
    expect(screen.getByText(/Kavita's tests, area by area\. 1 of 4 areas have a priority\./)).toBeTruthy();
    expect(screen.getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Area', 'Coverage', 'Priority']);
    const row = screen.getByRole('rowheader', { name: /Reading Lists/ }).closest('tr')!;
    expect(within(row).getByText('Low')).toBeTruthy();
    expect((within(row).getByRole('combobox', { name: 'Priority for Reading Lists' }) as HTMLSelectElement).value).toBe('critical');
    expect(within(screen.getByRole('rowheader', { name: /Home/ }).closest('tr')!).getByText('Not measured')).toBeTruthy();
    // No counts on the rows (DESIGN.md rule 3): the sentence appears only once a row is opened.
    expect(screen.queryByText(/measured ways/)).toBeNull();
  });

  it('filters by priority: Not set, Critical, Important', () => {
    view();
    fireEvent.click(screen.getByRole('button', { name: 'Not set' }));
    expect(screen.queryByRole('rowheader', { name: /Reading Lists/ })).toBeNull();
    expect(screen.getByRole('rowheader', { name: /Collections/ })).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Critical' }));
    expect(screen.getAllByRole('rowheader').map((r) => r.textContent)).toEqual(['Reading Lists']);
    fireEvent.click(screen.getByRole('button', { name: 'Important' }));
    expect(screen.getByText('No area matches this filter.')).toBeTruthy();
    expect(keepArea(area({ priority: 'not-needed' }), 'not-set')).toBe(false);
  });

  it('sets an area\'s priority by its number, and "Not set" clears it', async () => {
    const { onAnswer } = view();
    fireEvent.change(screen.getByRole('combobox', { name: 'Priority for Collections' }), { target: { value: 'important' } });
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('2', 'important'));
    fireEvent.change(screen.getByRole('combobox', { name: 'Priority for Reading Lists' }), { target: { value: '' } });
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('1', 'clear'));
  });

  it('suggests a priority with its reason while none is set, and uses it in one click (D709)', async () => {
    const { onAnswer } = view();
    const row = screen.getByRole('rowheader', { name: /Collections/ }).closest('tr')!;
    expect(within(row).getByText('Suggested: Critical. Changes saved data and decides who may do it.')).toBeTruthy();
    // Never chosen for the PM: the select stays "Not set" until they act.
    expect((within(row).getByRole('combobox') as HTMLSelectElement).value).toBe('');
    fireEvent.click(within(row).getByRole('button', { name: 'Use Critical' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('2', 'critical'));
    // Once set, the row shows no suggestion; the opened row still says what code suggested and why.
    const set = screen.getByRole('rowheader', { name: /Reading Lists/ }).closest('tr')!;
    expect(within(set).queryByText(/Suggested:/)).toBeNull();
    expect(within(set).queryByRole('button', { name: /^Use / })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /Reading Lists/ }));
    expect(screen.getByText('Code suggests Important: 6 behaviours decide who may do it.')).toBeTruthy();
    expect(screen.getByText('Changes saved data and decides who may do it.', { selector: '.behaviour .row-why' })).toBeTruthy();
  });

  it('says what refused an answer beside the control', async () => {
    view(data(), vi.fn(async () => { throw new Error('The pages you read are numbered for map 9eb6022b; today\'s is 1234abcd.'); }));
    fireEvent.change(screen.getByRole('combobox', { name: 'Priority for Collections' }), { target: { value: 'critical' } });
    expect((await screen.findByRole('alert')).textContent).toContain('numbered for map');
  });

  it('opens an area to one sentence with the counts, who set its priority, and its behaviours', async () => {
    const { onAnswer } = view();
    fireEvent.click(screen.getByRole('button', { name: /Reading Lists/ }));
    expect(screen.getByText(/A test checks 2 of the 49 measured ways.*Priority set by Planter PM on 18 Nov 2026\./)).toBeTruthy();
    // D710: no marker on each name; one line says where the names come from, and the behaviours sit under their screen.
    expect(screen.queryByText(/the code’s name/)).toBeNull();
    expect(screen.getByText(/Named from the app’s buttons and code until an AI describes them/)).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Reading list detail' })).toBeTruthy();
    expect(screen.getByText(/The FSD: “The list’s owner sees an Edit button\.”/)).toBeTruthy();
    const own = screen.getByRole('combobox', { name: 'Priority for Edit' }) as HTMLSelectElement;
    expect(own.value).toBe('');
    expect(own.options[0].textContent).toBe('Same as the area (Critical)');
    fireEvent.change(own, { target: { value: 'not-needed' } });
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('1.1', 'not-needed'));
  });

  it('folds a big area by screen, each screen opening to its behaviours (D710)', () => {
    const many = Array.from({ length: 13 }, (_, i) => behaviour({ number: `1.${i + 1}`, name: `Behaviour ${i + 1}`, screen: i < 12 ? 'Cbl manager' : 'Change email' }));
    many[12] = { ...many[12], cases: [edge({ number: '1.13 E6' })] };
    view(data({ areas: [area({ name: 'Customize', behaviours: many })] }));
    fireEvent.click(screen.getByRole('button', { name: /Customize/ }));
    const cbl = screen.getByRole('button', { name: /Cbl manager/ });
    expect(cbl.getAttribute('aria-expanded')).toBe('false');
    expect(cbl.textContent).toContain('12 behaviours');
    // A screen with an edge case waiting starts open.
    expect(screen.getByRole('button', { name: /Change email/ }).getAttribute('aria-expanded')).toBe('true');
    expect(screen.getAllByRole('combobox', { name: /Priority for Behaviour/ })).toHaveLength(1);
    fireEvent.click(cbl);
    expect(screen.getAllByRole('combobox', { name: /Priority for Behaviour/ })).toHaveLength(13);
    // Fresh check of D710: a screen with a waiting edge case, folded by hand, opens again from the notice's "Open".
    const email = screen.getByRole('button', { name: /Change email/ });
    fireEvent.click(email);
    expect(email.getAttribute('aria-expanded')).toBe('false');
    fireEvent.click(screen.getByRole('button', { name: 'Open', exact: true }));
    expect(screen.getByRole('button', { name: /Change email/ }).getAttribute('aria-expanded')).toBe('true');
  });

  it('leads to the waiting edge case and records "a real problem" with what should happen', async () => {
    const { onAnswer } = view();
    expect(screen.getByText('An edge case waits for your answer in Want To Read.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Open' }));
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
    const { onAnswer } = view();
    fireEvent.click(screen.getByRole('button', { name: /Want To Read/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Fine as it is' }));
    await waitFor(() => expect(onAnswer).toHaveBeenCalledWith('3.1 E6', 'fine', undefined));
  });

  it('says an answer in a sentence, offers a change and taking it back', async () => {
    const answered = data({
      casesWaiting: 0, unsaved: 1,
      areas: [area({ name: 'Want To Read', behaviours: [behaviour({ number: '3.1', name: 'Toggle', cases: [edge({ answer: 'gap', note: 'once', saved: false })] })] })],
    });
    const { onAnswer } = view(answered);
    fireEvent.click(screen.getByRole('button', { name: /Want To Read/ }));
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
    const { onAnswer } = view(answered);
    fireEvent.click(screen.getByRole('button', { name: /Want To Read/ }));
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
    const { onSave } = view(d);
    const row = screen.getByRole('rowheader', { name: /Collections/ }).closest('tr')!;
    expect(within(row).getByText('Not saved')).toBeTruthy();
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
