import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { backlogSays, leftoverSays, listItems, MainView, needsYou, plainArea, sectionSays } from './MainPage';
import { inAppPath, routeFor } from './App';
import { Sidebar } from './Sidebar';
import { rulingsToPost, Writes } from './TruthMap';
import type { Behaviour, Finding, LinkedTicket, Row, TestArea, TestsData, TruthMapData } from './types';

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
        sentences: [{ text: 'A reading list’s screen shows its summary.', mark: 'none' }, { text: filterBox.fsd!, mark: 'needs-you' }, { text: publicLink.fsd!, mark: 'ruled-app' }],
        blocks: [{ kind: 'sentences', sentences: ['A reading list’s screen shows its summary.', filterBox.fsd!, publicLink.fsd!] }] }),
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
    area({ number: '6', name: 'want-to-read', coverage: 'very-low', behaviours: [behaviour({ number: '6.1', cases: [{ number: '6.1 E6', name: 'Twice', text: 'Twice fast.', answer: null, note: null, ofArea: false, own: false, stale: false, saved: true }] })] }),
    area({ number: '7', name: 'Kavita.Services', coverage: 'none' }),
  ],
};
const ticket = (over: Partial<LinkedTicket>): LinkedTicket => ({
  key: 'KAVR-10', title: 'Reading list filter box shows up at 10 items', status: 'To Do', url: 'https://acme.atlassian.net/browse/KAVR-10', pulled: '2026-12-12T09:00:00Z',
  entries: [{ entry: filterBox.entry!, how: 'proof' }], question: { at: '2026-12-10T09:00:00Z', by: 'Dev' },
  comment: { author: 'Pat Reporter', created: '2026-12-12T09:00:00Z', text: 'Our lists are usually 12 to 20 items. 25 would suit us better.' },
  waiting: true, posted: [], ...over,
});

function page(at = '/truth-map', over: { tickets?: LinkedTicket[]; m?: TruthMapData; t?: TestsData; actions?: { pull: () => Promise<void>; post: () => Promise<void> } } = {}) {
  history.replaceState(null, '', at);
  return render(
    <Writes.Provider value={async () => {}}>
      <MainView map={over.m ?? map} changes={null} tests={over.t ?? tests} tickets={over.tickets ?? []} actions={over.actions} />
    </Writes.Provider>,
  );
}
const pane = () => screen.getByRole('navigation', { name: 'Contents' });
const lines = () => [...pane().querySelectorAll('.pane-item')].map((b) => b.textContent);

describe('the list on the left (D725, D727)', () => {
  it('lists only the FSD by chapter with a plain count of what waits, "Not checked", the backlog in grey; the app\'s areas never (D734)', () => {
    // No edge case waits in the parts no sentence links to: the backlog shows its grey count.
    const quiet = { ...tests, areas: tests.areas.map((a) => ({ ...a, behaviours: a.behaviours.map((b) => ({ ...b, cases: [] })) })) };
    page('/truth-map', { t: quiet });
    expect(lines()).toEqual(['1 Home', '7.1 Reading lists screen1', '7.2 Reading list details1', '8.1 PeopleNot checked', '8.2 Person page', 'What the app does that no section says55']);
    // A chapter with one section has no header of its own.
    expect([...pane().querySelectorAll('.pane-chapter')].map((c) => c.textContent)).toEqual(['7 Reading lists', '8 Browse', 'Not in any section']);
    expect(pane().querySelector('.pane-count.backlog')!.textContent).toBe('55');
    expect(screen.getByText('A number is how many things wait on you there. “Not checked” means no code was found to compare.')).toBeTruthy();
    expect(within(pane()).queryByText(/The app/)).toBeNull();
    expect(within(pane()).queryByRole('button', { name: /Show the app/ })).toBeNull();
    cleanup();
    // An edge case waiting in a part no sentence links to (Want to read) is the backlog's, counted as waiting on the PM.
    page();
    expect(lines().at(-1)).toBe('What the app does that no section says1');
    expect(pane().querySelector('.pane-count.backlog')).toBeNull();
  });

  it('counts the same places in the filter and the sidebar: sections waiting, and the place an edge case is answered (D727 (1), D734)', () => {
    const items = listItems(map, tests);
    expect(items.filter(needsYou).map((i) => i.label)).toEqual(['7.1 Reading lists screen', '7.2 Reading list details', 'What the app does that no section says']);
    page();
    expect(within(pane()).getByRole('button', { name: /Needs you/ }).textContent).toBe('Needs you 3');
    render(<Sidebar project="Kavita" current="Truth map" need={3} />);
    expect(screen.getByRole('link', { name: /Truth map/ }).textContent).toBe('Truth map3');
    expect(screen.getAllByRole('link').map((l) => l.textContent)).toEqual(['Truth map3', 'FSD', 'Settings']);
    expect(screen.getByRole('link', { name: 'FSD' }).getAttribute('href')).toBe('/fsd');
  });

  it('"Needs you" shows only what waits, and Next follows the filter (D727 (7))', () => {
    page('/truth-map?section=S-0018&tab=rulings');
    fireEvent.click(within(pane()).getByRole('button', { name: /Needs you/ }));
    expect(lines()).toEqual(['7.1 Reading lists screen1', '7.2 Reading list details1', 'What the app does that no section says1']);
    fireEvent.click(screen.getByRole('button', { name: 'Next that needs you: 7.2 Reading list details' }));
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('7.2 Reading list details');
    expect(location.search).toContain('section=S-0019');
    fireEvent.click(within(pane()).getByRole('button', { name: /Not checked/ }));
    expect(lines()).toEqual(['8.1 PeopleNot checked']);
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

  it('counts each question in a box of merged questions, as the list does: two answers wait, not one', () => {
    // Shaped like Kavita's 3.1: two kept findings, each only controls, merged into one box with an answer each.
    const kept = (question: number, label: string) => finding({ kind: 'not-in-fsd', standing: 'blank', needsWords: true, fsd: null, question, ruling: 'Kept: words still to write',
      rulingCode: 'keep', by: 'Planter PM', on: '2026-11-18', controls: [{ kind: 'button', label, code: null, screen: '/series', does: `${label} does it.`, page: null, pageTitle: null }] });
    const m: TruthMapData = { ...map, chapters: [{ number: '3', title: 'Series', extra: false, rows: [row({ key: 'S-0007', number: '3.1', title: 'Series details', need: 2,
      sectionStatus: 'words-needed', findings: [kept(68, 'Scrobbling'), kept(69, 'All')], sentences: [{ text: 'A sentence.', mark: 'none' }] })] }] };
    page('/truth-map?section=S-0007&tab=rulings', { m });
    expect(screen.getByRole('tab', { name: /Rulings/ }).textContent).toBe('Rulings2 waiting');
    // D735, D736: the whole strip folds (several questions start hidden); opened, each control is a row with what it does and
    // its button at the right; the app side doesn't list them again.
    const box = screen.getByRole('tabpanel').querySelector('.finding') as HTMLElement;
    // D739: no two sides for a group (the FSD's was always empty): one line says where and how many.
    expect(box.querySelector('.compare')).toBeNull();
    expect(box.querySelector('.controls-where')!.textContent).toBe('On /series: 2 things the FSD doesn’t mention.');
    expect(box.querySelectorAll('.answer-part')).toHaveLength(0);
    expect(box.textContent).toContain('Kept: words still to write');
    fireEvent.click(within(box).getByRole('button', { name: 'Show 2 answers' }));
    expect([...box.querySelectorAll('.answer-part-name')].map((n) => n.textContent)).toEqual(['“Scrobbling” button: Scrobbling does it.', '“All” button: All does it.']);
    // D737: with a description, a check takes it as the FSD's sentence and a pencil edits it first.
    expect(within(box).getAllByRole('button', { name: 'Add this description to the FSD as it is' })).toHaveLength(2);
    fireEvent.click(within(box).getAllByRole('button', { name: 'Edit the sentence first' })[0]);
    expect((screen.getByLabelText(/What should it do/) as HTMLTextAreaElement).value).toBe('Scrobbling does it.');
    fireEvent.click(within(box).getByRole('button', { name: 'Hide answers' }));
    expect(within(box).queryByRole('button', { name: 'Add this description to the FSD as it is' })).toBeNull();
  });

  it('reads the section\'s own text clean, in the FSD\'s order, as the FSD page lays it out: no dot, no word, no filter (D733)', () => {
    page('/truth-map?section=S-0019&tab=text');
    const panel = screen.getByRole('tabpanel');
    expect([...panel.querySelectorAll('li')].map((s) => s.textContent)).toEqual([
      'A reading list’s screen shows its summary.',
      'A filter box for finding items appears once a list has more than 25 items.',
      'The owner can share a reading list through a public link.',
    ]);
    expect(panel.querySelector('.dot')).toBeNull();
    expect(panel.textContent).not.toMatch(/Needs your ruling|Ruled|No finding/);
    expect(screen.queryByRole('button', { name: /Show/ })).toBeNull();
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
    expect(sectionSays([row({ sectionStatus: 'not-checked' })], 0)).toBe('Not checked: no code was found to compare these sentences with.');
    expect(sectionSays([map.chapters[1].rows[0]], 0)).toBe('One thing the FSD doesn’t say yet waits on you.');
    expect(sectionSays([map.chapters[0].rows[0]], 0)).toBe('Nothing waits on you here. Its one sentence is settled.');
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
    expect(panel.textContent).toContain('No section fitsNo sentence of the FSD links to these');
    expect(panel.textContent).toContain('An edge case waits for your answer.');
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
  // One part of the app spread over the FSD, as Kavita's settings are: linked to two sections, looking like one, like either of two, and like none.
  const spread = [
    b('a', { sections: [link('S-0018')], inherits: 'critical', inheritsFrom: 'section' }), b('b', { sections: [link('S-0018'), link('S-0019')] }),
    b('c', { fits: [{ doc, section: 'S-0019' }], fitWhy: 'Its screen is one this section is about.' }), b('d', { fits: [{ doc, section: 'S-0018' }, { doc, section: 'S-0019' }] }),
    b('e'), b('f', { sections: [{ doc: 'another-fsd', section: 'S-0019', sentence: 'Elsewhere.' }] }),
  ];
  const rank = (section: string, priority: '' | 'critical' = '') => ({ doc, section, number: `${doc} ${section}`, priority, saved: true, coverage: 'low' as const, said: 'Said.', suggested: null });
  const t: TestsData = { ...tests, areas: [area({ number: '2', name: 'Customize', behaviours: spread, left: { coverage: 'none', said: 'What is left.', suggested: null } })], sections: [rank('S-0018', 'critical'), rank('S-0019')] };
  const at = (key: string) => listItems(map, t).find((i) => i.key === key)!;
  const ids = (list: Behaviour[]) => list.map((x) => x.id);

  it('lists under a section only what its own sentences link to, never the rest of that part of the app', () => {
    expect(ids(at('S-0018').behaviours)).toEqual(['a', 'b']);
    expect(ids(at('S-0019').behaviours)).toEqual(['b']);
    expect(at('S-0001').behaviours).toEqual([]);
  });

  it('puts every behaviour in one place: linked, looking like a section\'s, or fitting none', () => {
    const left = at('undocumented');
    expect(left.suggestions.map((s) => [s.label, ids(s.behaviours)])).toEqual([
      ['7.1 Reading lists screen or 7.2 Reading list details', ['d']], ['7.2 Reading list details', ['c']]]);
    // Another FSD's sentence is not this one's.
    expect(left.areas.map((a) => [a.name, ids(a.behaviours), a.said])).toEqual([['Customize', ['e', 'f'], 'What is left.']]);
    expect(leftoverSays(left)).toBe(' Tests lists everything without a sentence, found by the review or not: 4 behaviours, two of which look like a section’s.');
    const linked = new Set(listItems(map, t).flatMap((i) => ids(i.behaviours)));
    expect(linked.size + left.suggestions.flatMap((s) => s.behaviours).length + left.areas.flatMap((a) => a.behaviours).length).toBe(spread.length);
  });

  it('says how many more look like a section\'s, and leads to them', () => {
    page('/truth-map?section=S-0019&tab=tests', { t });
    expect(screen.getByRole('tabpanel').textContent).toContain('2 more things the app does look like they belong here, but no sentence says them.');
    fireEvent.click(screen.getByRole('button', { name: 'See them' }));
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('What the app does that no section says');
    expect(screen.getByRole('tab', { name: /Tests/ }).getAttribute('aria-selected')).toBe('true');
    const heads = [...screen.getByRole('tabpanel').querySelectorAll('.tests-group h2')].map((h) => h.textContent);
    expect(heads).toEqual(['Looks like it belongs to a section', 'No section fits']);
    // Its own are open already, though another section's waiting edge case would open the tab on "Needs you".
    cleanup();
    const waits = { ...t, areas: t.areas.map((a) => ({ ...a, behaviours: a.behaviours.map((x) => (x.id === 'e' ? { ...x, cases: tests.areas[1].behaviours[0].cases } : x)) })) };
    page('/truth-map?section=S-0019&tab=tests', { t: waits });
    fireEvent.click(screen.getByRole('button', { name: 'See them' }));
    const open = [...screen.getByRole('tabpanel').querySelectorAll('.area-row-head[aria-expanded="true"] .link-name')].map((n) => n.textContent);
    expect(open).toEqual(['7.1 Reading lists screen or 7.2 Reading list details', '7.2 Reading list details']);
  });

  it('names whose rank a behaviour takes: its section\'s, else its part\'s', () => {
    page('/truth-map?section=S-0018&tab=tests', { t });
    const first = (name: string) => (screen.getByRole('combobox', { name }) as HTMLSelectElement).options[0].textContent;
    expect(first('Priority for Do a')).toBe('Same as the section (Critical)');
  });

  it('adds a sentence for a behaviour to the section picked: code\'s one suggestion picked already, two left to the PM', async () => {
    const onPlace = vi.fn(async () => {});
    history.replaceState(null, '', '/truth-map?section=undocumented&tab=tests');
    render(<Writes.Provider value={async () => {}}><MainView map={map} changes={null} tests={t} tickets={[]} onPlace={onPlace} /></Writes.Provider>);
    fireEvent.click(within(screen.getByRole('tabpanel')).getByRole('button', { name: /^7\.2 Reading list details/ }));
    expect(screen.getByRole('tabpanel').textContent).toContain('Its screen is one this section is about.');
    fireEvent.click(screen.getByRole('button', { name: 'Add “Do c” to the FSD' }));
    expect((screen.getByLabelText('At the end of') as HTMLSelectElement).value).toBe('S-0019');
    const add = screen.getByRole('button', { name: 'Add to this section' }) as HTMLButtonElement;
    fireEvent.change(screen.getByLabelText('The FSD’s sentence about it'), { target: { value: '  ' } });
    expect(add.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText('The FSD’s sentence about it'), { target: { value: 'Users can do c. ' } });
    // "Belongs elsewhere" is the same list.
    fireEvent.change(screen.getByLabelText('At the end of'), { target: { value: 'S-0020' } });
    fireEvent.click(add);
    await waitFor(() => expect(onPlace).toHaveBeenCalledWith('c', 'S-0020', 'Users can do c.'));
    expect(document.querySelector('.save-said')).toBeNull();
    cleanup();
    history.replaceState(null, '', '/truth-map?section=undocumented&tab=tests');
    render(<Writes.Provider value={async () => {}}><MainView map={map} changes={null} tests={t} tickets={[]} onPlace={onPlace} /></Writes.Provider>);
    fireEvent.click(within(screen.getByRole('tabpanel')).getByRole('button', { name: /^7\.1 Reading lists screen or/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Add “Do d” to the FSD' }));
    expect((screen.getByLabelText('At the end of') as HTMLSelectElement).value).toBe('');
  });

  it('says so when the section had the sentence already, so none was added (D759)', async () => {
    history.replaceState(null, '', '/truth-map?section=undocumented&tab=tests');
    const said = '7.2 Reading list details already says this, so no words were added: the behaviour is linked to that sentence.';
    render(<Writes.Provider value={async () => {}}><MainView map={map} changes={null} tests={t} tickets={[]} onPlace={async () => said} /></Writes.Provider>);
    fireEvent.click(within(screen.getByRole('tabpanel')).getByRole('button', { name: /^7\.2 Reading list details/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Add “Do c” to the FSD' }));
    fireEvent.change(screen.getByLabelText('The FSD’s sentence about it'), { target: { value: 'Users can do c.' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add to this section' }));
    await waitFor(() => expect(screen.getByText(said)).toBeTruthy());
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
    expect(panel.textContent).toContain('Waits on your ruling.');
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
});
