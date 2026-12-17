import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { backlogSays, leftoverSays, listItems, MainView, needsYou, plainArea, sectionSays } from './MainPage';
import { inAppPath, routeFor } from './App';
import { Sidebar } from './Sidebar';
import { rulingsToPost, Writes, type TicketActions } from './TruthMap';
import type { Behaviour, Finding, LinkedTicket, Row, TestArea, TestsData, TruthMapData } from './types';
import { pick, choicesOf } from './testSelect';

afterEach(cleanup);
beforeEach(() => history.replaceState(null, '', '/truth-map'));
Element.prototype.scrollIntoView ??= function () {};

const finding = (over: Partial<Finding>): Finding => ({
  kind: 'agreed', standing: 'confirmed', waiting: false, needsWords: false, fsd: 'A sentence.', app: [], controls: [], ruling: 'Confirmed',
  words: null, by: null, on: null, committed: true, ...over,
});
const row = (over: Partial<Row>): Row => ({
  key: 'S-1', number: '1.1', title: 'A section', whole: false, sectionStatus: 'settled', why: '', needsRuling: false, needsWords: false,
  differsOrMissing: false, findings: [], need: 0, ...over,
});
const filterBox = finding({ kind: 'differs', standing: 'blank', waiting: true, committed: null, question: 28, ruling: 'Waiting for a ruling',
  fsd: 'A filter box for finding items appears once a list has more than 25 items.', app: ['The filter box appears when the list has more than 10 items.'],
  entry: 'S-0019|A filter box for finding items appears once a list has more than 25 items.', sentence: 1 });
const publicLink = finding({ kind: 'not-in-app', standing: 'ruled', ruling: 'Ruled: the app is right', rulingCode: 'code-right', by: 'Planter PM', on: '2026-11-18',
  fsd: 'The owner can share a reading list through a public link.', app: ['No public share link exists.'], entry: 'S-0019|The owner can share a reading list through a public link.', sentence: 2 });

// Shaped like Kavita's truth map: 1 Home alone in its chapter, 7 with two sections (7.2 waiting), 8.1 not checked, the backlog.
const map: TruthMapData = {
  doc: 'kavita-fsd', title: 'Kavita FSD', project: 'Kavita', commit: 'f4abc65', sections: 4, settled: 2, waiting: [], mapId: 'm1',
  chapters: [
    { number: '1', title: 'Home', extra: false, rows: [row({ key: 'S-0001', number: '1', title: 'Home', whole: true, findings: [finding({})], sentences: [{ text: 'A sentence.', mark: 'agreed' }] })] },
    { number: '7', title: 'Reading lists', extra: false, rows: [
      row({ key: 'S-0018', number: '7.1', title: 'Reading lists screen', need: 1, sectionStatus: 'words-needed',
        findings: [finding({ kind: 'not-in-fsd', standing: 'blank', needsWords: true, fsd: null, ruling: 'Kept: words still to write', rulingCode: 'keep' })] }),
      row({ key: 'S-0019', number: '7.2', title: 'Reading list details', need: 1, sectionStatus: 'ruling-needed', findings: [filterBox, publicLink],
        sentences: [{ text: 'A reading list\'s screen shows its summary.', mark: 'none' }, { text: filterBox.fsd!, mark: 'needs-you' }, { text: publicLink.fsd!, mark: 'ruled-app' }],
        blocks: [{ kind: 'sentences', sentences: ['A reading list\'s screen shows its summary.', filterBox.fsd!, publicLink.fsd!] }] }),
    ] },
    { number: '8', title: 'Browse', extra: false, rows: [row({ key: 'S-0020', number: '8.1', title: 'People', sectionStatus: 'not-checked' }), row({ key: 'S-0021', number: '8.2', title: 'Person page', findings: [finding({})] })] },
    { number: '', title: 'Not in any section', extra: true, rows: [row({ key: 'undocumented', number: '', title: 'App behaviour the FSD doesn\'t cover', need: 55, backlog: true,
      findings: [finding({ kind: 'not-in-fsd', standing: 'blank', needsWords: true, fsd: null, app: ['Removes an OIDC link.'], ruling: 'Kept: words still to write' })] })] },
  ],
};
const behaviour = (over: Partial<Behaviour>): Behaviour => ({
  number: '5.1', name: 'Open a reading list', codeName: false, screen: 'Reading list detail', spec: null, coverage: 'low', risks: [], risksSaid: null,
  priority: '', saved: true, cases: [], ...over,
});
const area = (over: Partial<TestArea>): TestArea => ({ number: '5', name: 'Reading Lists', coverage: 'low', said: 'A test checks 2 of 49.', priority: '', saved: true, suggested: null, behaviours: [], ...over });
const tests: TestsData = {
  mapId: 't1', ranked: 0, casesWaiting: 1, unsaved: 0, user: 'Pat', branch: 'main',
  // D757: as the server sends it, one for each section with a linked behaviour.
  sections: [{ doc: 'kavita-fsd', section: 'S-0019', number: 'kavita-fsd S-0019', priority: '', saved: true, coverage: 'low', said: 'A test checks 2 of 49.', suggested: null }],
  areas: [
    area({ behaviours: [behaviour({ sections: [{ doc: 'kavita-fsd', section: 'S-0019', sentence: publicLink.fsd! }] })] }),
    area({ number: '6', name: 'want-to-read', coverage: 'very-low', behaviours: [behaviour({ number: '6.1', cases: [{ number: '6.1 E6', name: 'Twice', text: 'Twice fast.', answer: null, note: null, own: false, stale: false, saved: true }] })] }),
    area({ number: '7', name: 'Kavita.Services', coverage: 'none' }),
  ],
};
const ticket = (over: Partial<LinkedTicket>): LinkedTicket => ({
  key: 'KAVR-10', title: 'Reading list filter box shows up at 10 items', url: 'https://acme.atlassian.net/browse/KAVR-10', pulled: '2026-12-12T09:00:00Z',
  entries: [{ entry: filterBox.entry!, how: 'proof' }], question: { at: '2026-12-10T09:00:00Z', by: 'Dev' },
  comment: { author: 'Pat Reporter', created: '2026-12-12T09:00:00Z', text: 'Our lists are usually 12 to 20 items. 25 would suit us better.' },
  waiting: true, posted: [], ...over,
});

function page(at = '/truth-map', over: { tickets?: LinkedTicket[]; m?: TruthMapData; t?: TestsData; actions?: TicketActions; place?: boolean } = {}) {
  history.replaceState(null, '', at);
  return render(
    <Writes.Provider value={async () => {}}>
      <MainView map={over.m ?? map} changes={null} tests={over.t ?? tests} tickets={over.tickets ?? []} actions={over.actions} onPlace={over.place ? async () => {} : undefined} onRuleOn={over.place ? async () => {} : undefined} />
    </Writes.Provider>,
  );
}
const pane = () => screen.getByRole('navigation', { name: 'Contents' });
/** The list's filter (D778): opened, its choices with their counts; closed again unless one is picked. */
const filterButton = () => within(pane()).getByRole('combobox', { name: 'Show in the list' });
const choices = () => within(within(pane()).getByRole('listbox', { name: 'Show in the list' })).getAllByRole('option');
const filterSays = () => { fireEvent.click(filterButton()); const says = choices().map((c) => c.textContent); fireEvent.click(filterButton()); return says; };
const narrow = (label: string) => { fireEvent.click(filterButton()); fireEvent.click(choices().find((c) => c.textContent!.startsWith(label))!); };
const lines = () => [...pane().querySelectorAll('.pane-item')].map((b) => b.textContent);

describe('the list on the left (D725, D727)', () => {
  it('lists only the FSD by chapter with a plain count of what waits, nothing on one the review said nothing about (D766), the backlog in grey; the app\'s areas never (D734)', () => {
    // No edge case waits in the parts no sentence links to: the backlog shows its grey count.
    const quiet = { ...tests, areas: tests.areas.map((a) => ({ ...a, behaviours: a.behaviours.map((b) => ({ ...b, cases: [] })) })) };
    page('/truth-map', { t: quiet });
    expect(lines()).toEqual(['1 Home', '7.1 Reading lists screen1', '7.2 Reading list details1', '8.1 People', '8.2 Person page', 'What the app does that no section says55']);
    // A chapter with one section has no header of its own.
    expect([...pane().querySelectorAll('.pane-chapter')].map((c) => c.textContent)).toEqual(['7 Reading lists', '8 Browse']);
    // D765: one list, no heading over any part of it. D797: a number counts things waiting, so "All" has none.
    expect(within(pane()).queryAllByRole('heading')).toEqual([]);
    expect(filterSays()[0]).toBe('All');
    expect(pane().querySelector('.pane-count.backlog')!.textContent).toBe('55');
    expect(within(pane()).queryByText(/The app/)).toBeNull();
    expect(within(pane()).queryByRole('button', { name: /Show the app/ })).toBeNull();
    cleanup();
    // An edge case waiting in a part no sentence links to (Want to read) is the backlog's, counted as waiting on the PM.
    page();
    expect(lines().at(-1)).toBe('What the app does that no section says1');
    expect(pane().querySelector('.pane-count.backlog')).toBeNull();
  });

  it('counts the same things in the filter and the sidebar: what waits, an edge case included (D727 (1), D734, D797)', () => {
    const items = listItems(map, tests);
    expect(items.filter(needsYou).map((i) => i.label)).toEqual(['7.1 Reading lists screen', '7.2 Reading list details', 'What the app does that no section says']);
    page();
    expect(filterSays()[1]).toBe('Needs you3');
    render(<Sidebar project="Kavita" current="Truth map" need={3} />);
    expect(screen.getByRole('link', { name: /Truth map/ }).textContent).toBe('Truth map3');
    expect(screen.getAllByRole('link').map((l) => l.textContent)).toEqual(['Truth map3', 'FSD', 'Settings']);
    expect(screen.getByRole('link', { name: 'FSD' }).getAttribute('href')).toBe('/fsd');
  });

  it('"Needs you" shows only what waits, and Next follows the filter (D727 (7))', () => {
    page('/truth-map?section=S-0018&tab=rulings');
    narrow('Needs you');
    expect(lines()).toEqual(['7.1 Reading lists screen1', '7.2 Reading list details1', 'What the app does that no section says1']);
    fireEvent.click(screen.getByRole('button', { name: 'Next that needs you: 7.2 Reading list details' }));
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('7.2 Reading list details');
    expect(location.search).toContain('section=S-0019');
    narrow('Nothing found');
    expect(lines()).toEqual(['8.1 People']);
  });

  it('narrows the list to one kind of work, counts only that, and opens it where it is done (D778)', () => {
    const words = (n: number) => finding({ kind: 'not-in-fsd', standing: 'blank', needsWords: true, question: n, ruling: 'Kept: words still to write', rulingCode: 'keep', by: 'Pat', on: '2026-11-18' });
    const asked = finding({ waiting: true, ruling: 'Waiting for a ruling' });
    const m: TruthMapData = { ...map, chapters: [{ number: '3', title: 'Series', extra: false, rows: [
      row({ key: 'S-1', number: '3.1', title: 'Details', need: 3, findings: [asked, words(1), words(2)] }),
      row({ key: 'S-2', number: '3.2', title: 'Volumes', need: 1, findings: [words(3)] }),
      row({ key: 'S-3', number: '3.3', title: 'Settled', need: 0, findings: [] })] }] };
    const t: TestsData = { ...tests, areas: [area({ number: '9', name: 'Series', behaviours: [behaviour({ id: 'x', number: '9.1', cases: tests.areas.flatMap((a) => a.behaviours).flatMap((b) => b.cases).filter((c) => c.answer === null).slice(0, 1), sections: [{ doc: 'kavita-fsd', section: 'S-3' }] as Behaviour['sections'] })] })] };
    page('/truth-map?section=S-1&tab=rulings', { m, t });
    expect(filterSays()).toEqual(['All', 'Needs you5', 'Rulings to give1', 'Sentences to write3', 'Edge cases1', 'Nothing found']);
    expect(lines()).toEqual(['3.1 Details3', '3.2 Volumes1', '3.3 Settled1']);
    narrow('Sentences to write');
    expect(lines()).toEqual(['3.1 Details2', '3.2 Volumes1']);
    expect(filterButton().textContent).toBe('Show Sentences');
    expect(screen.getByRole('button', { name: 'Next with a sentence to write: 3.2 Volumes' })).toBeTruthy();
    // The place open has none of it: the first that has, on the tab where it is answered.
    narrow('Edge cases');
    expect(lines()).toEqual(['3.3 Settled1']);
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('3.3 Settled');
    expect(location.search).toContain('section=S-3&tab=tests');
  });

  it('goes on from where the PM is when the place open has just left the filtered list (D778)', () => {
    const at = (need: number): TruthMapData => ({ ...map, chapters: [{ number: '3', title: 'Series', extra: false, rows: ['1', '2', '3'].map((n) => {
      const left = n === '2' ? need : 1;
      return row({ key: `S-${n}`, number: `3.${n}`, title: `Part ${n}`, need: left, findings: left ? [finding({ waiting: true, ruling: 'Waiting for a ruling' })] : [] });
    }) }] });
    history.replaceState(null, '', '/truth-map?section=S-2&tab=rulings');
    const view = (m: TruthMapData) => <MainView map={m} changes={null} tests={{ ...tests, areas: [] }} tickets={[]} />;
    const { rerender } = render(view(at(1)));
    narrow('Rulings to give');
    rerender(view(at(0)));
    expect(lines()).toEqual(['3.1 Part 11', '3.3 Part 31']);
    expect(screen.getByRole('button', { name: 'Next with a ruling to give: 3.3 Part 3' })).toBeTruthy();
  });

  it('finds a section by its words, a part of the app by its name (on the section whose Tests tab lists it), and a ticket by its key', () => {
    page('/truth-map', { tickets: [ticket({})] });
    const find = screen.getByRole('searchbox', { name: /Find/ });
    fireEvent.change(find, { target: { value: 'public link' } });
    expect(lines()).toEqual(['7.2 Reading list details1']);
    fireEvent.change(find, { target: { value: 'KAVR-10' } });
    expect(lines()).toEqual(['7.2 Reading list details1']);
    fireEvent.change(find, { target: { value: 'want' } });
    expect(lines()).toEqual(['What the app does that no section says1']);
  });

  it('names an area in plain words by code (D727 (3))', () => {
    expect(plainArea('series-detail')).toBe('Series detail');
    expect(plainArea('Kavita.Services')).toBe('Services');
    expect(plainArea('Kavita.Services › ReadingLists')).toBe('Services: reading lists');
    expect(plainArea('Want To Read')).toBe('Want To Read');
    // D734: a one-word code name reads with a capital, as the others do.
    expect(plainArea('browse')).toBe('Browse');
  });

  it('opens on the first place that needs the PM, and old addresses land on the main page; /fsd is the whole FSD (D733)', () => {
    page();
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('7.1 Reading lists screen');
    expect(['/', '/home', '/tests', '/truth-map'].map(routeFor)).toEqual(['main', 'main', 'main', 'main']);
    expect(routeFor('/fsd')).toBe('fsd');
    expect(routeFor('/save')).toBe('save');
    expect(routeFor('/settings')).toBe('settings');
  });
});

describe('moving between pages without a reload (D747)', () => {
  const here = new URL('http://127.0.0.1:5199/fsd?doc=kavita-fsd');
  const plain = { button: 0, metaKey: false, ctrlKey: false, shiftKey: false, altKey: false };
  const link = (href: string, attrs: Record<string, string> = {}) => {
    const a = document.createElement('a');
    a.setAttribute('href', href);
    for (const [k, v] of Object.entries(attrs)) a.setAttribute(k, v);
    return a;
  };

  it('keeps the dashboard\'s own pages in place: the sidebar, Save and Settings', () => {
    expect(inAppPath(link('/truth-map'), plain, here)).toBe('/truth-map');
    expect(inAppPath(link('/save?doc=kavita-fsd'), plain, here)).toBe('/save?doc=kavita-fsd');
    expect(inAppPath(link('/settings'), plain, here)).toBe('/settings');
  });

  it('leaves the browser to follow a new tab, another site, a download, the API, and a jump within the FSD', () => {
    expect(inAppPath(link('/truth-map'), { ...plain, metaKey: true }, here)).toBeNull();
    expect(inAppPath(link('/truth-map'), { ...plain, button: 1 }, here)).toBeNull();
    expect(inAppPath(link('/truth-map', { target: '_blank' }), plain, here)).toBeNull();
    expect(inAppPath(link('https://youtrack.example/issue/KAV-1'), plain, here)).toBeNull();
    expect(inAppPath(link('/api/fsd/kavita-fsd', { download: '' }), plain, here)).toBeNull();
    expect(inAppPath(link('/api/docs'), plain, here)).toBeNull();
    expect(inAppPath(link('#s2'), plain, here)).toBeNull();
  });
});

describe('a picked section (D724–D726)', () => {
  it('says what waits in one sentence, with text tabs and a count only for what waits', () => {
    page('/truth-map?section=S-0019&tab=rulings');
    expect(screen.getByText('A ruling waits on you. Of the three sentences, one is settled and one has no finding.')).toBeTruthy();
    expect(screen.getAllByRole('tab').map((t) => t.textContent)).toEqual(['The text', 'Rulings1 waiting', 'Tests', 'Tickets']);
    expect(screen.getByRole('tab', { name: /Rulings/ }).getAttribute('aria-selected')).toBe('true');
    // D733: printing is the FSD page's Save as PDF, not a link on every section.
    expect(screen.queryByRole('button', { name: 'Print the FSD' })).toBeNull();
  });

  it('lists what the FSD doesn\'t mention open, one row and the same two answers each, however it was found (D764)', async () => {
    // Shaped like Kavita's 3.1: two kept findings, each only controls, and one thing only Stangent's reading of the code found.
    const kept = (question: number, label: string) => finding({ kind: 'not-in-fsd', standing: 'blank', needsWords: true, fsd: null, question, ruling: 'Kept: words still to write', flows: label === 'All' ? ['b'] : [],
      rulingCode: 'keep', by: 'Planter PM', on: '2026-11-18', controls: [{ kind: 'button', label, code: null, screen: '/series', does: `${label} does it.`, page: null, pageTitle: null }] });
    const m: TruthMapData = { ...map, chapters: [{ number: '3', title: 'Series', extra: false, rows: [row({ key: 'S-0007', number: '3.1', title: 'Series details', need: 2,
      sectionStatus: 'words-needed', findings: [finding({}), kept(68, 'Scrobbling'), kept(69, 'All')], sentences: [{ text: 'A sentence.', mark: 'none' }] })] }] };
    const own = (id: string, over: Partial<Behaviour> = {}) => behaviour({ id, number: `9.${id}`, name: `Do ${id}`, group: 'series', grouped: true, ...over });
    // "Do b" is the "All" button, found twice: listed once. A page opening with no name of its own yet says so.
    const t: TestsData = { ...tests, areas: [area({ number: '9', name: 'Series', behaviours: [own('a'), own('b'), own('open', { screen: 'Opening a page', name: '/series/:seriesId' })] })],
      groups: [{ id: 'series', title: '3.1 Series details', doc: 'kavita-fsd', section: 'S-0007', screen: null, menu: null, part: false }] };
    const onRuleOn = vi.fn(async () => {}), answers: unknown[][] = [];
    history.replaceState(null, '', '/truth-map?section=S-0007&tab=rulings');
    render(<Writes.Provider value={async (...a) => { answers.push(a); }}><MainView map={m} changes={null} tests={t} tickets={[]} onPlace={async () => {}} onRuleOn={onRuleOn} /></Writes.Provider>);
    expect(screen.getByRole('tab', { name: /Rulings/ }).textContent).toBe('Rulings2 waiting');
    // D790: opens on what needs the PM, the list's rows narrowed as the boxes are.
    expect(screen.getByText(/hidden by the filter/).textContent).toContain('3 more are');
    // D785: the menu counts things, as the tab's number does, not boxes; All comes first, as in the list's own menu.
    fireEvent.click(screen.getByRole('combobox', { name: 'Show in this tab' }));
    const menu = screen.getByRole('listbox', { name: 'Show in this tab' });
    const choices = within(menu).getAllByRole('option').map((x) => [x.firstChild!.textContent, x.querySelector('.menu-count')!.textContent]);
    expect(choices.slice(0, 2)).toEqual([['All', '5'], ['Needs you', '2']]);
    const panel = screen.getByRole('tabpanel'), filter = screen.getByRole('combobox', { name: 'Show in this tab' });
    // D790: each choice shows as many things as its number says, and those but All add up to All.
    for (const [label, n] of choices) {
      pick(filter, label!);
      expect([label, panel.querySelectorAll('.compare, .gap-row').length]).toEqual([label, Number(n)]);
    }
    expect(choices.slice(1).reduce((sum, [, n]) => sum + Number(n), 0)).toBe(5);
    pick(filter, 'All');
    expect([...panel.querySelectorAll('.gap-what')].map((x) => x.textContent)).toEqual(['Scrobbling: Scrobbling does it.', 'All: All does it.', 'Do a', 'Opening this page']);   // D767: no tag on an open one
    expect([...panel.querySelectorAll('.gaps-head > p')].map((x) => x.textContent!.trim())).toEqual(['The app does these; the FSD doesn\'t mention them', 'The first 2 wait on you. Answer the others if you want to.']);
    expect(within(panel).queryByRole('button', { name: /Show|Hide|more thing/ })).toBeNull();
    const rows = within(panel).getAllByRole('group', { name: /^Your answer on/ });
    expect(rows.map((g) => [g.getAttribute('aria-label'), ...within(g).getAllByRole('button').map((x) => x.getAttribute('aria-label'))])).toEqual(
      ['Scrobbling', 'All', 'Do a', 'Opening this page'].map((n) => [`Your answer on ${n}`, 'Add it to the FSD', 'Take it out of the app']));
    expect(rows.map((g) => g.textContent)).toEqual(['', '', '', '']);   // D769: the icon says it, not the same words on every row
    // D737: what the review says it does is the sentence to start from.
    fireEvent.click(within(rows[0]).getByRole('button', { name: 'Add it to the FSD' }));
    expect((screen.getByLabelText(/What should it do/) as HTMLTextAreaElement).value).toBe('Scrobbling does it.');
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(answers).toEqual([[[68], 'keep', 'Scrobbling does it.', undefined, 'S-0007']]));
    // One the PM kept and never worded can go out of the app instead.
    fireEvent.click(within(rows[1]).getByRole('button', { name: 'Take it out of the app' }));
    await waitFor(() => expect(answers[1]).toEqual([[69], 'remove', undefined]));
    fireEvent.click(within(rows[2]).getByRole('button', { name: 'Take it out of the app' }));
    await waitFor(() => expect(onRuleOn).toHaveBeenCalledWith('flow:a', 'remove'));
  });

  it('asks for the section of a sentence that has none, where the thing is listed, with the words and the page\'s section filled in (D781)', async () => {
    const homeless = (question: number, over: Partial<Finding>) => finding({ kind: 'not-in-fsd', standing: 'ruled', needsWords: true, needsPlace: true, fsd: null, question, app: [`Thing ${question}.`], by: 'Test PM', on: '2026-12-15', committed: true, ...over });
    const m: TruthMapData = { ...map, chapters: [{ number: '8', title: 'Browse', extra: false, rows: [row({ key: 'S-0020', number: '8', title: 'Browse', need: 2, findings: [
      homeless(167, { rulingCode: 'keep', ruling: 'Ruled: kept, words written', words: 'It lists each genre.' }), homeless(67, { rulingCode: 'restated', ruling: 'Ruled: new words', words: 'The feed has every page.' })] })] }] };
    const answers: unknown[][] = [];
    history.replaceState(null, '', '/truth-map?section=S-0020&tab=rulings');
    render(<Writes.Provider value={async (...a) => { answers.push(a); }}><MainView map={m} changes={null} tests={{ ...tests, areas: [] }} tickets={[]} onPlace={async () => {}} onRuleOn={async () => {}} /></Writes.Provider>);
    const panel = screen.getByRole('tabpanel');
    expect(panel.textContent).toContain('Test PM ruled on 15 Dec 2026: kept, words written.Not in the FSD yet: pick its section.');
    expect(panel.textContent!.match(/It lists each genre\./g)).toHaveLength(1);
    const record = async (name: string) => {
      fireEvent.click(within(screen.getByRole('group', { name: `Your answer on ${name}` })).getByRole('button', { name: 'Add it to the FSD' }));
      expect((screen.getByLabelText('At the end of') as HTMLButtonElement).value).toBe('S-0020');
      const n = answers.length;
      fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
      await waitFor(() => expect(answers.length).toBe(n + 1));
      await waitFor(() => expect(screen.queryByLabelText('At the end of')).toBeNull());
    };
    await record('Thing 167');
    await record('Thing 67');
    // The rule in the PM's own words stays that: "keep" would say the app already does it.
    expect(answers).toEqual([[[167], 'keep', 'It lists each genre.', undefined, 'S-0020'], [[67], 'restated', 'The feed has every page.', undefined, 'S-0020']]);
  });

  it('says only its title over the rows, each with its two icons, and no line the page has said already (D777)', async () => {
    const m: TruthMapData = { ...map, chapters: [{ number: '1', title: 'Home', extra: false, rows: [row({ key: 'S-0001', number: '1', title: 'Home', need: 0, findings: [], sentences: [{ text: 'A sentence.', mark: 'none' }] })] }] };
    const t: TestsData = { ...tests, areas: [area({ number: '9', name: 'Home', behaviours: [behaviour({ id: 'deck', number: '9.1', name: 'On Deck', group: 'home', grouped: true })] })],
      groups: [{ id: 'home', title: '1 Home', doc: 'kavita-fsd', section: 'S-0001', screen: null, menu: null, part: false }] };
    const onRuleOn = vi.fn(async () => {});
    history.replaceState(null, '', '/truth-map?section=S-0001&tab=rulings');
    render(<Writes.Provider value={async () => {}}><MainView map={m} changes={null} tests={t} tickets={[]} onPlace={async () => {}} onRuleOn={onRuleOn} /></Writes.Provider>);
    const panel = screen.getByRole('tabpanel');
    expect([...panel.querySelector('.gaps-head')!.children].map((x) => x.textContent)).toEqual(['The app does this; the FSD doesn\'t mention it']);
    expect(screen.getByRole('article').textContent!.match(/Nothing waits on you here/g)).toHaveLength(1);
    const buttons = within(within(panel).getByRole('group', { name: 'Your answer on On Deck' })).getAllByRole('button');
    expect(buttons.map((x) => [x.textContent, x.getAttribute('aria-label')])).toEqual([['', 'Add it to the FSD'], ['', 'Take it out of the app']]);
    fireEvent.click(buttons[1]);
    await waitFor(() => expect(onRuleOn).toHaveBeenCalledWith('flow:deck', 'remove'));
  });

  it('asks which section a sentence goes in where the page is about none, and says where it will go (D767)', async () => {
    const answers: unknown[][] = [];
    const gap = (over: Partial<Finding>) => finding({ kind: 'not-in-fsd', standing: 'blank', fsd: null, app: ['Include unknown age ratings.'], question: 7, ...over });
    const at = (f: Finding): TruthMapData => ({ ...map, chapters: map.chapters.map((c) => (c.extra ? { ...c, rows: c.rows.map((r) => ({ ...r, findings: [f] })) } : c)) });
    const show = (f: Finding) => { history.replaceState(null, '', '/truth-map?section=undocumented&tab=rulings');
      render(<Writes.Provider value={async (...a) => { answers.push(a); }}><MainView map={at(f)} changes={null} tests={tests} tickets={[]} onPlace={async () => {}} onRuleOn={async () => {}} /></Writes.Provider>); };
    show(gap({ needsWords: true, ruling: 'Kept: words still to write' }));
    fireEvent.click(screen.getByRole('button', { name: 'Add it to the FSD' }));
    fireEvent.change(screen.getByLabelText(/What should it do/), { target: { value: 'The filter has Include Unknowns.' } });
    const record = screen.getByRole('button', { name: 'Record answer' }) as HTMLButtonElement;
    expect(record.disabled).toBe(true);
    pick(screen.getByLabelText('At the end of'), 'S-0018');
    fireEvent.click(record);
    await waitFor(() => expect(answers).toEqual([[[7], 'keep', 'The filter has Include Unknowns.', undefined, 'S-0018']]));
    cleanup();
    show(gap({ standing: 'ruled', ruling: 'Ruled: keep it', rulingCode: 'keep', committed: false, words: 'The filter has Include Unknowns.', goesIn: 'S-0018' }));
    expect(screen.getByText(/The new words/).parentElement!.textContent).toBe('The new words: “The filter has Include Unknowns.” At the end of 7.1 Reading lists screen.');
  });

  it('keeps a thing\'s own name once the PM answers it, never the code\'s note (D764)', () => {
    const own = finding({ kind: 'not-in-fsd', standing: 'ruled', fsd: null, app: ['The FSD doesn\'t say what “runTask” does.'], ruling: 'Ruled: take it out of the app', rulingCode: 'remove', committed: false, question: 9, own: true, flows: ['run'] });
    const m: TruthMapData = { ...map, chapters: [{ number: '3', title: 'Series', extra: false, rows: [row({ key: 'S-0007', number: '3.1', title: 'Series details', findings: [own] })] }] };
    const t: TestsData = { ...tests, areas: [area({ number: '9', name: 'Series', behaviours: [behaviour({ id: 'run', number: '9.1', name: 'Run task' })] })] };
    page('/truth-map?section=S-0007&tab=rulings', { m, t });
    expect(document.querySelector('.gap-what')!.textContent).toBe('Run taskAnswered: take it out of the app. Not saved yet.');
    expect(screen.getByRole('button', { name: 'Undo this answer' })).toBeTruthy();
    expect(document.querySelector('.gaps-head')!.textContent).toBe('The app does this; the FSD doesn\'t mention it');
  });

  it('reads the section\'s own text clean, in the FSD\'s order, as the FSD page lays it out: no dot, no word, no filter (D733)', () => {
    page('/truth-map?section=S-0019&tab=text');
    const panel = screen.getByRole('tabpanel');
    expect([...panel.querySelectorAll('li')].map((s) => s.textContent)).toEqual([
      'A reading list\'s screen shows its summary.',
      'A filter box for finding items appears once a list has more than 25 items.',
      'The owner can share a reading list through a public link.',
    ]);
    expect(panel.querySelector('.dot')).toBeNull();
    expect(panel.textContent).not.toMatch(/Needs your ruling|Ruled|No finding/);
    expect(within(document.querySelector<HTMLElement>('.tab-bar')!).queryByRole('combobox')).toBeNull();
    cleanup();
    // A server older than D733 sends no layout: the sentences still show, one bullet each, never an empty tab.
    const old = { ...map, chapters: map.chapters.map((c) => ({ ...c, rows: c.rows.map((r) => ({ ...r, blocks: undefined })) })) };
    page('/truth-map?section=S-0019&tab=text', { m: old });
    expect(screen.getByRole('tabpanel').querySelectorAll('li')).toHaveLength(3);
  });

  it('counts the backlog by what is in it, then what still waits for a sentence', () => {
    const kept = (needsWords: boolean) => finding({ kind: 'not-in-fsd', standing: needsWords ? 'blank' : 'ruled', needsWords, fsd: null, ruling: 'Kept' });
    expect(backlogSays([row({ findings: [kept(true), kept(true), kept(false)] })])).toBe('Three things the app does that no section of the FSD says. Two were kept and wait for a sentence in the FSD.');
    expect(backlogSays([row({ findings: [kept(false)] })])).toBe('One thing the app does that no section of the FSD says.');
  });

  it('words the line under the title', () => {
    expect(sectionSays([row({ sectionStatus: 'not-checked' })], 0)).toBe('The review said nothing about this section, so it may or may not match the app.');
    expect(sectionSays([map.chapters[1].rows[0]], 0)).toBe('One thing the FSD doesn\'t say yet waits on you.');
    expect(sectionSays([map.chapters[0].rows[0]], 0)).toBe('Nothing waits on you here. Its one sentence is settled.');
    // Edge cases do wait: the next sentence says so.
    expect(sectionSays([map.chapters[0].rows[0]], 0, 3)).toBe('No ruling waits on you here. Its one sentence is settled.');
  });

  it('shows the behaviours its sentences link to, with the coverage word and its own priority (D754, D757)', () => {
    page('/truth-map?section=S-0019&tab=tests');
    const panel = screen.getByRole('tabpanel');
    expect(panel.textContent).toContain('Tests: Low. A test checks 2 of 49.');
    // D738: they show at once, in the tab, with no row above them (the section's title says where we are). D757: the
    // priority is the section's, not its part of the app's.
    expect(within(panel).queryByRole('button', { name: 'Open' })).toBeNull();
    expect(within(panel).queryByRole('button', { name: /Reading Lists/ })).toBeNull();
    expect(panel.textContent).not.toContain('Covers:');
    expect(within(panel).getByRole('combobox', { name: 'Priority for 7.2 Reading list details' })).toBeTruthy();
    expect(within(panel).queryByRole('combobox', { name: 'Priority for Reading Lists' })).toBeNull();
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('7.2 Reading list details');
    cleanup();
    // An old link to the area's page opens the section that lists it, on its Tests tab.
    page('/truth-map?area=5');
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('7.2 Reading list details');
    expect(screen.getByRole('tab', { name: /Tests/ }).getAttribute('aria-selected')).toBe('true');
  });

  it('lists the parts no sentence links to on the backlog\'s Tests tab, with their waiting edge cases (D734)', () => {
    page('/truth-map?section=undocumented&tab=tests');
    const panel = screen.getByRole('tabpanel');
    // What waits first (D729): the tab opens on "Needs you", the rest a choice away.
    expect([...panel.querySelectorAll('.link-name')].map((n) => n.textContent)).toEqual(['Want to read']);
    expect(screen.getByText('1 more is hidden by the filter. Choose All to see them.')).toBeTruthy();
    // D755: said once over the half, not on every row.
    expect(panel.textContent).toContain('No feature yetCode can\'t tell which feature these belong to');
    expect(panel.textContent).toContain('An edge case waits on you.');
    expect(screen.getByRole('tab', { name: /Tests/ }).textContent).toBe('Tests1 waiting');
    // D738: several parts start folded; one opens in place.
    expect(within(panel).queryByRole('combobox')).toBeNull();
    fireEvent.click(within(panel).getByRole('button', { name: /Want to read/ }));
    expect(within(panel).getByRole('combobox', { name: 'Priority for Want to read' })).toBeTruthy();
  });
});

describe('where each behaviour of the app shows (D754, D755, D757)', () => {
  const doc = 'kavita-fsd';
  const b = (id: string, over: Partial<Behaviour> = {}) => behaviour({ number: `2.${id}`, id, name: `Do ${id}`, screen: 'Settings', ...over });
  const link = (section: string) => ({ doc, section, sentence: 'A sentence.' });
  // One part of the app spread over the features, as Kavita's settings are: linked to two sections, in one with no sentence, undecided between two, nowhere, and on a tab.
  const spread = [
    b('a', { group: 'g18', grouped: true, sections: [link('S-0018')], inherits: 'critical', inheritsFrom: 'section' }), b('b', { group: 'g18', grouped: true, sections: [link('S-0018'), link('S-0019')] }),
    b('c', { group: 'g19', grouped: true, groupWhy: 'Its screen is one this section is about.', fits: [{ doc, section: 'S-0019' }] }),
    b('d', { group: null, grouped: false, groupWhy: 'Two fit.', fits: [{ doc, section: 'S-0018' }, { doc, section: 'S-0019' }] }),
    b('e', { group: null, grouped: true, groupWhy: 'A person said so.' }), b('f', { group: 'theme', grouped: true, groupWhy: 'Its tab.', sections: [{ doc: 'another-fsd', section: 'S-0019', sentence: 'Elsewhere.' }] }),
  ];
  const rank = (section: string, priority: '' | 'critical' = '') => ({ doc, section, number: `${doc} ${section}`, priority, saved: true, coverage: 'low' as const, said: 'Said.', suggested: null });
  const own = (id: string, section: string) => ({ id, title: section, doc, section, screen: null, menu: null, part: false });
  const feature = (id: string, title: string, menu: string | null) => ({ id, title, doc: null, section: null, screen: 'Settings', menu, part: false });
  const t: TestsData = { ...tests, areas: [area({ number: '2', name: 'Customize', behaviours: spread, left: { coverage: 'none', said: 'What is left.', suggested: null } })], sections: [rank('S-0018', 'critical'), rank('S-0019')],
    groups: [own('g18', 'S-0018'), own('g19', 'S-0019'), feature('theme', 'Theme', 'Account'), feature('in', 'Metadata Controls', 'Import'), feature('srv', 'Metadata Controls', 'Server'), { ...feature('part profile', 'user-profile', null), screen: null, part: true }] };
  const at = (key: string) => listItems(map, t).find((i) => i.key === key)!;
  const ids = (list: Behaviour[]) => list.map((x) => x.id);

  it('lists under a section only what its own sentences link to, never the rest of that part of the app', () => {
    expect(ids(at('S-0018').behaviours)).toEqual(['a', 'b']);
    expect(ids(at('S-0019').behaviours)).toEqual(['b']);
    expect(at('S-0001').behaviours).toEqual([]);
  });

  it('shows each behaviour where the grouping step put it, once, and decides nothing itself (D761)', () => {
    const all = listItems(map, t);
    expect(all.filter((i) => i.noSentence.length > 0).map((i) => [i.key, i.kind, ids(i.noSentence)])).toEqual([['S-0019', 'section', ['c']], ['theme', 'feature', ['f']]]);
    // "d" fits two sections and nobody decided: in neither.
    const left = at('undocumented');
    expect(left.areas.map((a) => [a.name, ids(a.behaviours), a.said])).toEqual([['Customize', ['d', 'e'], 'What is left.']]);
    expect(leftoverSays(left)).toBe(' Tests lists what has no feature: 1 behaviour not placed yet and 1 behaviour that belongs nowhere.');
    const seen = new Set(all.flatMap((i) => [...ids(i.behaviours), ...ids(i.noSentence), ...i.areas.flatMap((a) => ids(a.behaviours))]));
    expect([...seen].sort()).toEqual(ids(spread));
  });

  it('lists the features the FSD has no section for on in the same list, under their screen, its menu telling two of one name apart (D761, D765)', () => {
    page('/truth-map?section=theme&tab=tests', { t, place: true });
    expect([...pane().querySelectorAll('.pane-chapter')].map((h) => h.textContent)).toEqual(['7 Reading lists', '8 Browse', 'Settings', 'Other parts of the app']);
    // D762: a tree: only the place holding the picked line is open, and a heading opens its own.
    expect(lines().slice(5, -1)).toEqual(['Theme', 'Metadata Controls', 'Metadata Controls']);
    expect(['Account', 'Import', 'Server'].map((m) => within(within(pane()).getByRole('list', { name: m })).getAllByRole('button').map((b) => b.textContent)))
      .toEqual([['Theme'], ['Metadata Controls'], ['Metadata Controls']]);
    fireEvent.click(within(pane()).getByRole('button', { name: 'Other parts of the app' }));
    expect(lines().slice(5, 9)).toEqual(['Theme', 'Metadata Controls', 'Metadata Controls', 'User profile']);
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Theme');
    expect(document.querySelector('.subtitle')!.textContent).toBe('Not in the FSD: no section is about this. The app has it in Settings, under Account.');
    // A truth map that lists no features (none could be read): its tests are all there is.
    expect(screen.getAllByRole('tab').map((x) => x.textContent)).toEqual(['Tests']);
    expect(within(screen.getByRole('tabpanel')).getByText('Do f')).toBeTruthy();
    // D762: nothing is decided on the Tests tab.
    expect(screen.queryByRole('button', { name: /to the FSD/ })).toBeNull();
    expect(filterSays()[0]).toBe('All');
  });

  it('says in the section that no sentence has them, why they are there, and counts their edge cases there', () => {
    page('/truth-map?section=S-0019&tab=tests', { t, place: true });
    const panel = screen.getByRole('tabpanel');
    expect(within(panel).getByRole('heading', { name: 'Not in the FSD yet' })).toBeTruthy();
    expect(within(panel).getByRole('heading', { name: 'In the FSD' })).toBeTruthy();   // D775: the pair says the difference
    expect(panel.textContent).toContain('This belongs here, but no sentence says it.');
    expect(panel.textContent).toContain('Rulings is where you say what the FSD should do about it.');
    // The section's own count and rank stay those of what its sentences link to.
    expect(panel.textContent).toContain('Tests: Low. Said.');
    cleanup();
    const waits = { ...t, areas: t.areas.map((a) => ({ ...a, behaviours: a.behaviours.map((x) => (x.id === 'c' ? { ...x, cases: tests.areas[1].behaviours[0].cases } : x)) })) };
    expect(listItems(map, waits).map((i) => [i.key, i.cases]).filter(([, n]) => n)).toEqual([['S-0019', 1]]);
    // D768: the old part of the app is never ranked from a section's or a feature's page.
    page('/truth-map?section=S-0019&tab=tests', { t });
    expect(screen.queryByRole('combobox', { name: 'Priority for Customize' })).toBeNull();
  });

  it('names whose rank a behaviour takes: its section\'s, else its part\'s', () => {
    page('/truth-map?section=S-0018&tab=tests', { t });
    const first = (name: string) => choicesOf(screen.getByRole('combobox', { name }))[0];
    expect(first('Priority for Do a')).toBe('Same as the section (Critical)');
  });

  it('adds a sentence for a behaviour to the section picked: code\'s one suggestion picked already, two left to the PM', async () => {
    const onPlace = vi.fn(async () => {});
    history.replaceState(null, '', '/truth-map?section=S-0019&tab=rulings');
    render(<Writes.Provider value={async () => {}}><MainView map={map} changes={null} tests={t} tickets={[]} onPlace={onPlace} onRuleOn={async () => {}} /></Writes.Provider>);
    pick(screen.getByRole('combobox', { name: 'Show in this tab' }), 'All');
    fireEvent.click(within(screen.getByRole('group', { name: 'Your answer on Do c' })).getByRole('button', { name: 'Add it to the FSD' }));
    expect((screen.getByLabelText('At the end of') as HTMLButtonElement).value).toBe('S-0019');
    const add = screen.getByRole('button', { name: 'Record answer' }) as HTMLButtonElement;
    fireEvent.change(screen.getByLabelText(/What should it do/), { target: { value: '  ' } });
    expect(add.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText(/What should it do/), { target: { value: 'Users can do c. ' } });
    // "Belongs elsewhere" is the same list.
    pick(screen.getByLabelText('At the end of'), 'S-0020');
    fireEvent.click(add);
    await waitFor(() => expect(onPlace).toHaveBeenCalledWith('c', 'S-0020', 'Users can do c.'));
    expect(document.querySelector('.save-said')).toBeNull();
    cleanup();
    history.replaceState(null, '', '/truth-map?section=undocumented&tab=rulings');
    render(<Writes.Provider value={async () => {}}><MainView map={map} changes={null} tests={t} tickets={[]} onPlace={onPlace} onRuleOn={async () => {}} /></Writes.Provider>);
    // D790: one list alone has the filter too, or its hidden rows could never be shown.
    pick(screen.getByRole('combobox', { name: 'Show in this tab' }), 'All');
    fireEvent.click(within(screen.getByRole('group', { name: 'Your answer on Do d' })).getByRole('button', { name: 'Add it to the FSD' }));
    expect((screen.getByLabelText('At the end of') as HTMLButtonElement).value).toBe('');
  });

  it('says so when the section had the sentence already, so none was added (D759)', async () => {
    history.replaceState(null, '', '/truth-map?section=S-0019&tab=rulings');
    const said = '7.2 Reading list details already says this, so no words were added: the behaviour is linked to that sentence.';
    render(<Writes.Provider value={async () => {}}><MainView map={map} changes={null} tests={t} tickets={[]} onPlace={async () => said} onRuleOn={async () => {}} /></Writes.Provider>);
    pick(screen.getByRole('combobox', { name: 'Show in this tab' }), 'All');
    fireEvent.click(within(screen.getByRole('group', { name: 'Your answer on Do c' })).getByRole('button', { name: 'Add it to the FSD' }));
    fireEvent.change(screen.getByLabelText(/What should it do/), { target: { value: 'Users can do c.' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(screen.getByText(said)).toBeTruthy());
  });
});

describe('a feature the FSD has no section for (D762)', () => {
  const asked = finding({ kind: 'not-in-fsd', standing: 'blank', waiting: true, committed: null, ruling: 'Waiting for a ruling', fsd: null, app: ['The FSD says nothing about it.'], entry: '|feature:email' });
  const control = (n: number) => finding({ kind: 'not-in-fsd', standing: 'blank', follows: true, committed: null, ruling: 'Goes with the answer on the whole feature', fsd: null, question: n, flows: n === 91 ? ['test-it'] : [],
    controls: [{ kind: 'field', label: `Host ${n}`, code: null, screen: '/settings', does: `Mail host ${n}.`, page: '#email', pageTitle: 'Email' }] });
  const feature = (over: object = {}) => ({ id: 'email', title: 'Email', screen: 'Settings', menu: 'Server', part: false, leftOut: false, question: asked, row: row({ key: 'email', title: 'Email', need: 1, findings: [control(90), control(91)] }), ...over });
  const withFeature = (over: object = {}): TruthMapData => ({ ...map, features: [feature(over)] });
  const b = (id: string, over: Partial<Behaviour> = {}) => behaviour({ id, number: `9.${id}`, name: `Do ${id}`, group: 'email', grouped: true, ...over });
  const t: TestsData = { ...tests, areas: [area({ number: '9', name: 'Customize', behaviours: [b('test-it'), b('resend')] })], groups: [{ id: 'email', title: 'Email', doc: null, section: null, screen: 'Settings', menu: 'Server', part: false }] };

  it('has one priority, for all it holds, whichever parts of the app that is in (D768)', async () => {
    const rank = { number: 'feature:email', priority: '' as const, saved: true, coverage: 'none' as const, said: 'A test checks 0 of 3.', suggested: { call: 'critical' as const, why: 'It saves data.', brief: '' } };
    const two = (over: object): TestsData => ({ ...t, areas: [area({ number: '9', name: 'Customize', behaviours: [b('test-it'), b('resend', { priority: 'important' })] }), area({ number: '4', name: 'App frame', behaviours: [b('badge', { number: '4.1', ...over })] })],
      groups: [{ ...t.groups![0], rank }] });
    const picked: string[][] = [];
    const show = (x: TestsData) => { history.replaceState(null, '', '/truth-map?section=email&tab=tests');
      render(<Writes.Provider value={async () => {}}><MainView map={withFeature()} changes={null} tests={x} tickets={[]} onTestAnswer={async (...a) => { picked.push(a as string[]); }} /></Writes.Provider>); };
    show(two({}));
    const boxes = () => screen.getAllByRole('combobox', { name: /^Priority/ }).map((x) => x.getAttribute('aria-label'));
    expect(boxes()).toEqual(['Priority for Email', 'Priority for Do test-it', 'Priority for Do resend', 'Priority for Do badge']);
    const first = (name: string) => choicesOf(screen.getByRole('combobox', { name }))[0];
    expect(first('Priority for Do badge')).toBe('Same as the feature');
    expect(screen.getByRole('tabpanel').textContent).not.toMatch(/Customize|App frame|given earlier/);
    pick(screen.getByRole('combobox', { name: 'Priority for Email' }), 'critical');
    await waitFor(() => expect(picked).toEqual([['feature:email', 'critical']]));
    cleanup();
    // A priority given to a part of the app before features had their own is kept, and says so.
    show(two({ inherits: 'important', inheritsFrom: 'area' }));
    expect(first('Priority for Do badge')).toBe('As set earlier (Important)');
    expect(screen.getByRole('tabpanel').textContent).toContain('Until you set one, the priorities given earlier, before each feature had its own, still count.');
  });

  it('asks once for the whole feature, and what is in it waits on nobody', async () => {
    const onRuleOn = vi.fn(async () => {});
    history.replaceState(null, '', '/truth-map?section=email&tab=rulings');
    render(<Writes.Provider value={async () => {}}><MainView map={withFeature()} changes={null} tests={t} tickets={[]} onPlace={async () => {}} onRuleOn={onRuleOn} /></Writes.Provider>);
    expect(screen.getByRole('tab', { name: /Rulings/ }).textContent).toBe('Rulings1 waiting');
    const panel = screen.getByRole('tabpanel');
    expect(panel.querySelector('.feature-question')!.textContent!.trim()).toBe('The app has Email (Settings, under Server). The FSD says nothing about it. Should it?');
    // Two controls, and the one behaviour no ruling is about ("test-it" has one): all shown, none hidden by a filter.
    expect(panel.textContent).toContain('Your answer covers the 3 things in it listed below.');
    expect([...panel.querySelectorAll('.gap-what')].map((x) => x.textContent)).toEqual(['Host 90: Mail host 90.', 'Host 91: Mail host 91.', 'Do resend']);
    expect(screen.queryByText(/hidden by the filter/)).toBeNull();
    expect(lines().at(-1)).toBe('What belongs to no feature55');
    expect(within(within(panel).getByRole('group', { name: 'Your answer on Email' })).getAllByRole('button').map((x) => x.textContent)).toEqual(['Add it to the FSD', 'Take it out of the app']);
    fireEvent.click(within(within(panel).getByRole('group', { name: 'Your answer on Email' })).getByRole('button', { name: 'Take it out of the app' }));
    await waitFor(() => expect(onRuleOn).toHaveBeenCalledWith('feature:email', 'remove'));
  });

  it('puts its sentence in the section the PM picks, for the whole feature', async () => {
    const onPlace = vi.fn(async () => {});
    history.replaceState(null, '', '/truth-map?section=email&tab=rulings');
    render(<Writes.Provider value={async () => {}}><MainView map={withFeature()} changes={null} tests={t} tickets={[]} onPlace={onPlace} onRuleOn={async () => {}} /></Writes.Provider>);
    fireEvent.click(within(screen.getByRole('group', { name: 'Your answer on Email' })).getByRole('button', { name: 'Add it to the FSD' }));
    fireEvent.change(screen.getByLabelText(/What should it do/), { target: { value: 'An admin sets up mail.' } });
    pick(screen.getByLabelText('At the end of'), 'S-0020');
    fireEvent.click(screen.getByRole('button', { name: 'Record answer' }));
    await waitFor(() => expect(onPlace).toHaveBeenCalledWith('feature:email', 'S-0020', 'An admin sets up mail.'));
  });

  it('says an answer isn\'t saved and takes it back; a saved one is changed; one the settings leave out asks nothing', async () => {
    const answered = { ...asked, waiting: false, standing: 'ruled', ruling: 'Ruled: take it out of the app', rulingCode: 'remove', committed: false };
    page('/truth-map?section=email&tab=rulings', { m: withFeature({ question: answered }), t, place: true });
    expect(screen.getByRole('tabpanel').textContent).toContain('Answered: take it out of the app. Not saved yet.');
    expect(screen.getByRole('button', { name: 'Undo this answer' })).toBeTruthy();
    cleanup();
    page('/truth-map?section=email&tab=rulings', { m: withFeature({ question: { ...answered, committed: true, by: 'Pat', on: '2026-12-16' } }), t, place: true });
    expect(screen.getByRole('tabpanel').textContent).toContain('Pat ruled on 16 Dec 2026: take it out of the app.');
    // The question's own answers; what is in the feature has its own under it.
    expect(screen.queryByRole('group', { name: 'Your answer on Email' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Change' }));
    expect(within(screen.getByRole('group', { name: 'Your answer on Email' })).getByRole('button', { name: 'Take it out of the app' })).toBeTruthy();
    cleanup();
    page('/truth-map?section=email&tab=rulings', { m: withFeature({ leftOut: true, question: { ...asked, waiting: false }, row: row({ key: 'email', title: 'Email', need: 0 }) }), t, place: true });
    expect(within(pane()).getByRole('button', { name: /^Email/ }).textContent).toBe('Email');   // D766: no label; its page says why
    expect(screen.getByRole('tabpanel').textContent).toContain('so nothing waits on you');
  });

  it('marks the tests of what was ruled out, and says the ruling on the whole feature once', () => {
    const mark = { kind: 'remove' as const, word: 'Tests to be removed', why: 'The PM ruled “Email” out of the app.', todo: '1 test to take out when the app changes.', expect: null, feature: 'Email', codeChanged: false, tests: ['Shop.Tests.MailTests'], shared: ['Shop.Tests.AppTests'] };
    const marked = { ...t, areas: [{ ...t.areas[0], behaviours: [b('test-it', { testMark: mark }), b('resend', { testMark: { ...mark, feature: null, why: 'The PM ruled this out of the app.' } })] }] };
    page('/truth-map?section=email&tab=tests', { m: withFeature(), t: marked });
    const panel = screen.getByRole('tabpanel');
    expect(panel.textContent!.match(/The PM ruled “Email” out of the app\./g)).toHaveLength(1);
    expect([...panel.querySelectorAll('.test-mark')].map((m) => m.textContent)).toEqual([
      'Tests to be removed1 test to take out when the app changes.MailTests, AppTests (check this one)',
      'Tests to be removedThe PM ruled this out of the app. 1 test to take out when the app changes.MailTests, AppTests (check this one)']);
  });
});

describe('tickets (D721, D722)', () => {
  it('shows a ticket asking an open ruling inside that finding, with its latest comment, counted once', async () => {
    const pull = vi.fn(async () => {});
    page('/truth-map?section=S-0019&tab=rulings', { tickets: [ticket({})], actions: { pull, post: async () => {} } });
    const box = screen.getByRole('tabpanel').querySelector('.finding')!;
    expect(box.textContent).toContain('Also asked in ticket KAVR-10');
    expect(box.textContent).toContain('25 would suit us better.');
    expect(box.textContent).toContain('Pat Reporter on KAVR-10, latest comment');
    // One ruling, one count, however many places ask it.
    expect(screen.getByRole('tab', { name: /Rulings/ }).textContent).toBe('Rulings1 waiting');
    expect(lines()[2]).toBe('7.2 Reading list details1');
    fireEvent.click(within(box as HTMLElement).getByRole('button', { name: 'Check for new comments' }));
    await waitFor(() => expect(pull).toHaveBeenCalledWith('KAVR-10'));
  });

  it('lists the section\'s tickets with a link to the original', () => {
    page('/truth-map?section=S-0019&tab=tickets', { tickets: [ticket({}), ticket({ key: 'KAVR-2', title: 'Fully read', waiting: false, question: null, comment: null, entries: [{ entry: publicLink.entry!, how: 'ruling' }] })] });
    const panel = screen.getByRole('tabpanel');
    expect([...panel.querySelectorAll('.link-name')].map((n) => n.textContent)).toEqual(['KAVR-10: Reading list filter box shows up at 10 items']);
    expect(panel.textContent).toContain('Needs your ruling.');
    expect(screen.getByText('1 more is hidden by the filter. Choose All to see them.')).toBeTruthy();
    expect(within(panel).getByRole('link', { name: 'Open in the tracker' }).getAttribute('href')).toBe('https://acme.atlassian.net/browse/KAVR-10');
  });

  it('offers "Post to KEY" once a ruling the ticket asked is saved, and says who posted it after (D722)', async () => {
    const ruled = { ...filterBox, waiting: false, standing: 'ruled', ruling: 'Ruled: the app is right', rulingCode: 'code-right', by: 'Planter PM', on: '2026-12-14', committed: true };
    expect(rulingsToPost([ruled], [ticket({ waiting: false })]).map((p) => p.t.key)).toEqual(['KAVR-10']);
    expect(rulingsToPost([{ ...ruled, committed: false }], [ticket({ waiting: false })])).toEqual([]);
    const post = vi.fn(async () => {});
    const m = { ...map, chapters: map.chapters.map((c) => ({ ...c, rows: c.rows.map((r) => (r.key === 'S-0019' ? { ...r, findings: [ruled, publicLink] } : r)) })) };
    page('/truth-map?section=S-0019&tab=rulings', { m, tickets: [ticket({ waiting: false })], actions: { pull: async () => {}, post } });
    fireEvent.click(screen.getByRole('button', { name: 'Post to KAVR-10' }));
    await waitFor(() => expect(post).toHaveBeenCalledWith('KAVR-10', filterBox.entry));
    cleanup();
    page('/truth-map?section=S-0019&tab=rulings', { m, tickets: [ticket({ waiting: false, posted: [{ entry: filterBox.entry!, by: 'Planter PM', at: '2026-12-14T10:00:00Z', commentId: '1' }] })], actions: { pull: async () => {}, post } });
    expect(screen.queryByRole('button', { name: 'Post to KAVR-10' })).toBeNull();
    expect(screen.getByText(/Posted to KAVR-10 by Planter PM/)).toBeTruthy();
  });

  // D799: only a saved ruling that the app must change becomes a ticket, and the row then has its link and no status.
  it('offers a ticket on a saved ruling that the app must change, once, and then links to it', async () => {
    const ruled = { ...filterBox, waiting: false, standing: 'ruled', ruling: 'Ruled: the FSD is right, the app changes', rulingCode: 'fsd-right', by: 'Planter PM', on: '2026-12-14', committed: true };
    const create = vi.fn(async () => {});
    const actions = { pull: async () => {}, post: async () => {}, tracker: 'YouTrack', create };
    const show = (f: typeof ruled, tickets: LinkedTicket[] = [], a: TicketActions = actions) => {
      cleanup();
      page('/truth-map?section=S-0019&tab=rulings', { tickets, actions: a, m: { ...map, chapters: map.chapters.map((c) => ({ ...c, rows: c.rows.map((r) => (r.key === 'S-0019' ? { ...r, findings: [f] } : r)) })) } });
      return screen.queryByRole('button', { name: 'Create YouTrack ticket' });
    };
    fireEvent.click(show(ruled)!);
    await waitFor(() => expect(create).toHaveBeenCalledWith(filterBox.entry));
    expect(show({ ...ruled, committed: false })).toBeNull();
    expect(show({ ...ruled, rulingCode: 'code-right', ruling: 'Ruled: the app is right' })).toBeNull();
    expect(show(ruled, [], { ...actions, tracker: null })).toBeNull();
    const made = ticket({ key: 'DEMO-25', title: null, url: 'https://acme.youtrack.cloud/issue/DEMO-25', waiting: false, question: null, comment: null, pulled: null, entries: [{ entry: filterBox.entry!, how: 'created' }] });
    expect(show(ruled, [made])).toBeNull();
    expect(screen.getByRole('link', { name: 'DEMO-25' }).getAttribute('href')).toBe(made.url);
  });
});
