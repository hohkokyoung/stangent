import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { MainView } from './MainPage';
import { partsSay, partWords, startOf, underSays, whereSays } from './SentencePage';
import { Writes, type TicketActions } from './TruthMap';
import { pick } from './testSelect';
import type { Behaviour, EdgeCase, Finding, LinkedTicket, Row, RowSentence, SentenceClaim, TestsData, TruthMapData } from './types';

afterEach(cleanup);
beforeEach(() => history.replaceState(null, '', '/truth-map'));

const font = 'Font size can be set from 50% to 200%.', server = 'The page holds the host name and port, and the URL must end with a slash.', nobody = 'The layout can be Scroll.';
const claim = (over: Partial<SentenceClaim>): SentenceClaim => ({ words: font, answer: 'different', note: 'The highest allowed is 300%.', evidence: [{ at: 'src/reader.ts:80', text: 'max(size, 300);' }], ...over });
const check = (over: Partial<NonNullable<RowSentence['check']>>): RowSentence['check'] => ({ answer: 'different', why: null, claims: [claim({})], elsewhere: [], at: '2026-12-17T10:00:00.000Z', codeChanged: false, ...over });
const finding = (over: Partial<Finding>): Finding => ({
  kind: 'differs', standing: 'blank', waiting: true, needsWords: false, fsd: font, app: ['The highest allowed is 300%.'], controls: [], ruling: 'Waiting for a ruling',
  words: null, by: null, on: null, committed: null, question: 4, entry: `S-1|${font}`, sentence: 0, sentences: [0], evidence: ['src/reader.ts:80'], ...over,
});
const sentences: RowSentence[] = [{ text: font, mark: 'needs-you', id: 'S-1-a', check: check({}) }, { text: 'Server:', mark: 'none' }, { text: server, mark: 'none', id: 'S-1-b' }, { text: nobody, mark: 'none', id: 'S-1-c', under: ['Readers can:'] }];

function mapOf(findings: Finding[], list = sentences): TruthMapData {
  const row: Row = { key: 'S-1', number: '4.2', title: 'Book reader', whole: false, sectionStatus: 'ruling-needed', why: '', needsRuling: true, needsWords: false, differsOrMissing: true, need: 1, findings, sentences: list,
    blocks: [{ kind: 'sentences', sentences: [font] }, { kind: 'list', ordered: false, items: [`${server} ${nobody}`] }] };
  return { doc: 'shop', title: 'Shop FSD', project: 'Shop', commit: 'f4abc65', sections: 1, settled: 0, waiting: [], mapId: 'm', chapters: [{ number: '4', title: 'Readers', extra: false, rows: [row] }] };
}
const edge = (over: Partial<EdgeCase>): EdgeCase => ({ number: '5.1 E1', name: 'Twice at once', text: 'The second is lost.', answer: null, note: null, own: false, stale: false, saved: true, ...over });
const behaviour = (over: Partial<Behaviour>): Behaviour => ({ number: '5.1', name: 'Set the font size', codeName: false, screen: 'Reader', spec: null, coverage: 'high', risks: [], risksSaid: null, priority: '', saved: true,
  cases: [], sections: [{ doc: 'shop', section: 'S-1', sentence: font }], ...over });
const testsOf = (behaviours: Behaviour[]): TestsData => ({ mapId: 't', ranked: 0, casesWaiting: 0, unsaved: 0, user: 'Pat', branch: 'main',
  areas: [{ number: '5', name: 'Reader', coverage: 'low', said: '', priority: '', saved: true, suggested: null, behaviours }] });

function page({ at = 'S-1-a', tab = 'rulings', findings = [finding({})], list, behaviours = [], tickets = [], actions }: { at?: string | null; tab?: string; findings?: Finding[]; list?: RowSentence[]; behaviours?: Behaviour[]; tickets?: LinkedTicket[]; actions?: TicketActions } = {}) {
  history.replaceState(null, '', `/truth-map?section=S-1&tab=${tab}${at ? `&sentence=${at}` : ''}`);
  return render(<Writes.Provider value={async () => {}}><MainView map={mapOf(findings, list)} changes={null} tests={testsOf(behaviours)} tickets={tickets} actions={actions} /></Writes.Provider>);
}
const title = () => screen.getByRole('heading', { level: 1 }).textContent;
const fact = (name: string) => [...document.querySelectorAll('.fact')].find((f) => f.querySelector('dt')!.textContent === name)?.querySelector('dd')!.textContent;
const status = () => document.querySelector('.finding .status')!.textContent;

describe('the way to a sentence and back (D803)', () => {
  it('opens from a finding under Rulings, at an address of its own, and goes back to the same tab', () => {
    page({ at: null });
    fireEvent.click(screen.getByRole('link', { name: `Open: ${font}` }));
    expect(title()).toBe(font);
    expect(location.search).toBe('?section=S-1&tab=rulings&sentence=S-1-a');
    fireEvent.click(screen.getByRole('link', { name: '4.2 Book reader' }));
    expect(title()).toBe('4.2 Book reader');
    expect(screen.getByRole('tab', { selected: true }).textContent).toContain('Rulings');
  });

  it('opens from the text, where each sentence is a link with no mark on it, two in one list item included (D733)', () => {
    page({ at: null, tab: 'text' });
    expect([...document.querySelectorAll('.sentence-link')].map((a) => a.textContent)).toEqual([font, server, nobody]);
    expect(document.querySelector('.section-text')!.textContent).toBe(`${font}${server} ${nobody}`);
    expect(document.querySelector('.section-text .status')).toBeNull();
    fireEvent.click(screen.getByRole('link', { name: nobody }));
    expect(title()).toBe(nobody);
  });

  it('goes to the sentence before and after, past what has no page', () => {
    page({ at: 'S-1-b' });
    const near = within(screen.getByRole('navigation', { name: 'Sentences' })).getAllByRole('link');
    expect(near.map((a) => a.textContent)).toEqual(['Previous: Font size can be set from 50% to…', 'Next: The layout can be Scroll.']);
    expect(screen.queryByRole('navigation', { name: 'Sections' })).toBeNull();
  });

  it('shows the section, and says why, when the address is of words the FSD no longer has', () => {
    page({ at: 'S-1-gone' });
    expect(title()).toBe('4.2 Book reader');
    expect(screen.getByText(/isn't in the FSD in those words any more/)).toBeTruthy();
  });
});

describe('whether the app does it, and why (D803)', () => {
  it('says what the app does, the code behind it folded, and takes the ruling', () => {
    page();
    expect(status()).toBe('Needs your ruling');
    expect(document.querySelector('.app-does')!.textContent).toBe('The app doesThe highest allowed is 300%.');
    expect(screen.queryByText('max(size, 300);')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'The code behind this' }));
    expect(screen.getByText('src/reader.ts, line 80')).toBeTruthy();
    expect(screen.getByText('max(size, 300);')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'The FSD is right: change the app' })).toBeTruthy();
    expect(fact('Checked')).toBe("An AI read the app's code on 17 Dec 2026.");
  });

  it('quotes only the part that differs, and folds the parts that agree', () => {
    const claims = [claim({ words: 'The page holds the host name and port,', note: 'The port box changes the address.' }), claim({ words: 'and the URL must end with a slash.', answer: 'does', note: 'It is refused without one.' })];
    page({ at: 'S-1-b', findings: [finding({ fsd: server, sentences: [2], app: ['The port box changes the address.'] })], list: sentences.map((s) => (s.id === 'S-1-b' ? { ...s, mark: 'needs-you', check: check({ claims }) } : s)) });
    expect(screen.getByText('One part of this sentence differs.')).toBeTruthy();
    expect(document.querySelector('.compare')!.textContent).toBe('The FSD saysThe page holds the host name and portThe app doesThe port box changes the address.');
    expect(screen.queryByText('It is refused without one.')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'The rest agrees' }));
    expect(screen.getByText('It is refused without one.')).toBeTruthy();
  });

  it('keeps what a review said besides the check', () => {
    page({ findings: [finding({ app: ['The highest allowed is 300%.', 'The slider has no label.'] })] });
    expect(screen.getByText('An earlier review also said')).toBeTruthy();
    expect(screen.getByText('The slider has no label.')).toBeTruthy();
  });

  it('asks a match to be confirmed, and leaves one ruled against the app as differing until the app changes', () => {
    page({ findings: [finding({ kind: 'agreed', standing: 'unconfirmed', ruling: 'To confirm' })], list: [{ text: font, mark: 'needs-you', id: 'S-1-a', check: check({ answer: 'does', claims: [claim({ answer: 'does' })] }) }] });
    expect(status()).toBe('To confirm');
    expect(screen.getByRole('button', { name: 'Yes, the app does this' })).toBeTruthy();
    expect(document.querySelector('.finding-ruling')).toBeNull();
    cleanup();
    page({ findings: [finding({ waiting: false, standing: 'ruled', ruling: 'Ruled: the FSD is right, the app changes', rulingCode: 'fsd-right', by: 'Pat', on: '2026-11-18', committed: true })] });
    expect(status()).toBe('Differs');
    expect(screen.getByText('The app still has to change.')).toBeTruthy();
  });

  it('shows a review\'s finding with no check of its own, on every sentence it speaks of', () => {
    const both = finding({ fsd: `${server} ${nobody}`, sentences: [2, 3], app: ['Neither holds.'] });
    for (const at of ['S-1-b', 'S-1-c']) {
      page({ at, findings: [both] });
      expect(document.querySelector('.compare')!.textContent).toBe(`The FSD says${server} ${nobody}The app doesNeither holds.`);
      expect(fact('Checked')).toBe("An AI review compared the FSD with the app's code at f4abc65.");
      cleanup();
    }
  });

  it('says a match once, and keeps the code behind it', () => {
    page({ findings: [finding({ kind: 'agreed', standing: 'confirmed', waiting: false, app: [], ruling: 'Confirmed', by: 'Pat', on: '2026-11-18', committed: true })], list: [{ text: font, mark: 'agreed', id: 'S-1-a' }] });
    expect(status()).toBe('Agreed');
    expect(document.querySelector('.app-does')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'The code behind this' }));
    expect(screen.getByText('src/reader.ts, line 80')).toBeTruthy();
  });

  it('says when nobody checked a sentence, and how a developer can', () => {
    page({ at: 'S-1-c' });
    expect(status()).toBe('Not checked');
    expect(screen.getByText('/stangent:fsd-sentences shop --line S-1-c')).toBeTruthy();
    expect(screen.getByText('In the FSD it stands under “Readers can:”.')).toBeTruthy();
    expect(fact('Checked')).toBe('Not yet');
  });

  it('never reads an answer without a finding as settled', () => {
    const only = (c: RowSentence['check']) => page({ at: 'S-1-c', list: [{ text: nobody, mark: 'none', id: 'S-1-c', check: c }], findings: [] });
    only(check({ answer: 'cant-tell', claims: [claim({ answer: 'cant-tell', note: 'Another system does it.', evidence: [] })] }));
    expect(status()).toBe("Can't tell");
    expect(screen.getByText('Another system does it.')).toBeTruthy();
    cleanup();
    only(check({ answer: 'no-claim', why: 'A note to say it is open.', claims: [] }));
    expect(status()).toBe('Nothing to check');
    cleanup();
    only(check({ codeChanged: true }));
    expect(status()).toBe('Differs');
    expect(screen.getByText('stangent fsd rulings shop')).toBeTruthy();
    expect(fact('Checked')).toContain('The code it read has changed since.');
  });
});

describe('what is being done about it (D803)', () => {
  it('says what there is none of, and never that edge cases were looked for when they were not', () => {
    page();
    expect([fact('Edge cases'), fact('Tickets'), fact('Tests')]).toEqual(['None linked to this sentence yet', 'None yet', 'None linked to this sentence yet']);
    cleanup();
    page({ behaviours: [behaviour({})] });
    expect([fact('Edge cases'), fact('Tests')]).toEqual(['Not looked for yet', 'Set the font sizeHigh']);
  });

  it('lists a short list whole, and narrows a long one to what is still open', () => {
    const tested = (n: number) => Array.from({ length: n }, (_, i) => behaviour({ number: `6.${i}`, name: `Tested ${i}` }));
    page({ behaviours: tested(3) });
    expect(document.querySelector('.facts-bar')).toBeNull();
    cleanup();
    page({ behaviours: [behaviour({ coverage: 'none', cases: [edge({}), edge({ number: '5.1 E2', name: 'Empty', answer: 'not-needed' })] }), ...tested(5)] });
    expect([...document.querySelectorAll('.fact-name')].map((x) => x.textContent)).toEqual(['Twice at once', 'Set the font size']);
    expect(screen.getByText('6 more are hidden by the filter. Choose All to see them.')).toBeTruthy();
    // Nothing is said to be missing that the filter only hides.
    expect(fact('Tickets')).toBe('None yet');
    pick(screen.getByRole('combobox', { name: 'Show on this sentence' }), 'All');
    expect(document.querySelectorAll('.fact-item')).toHaveLength(8);
  });

  it('names a ruling\'s ticket once, with no status, and still offers one where there is none', () => {
    const ruled = finding({ waiting: false, standing: 'ruled', ruling: 'Ruled: the FSD is right, the app changes', rulingCode: 'fsd-right', by: 'Pat', on: '2026-11-18', committed: true });
    const actions: TicketActions = { pull: async () => {}, post: async () => {}, tracker: 'YouTrack', create: async () => {} };
    const ticket: LinkedTicket = { key: 'SHOP-7', title: 'Cap the font size', url: 'https://x.youtrack.cloud/issue/SHOP-7', pulled: null, entries: [{ entry: ruled.entry!, how: 'created' }], question: null, comment: null, waiting: false, posted: [] };
    page({ findings: [ruled], actions, tickets: [ticket] });
    expect(fact('Tickets')).toBe('SHOP-7 Cap the font sizeCreated from the ruling here.');
    expect(screen.getAllByRole('link', { name: 'SHOP-7' })).toHaveLength(1);
    expect(screen.queryByRole('button', { name: 'Create YouTrack ticket' })).toBeNull();
    cleanup();
    page({ findings: [ruled], actions });
    expect(screen.getByRole('button', { name: 'Create YouTrack ticket' })).toBeTruthy();
  });

  it('names another sentence that says something about this one', () => {
    page({ list: [{ ...sentences[0], check: check({ elsewhere: [{ doc: 'shop', title: 'Shop FSD', section: '9.1', quote: 'Fonts stop at 300%.', note: 'It gives another limit.' }] }) }] });
    expect(fact('Also in the FSD')).toBe('Shop FSD, 9.1: “Fonts stop at 300%.”It gives another limit.');
  });
});

it('words parts, starts and what a sentence stands under', () => {
  expect(partWords('and the URL must end with a slash.')).toBe('The URL must end with a slash');
  expect(partsSay([claim({}), claim({ answer: 'missing' }), claim({ answer: 'does' })])).toBe('Two parts of this sentence differ.');
  expect(partsSay([claim({})])).toBeNull();
  expect(startOf('Short.')).toBe('Short.');
  expect(underSays(['Each type has its own: a table with the columns A | B'])).toBe('In the FSD it stands under “Each type has its own:”, in a table with “A”, “B”.');
  expect(underSays(['a table with the columns A | B'])).toBe('In the FSD it stands in a table with “A”, “B”.');
});

describe('the code it read is prod’s (D813)', () => {
  const at = (map: TruthMapData) => {
    history.replaceState(null, '', '/truth-map?section=S-1&tab=rulings&sentence=S-1-a');
    return render(<Writes.Provider value={async () => {}}><MainView map={map} changes={null} tests={testsOf([])} tickets={[]} /></Writes.Provider>);
  };
  it('names the branch prod was read from, or says there is no prod yet', () => {
    at({ ...mapOf([finding({})]), prodRef: 'origin/main', prodBranch: 'main' });
    expect(fact('Checked')).toContain("The app's code is prod's, read from origin/main.");
    cleanup();
    at({ ...mapOf([finding({})]), prodRef: null, prodBranch: 'main' });
    expect(fact('Checked')).toContain('This project has no prod branch (main) yet, so the checked-out code was read.');
    cleanup();
    at(mapOf([finding({})]));
    expect(fact('Checked')).not.toContain('prod');
  });
});

describe('where a ticket’s change is (D816)', () => {
  const w = (env: string, on: boolean) => ({ env, branch: env === 'prod' ? 'origin/main' : `origin/${env}`, on, commit: on ? 'abc' : null });
  it('says prod when prod has it, else where it is so far, and nothing when no branch is here', () => {
    expect(whereSays([w('dev', true), w('uat', true), w('prod', true)])).toBe(' On prod.');
    expect(whereSays([w('dev', true), w('uat', true), w('prod', false)])).toBe(' On dev and uat, not on prod yet.');
    expect(whereSays([w('dev', true), w('uat', false), w('prod', false)])).toBe(' On dev, not on prod yet.');
    expect(whereSays([w('dev', false), w('prod', false)])).toBe(' No commit names it yet.');
    expect(whereSays([w('uat', true)])).toBe(' On uat; no prod branch here to say more.');
    expect(whereSays([])).toBe('');
    expect(whereSays(undefined)).toBe('');
  });
});
