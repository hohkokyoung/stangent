import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import type { Behaviour, Changes, Feature, FeatureGroup, Finding, FeatureRank, LinkedTicket, ReadingBlock, Row, TestArea, TestsData, TicketsData, TruthMapData } from './types';
import { getJson, postJson } from './api';
import { Status } from './Status';
import { FindingBox, Inline, Writes, type TicketActions } from './TruthMap';
import { AreaBody, AreaDetail, BehaviourList, CaseTickets, coverageWords, RankBox, sameAs, TestsSave, type TestAnswer } from './TestsPage';
import type { PlaceSentence, RuleOn, SectionChoice } from './Place';
import { FeatureQuestion, type Deciding } from './Features';
import { GapList } from './Gaps';
import { Blocks } from './FsdPage';
import { InPlace, sentenceOf, sentencesOf, SentenceView } from './SentencePage';
import { ChevronDown, ChevronRight, List, Search } from './icons';
import { Select } from './Select';
import { listed } from './words';

// ---- the list on the left (D723, D725, D727) ---------------------------------------------------------------------------

/** D727 (3): an area's code name in plain words: `series-detail` → "Series detail", `Kavita.Services` → "Services",
 * `Kavita.Services › ReadingLists` → "Services: Reading lists". */
export function plainArea(name: string): string {
  if (name.includes('›')) {
    const [a, ...b] = name.split('›').map((x) => x.trim());
    // The part after the colon stays in sentence case: "Services: Reading lists" reads as "Services: reading lists".
    return `${plainArea(a)}: ${words(b.join(' ')).replace(/[-_]+/g, ' ').trim()}`;
  }
  if (/^[\w]+(\.[\w]+)+$/.test(name)) return plainArea(name.slice(name.lastIndexOf('.') + 1));
  if (name.includes('-') || name.includes('_')) return capital(name.replace(/[-_]+/g, ' ').trim());
  // D734: a one-word code name reads with a capital, as the others do (`browse` → "Browse").
  return capital(name);
}
const words = (s: string) => s.replace(/(?<=[a-z0-9])(?=[A-Z])/g, ' ').toLowerCase();
const capital = (s: string) => (s ? s[0].toUpperCase() + s.slice(1) : s);

/** D778: what the list can be narrowed to: everything, whatever needs the PM, one kind of work at a time, or where the review found nothing. */
export type ListFilter = 'all' | 'needs' | Work | 'not-checked';
export type Work = 'rulings' | 'words' | 'cases';

/** One line in the list: a section of the FSD, a feature of the app the FSD has no section for (D761), or what has no place yet.
 * An area of the app is never a line (D734) and has no page (D738). What belongs where is the grouping step's answer, never this
 * page's (D761). `behaviours` of a section are the ones its own sentences link to (D754); `noSentence` the feature's others, shown
 * apart, and `parts` the parts of the app those sit in that are ranked nowhere else. On the backlog, `areas` are the parts
 * holding what is undecided or belongs nowhere. `chapter` is the heading its line sits under, `menu` the label under that. `cases`: the edge cases waiting in what the Tests tab lists. */
export type Item = {
  kind: 'section' | 'feature'; key: string; label: string; chapter: string; menu: string; need: number; notChecked: boolean; backlog: boolean; rows: Row[];
  behaviours: Behaviour[]; rank: FeatureRank | null; noSentence: Behaviour[]; areas: TestArea[]; cases: number; where: string;
  /** D762: the feature with its question and its rulings, on a line the FSD has no section for. */
  feature: Feature | null;
};

const casesIn = (list: Behaviour[]) => list.reduce((n, b) => n + b.cases.filter((c) => c.answer === null).length, 0);
/** D797: those still open: to decide, or called a real problem and not handled yet. */
const openCasesIn = (list: Behaviour[]) => list.reduce((n, b) => n + b.cases.filter((c) => c.answer !== 'not-needed').length, 0);
const behavioursOf = (i: Item) => [...i.behaviours, ...i.noSentence, ...i.areas.flatMap((a) => a.behaviours)];
const casesWaiting = (a: TestArea) => casesIn(a.behaviours);
const nothingElse = { behaviours: [] as Behaviour[], rank: null, noSentence: [] as Behaviour[], areas: [] as TestArea[], menu: '', where: '', feature: null as Feature | null };

/** Where the app has a feature of its own, as its own menu says it: "Settings, under Account". */
const whereOf = (g: Pick<FeatureGroup, 'screen' | 'menu'>) => (g.screen ? (g.menu ? `${g.screen}, under ${g.menu}` : g.screen) : '');

/** The list's lines in order: the FSD's chapters and sections, the features the FSD has no section for, then the rest. */
export function listItems(map: TruthMapData, tests: TestsData | null): Item[] {
  const out: Item[] = [];
  const all = (tests?.areas ?? []).flatMap((a) => a.behaviours);
  const linkedHere = (b: Behaviour) => (b.sections ?? []).filter((s) => s.doc === map.doc);
  const groups = tests?.groups ?? [];
  const inGroup = (g: FeatureGroup | undefined) => (g ? all.filter((b) => b.group === g.id) : []);
  for (const c of map.chapters) {
    if (c.extra) continue;
    const chapter = c.rows.length > 1 ? [c.number, c.title].filter(Boolean).join(' ') : '';
    for (const r of c.rows) {
      const behaviours = all.filter((b) => linkedHere(b).some((s) => s.section === r.key));
      const noSentence = inGroup(groups.find((g) => g.doc === map.doc && g.section === r.key)).filter((b) => linkedHere(b).length === 0);
      out.push({
        ...nothingElse, kind: 'section', key: r.key, label: [r.number, r.title].filter(Boolean).join(' '), chapter, need: r.need ?? 0,
        notChecked: r.sectionStatus === 'not-checked', backlog: false, rows: [r],
        behaviours, rank: tests?.sections?.find((s) => s.doc === map.doc && s.section === r.key) ?? null,
        noSentence, cases: casesIn(behaviours) + casesIn(noSentence),
      });
    }
  }
  // D762: the features with their rulings; from the tests' list alone when the truth map has none to give.
  const listed = map.features ?? groups.filter((g) => !g.section);
  for (const g of listed) {
    const noSentence = all.filter((b) => b.group === g.id);
    const feature = 'row' in g ? g : null;
    out.push({ ...nothingElse, kind: 'feature', key: g.id, label: g.part ? plainArea(g.title) : g.title, chapter: g.screen || 'Other parts of the app', menu: (g.screen && g.menu) || '', where: whereOf(g), need: feature?.row.need ?? 0, notChecked: false,
      backlog: false, rows: feature ? [feature.row] : [], feature, rank: groups.find((x) => x.id === g.id)?.rank ?? null, noSentence, cases: casesIn(noSentence) });
  }
  // What is left of each part: a part whose every behaviour has a place isn't listed; shared code, which has none, is.
  const areas = (tests?.areas ?? []).map((a) => {
    const rest = a.behaviours.filter((b) => !b.group && linkedHere(b).length === 0);
    return rest.length === a.behaviours.length ? a : { ...a, ...a.left, behaviours: rest };
  }).filter((a, i) => a.behaviours.length > 0 || tests!.areas[i].behaviours.length === 0);
  const cases = areas.reduce((n, a) => n + casesWaiting(a), 0);
  const extra = map.chapters.filter((c) => c.extra);
  const none = extra.find((c) => c.rows.some((r) => r.backlog));
  const backlogRows = none?.rows ?? [];
  if (backlogRows.length > 0 || areas.length > 0)
    out.push({ ...nothingElse, kind: 'section', key: backlogRows[0]?.key ?? 'not-in-any-section', label: map.features ? 'What belongs to no feature' : 'What the app does that no section says', chapter: '',
      need: backlogRows.reduce((n, r) => n + (r.need ?? 0), 0), notChecked: false, backlog: true, rows: backlogRows, areas, cases });
  const scope = extra.find((c) => c !== none);
  if (scope && scope.rows.length > 0)
    out.push({ ...nothingElse, kind: 'section', key: 'not-in-scope', label: 'Pages the FSD leaves out', chapter: '', need: 0, notChecked: false, backlog: false, rows: scope.rows, cases: 0 });
  return out;
}

/** An old link to a part of the app (`?area=5`): the line whose Tests tab lists it, else the first section holding one of its
 * behaviours, else where they look like they belong. */
function holdingArea(items: Item[], tests: TestsData | null, number: string): Item | undefined {
  const its = new Set(tests?.areas.find((a) => a.number === number)?.behaviours ?? []);
  return items.find((i) => i.areas.some((a) => a.number === number)) ?? items.find((i) => i.behaviours.some((b) => its.has(b)))
    ?? items.find((i) => i.noSentence.some((b) => its.has(b)));
}

/** The FSD's sections a sentence can go in, in order. */
export function sectionChoices(map: TruthMapData): SectionChoice[] {
  return map.chapters.filter((c) => !c.extra).flatMap((c) => c.rows.map((r) => ({ id: r.key, label: [r.number, r.title].filter(Boolean).join(' ') })));
}

/** What waits on the PM on a line: rulings and words owed (never the backlog's, D727 (5)), plus the edge cases waiting in
 * what its Tests tab lists (D734, D754). */
export const waitingOn = (i: Item) => (i.backlog ? 0 : i.need) + i.cases;

/** D778: the same number by the kind of work it is: a ruling to give (a whole feature's question too), a sentence the FSD still
 * needs, an edge case. The edge cases already called real problems count here and not in `waitingOn`: they wait on a fix (D797). */
export function workOn(i: Item, work: Work): number {
  if (work === 'cases') return openCasesIn(behavioursOf(i));
  if (i.backlog) return 0;
  const words = Math.min(i.need, i.rows.flatMap((r) => r.findings).filter((f) => !f.waiting && f.needsWords).length);
  return work === 'words' ? words : i.need - words;
}
const isWork = (f: ListFilter): f is Work => f === 'rulings' || f === 'words' || f === 'cases';
/** What a line's number counts under a filter. */
const countUnder = (i: Item, filter: ListFilter) => (isWork(filter) ? workOn(i, filter) : waitingOn(i));

/** D797: how many things a choice leaves, over the whole list; a behaviour two sections link to counts once. The choices that aren't about
 * things waiting have no number: theirs would count sections. */
export function totalOf(items: Item[], filter: ListFilter): number | undefined {
  const once = [...new Set(items.flatMap(behavioursOf))];
  if (filter === 'cases') return openCasesIn(once);
  const work = (w: Work) => items.reduce((n, i) => n + workOn(i, w), 0);
  if (filter === 'needs') return work('rulings') + work('words') + casesIn(once);
  return isWork(filter) ? work(filter) : undefined;
}

/** The filter's choices in the PM's words, a short one for its button, and what Previous and Next go to. */
const filters: Record<ListFilter, { label: string; short?: string; step: string }> = {
  all: { label: 'All', step: '' },
  needs: { label: 'Needs you', step: ' that needs you' },
  rulings: { label: 'Rulings to give', short: 'Rulings', step: ' with a ruling to give' },
  words: { label: 'Sentences to write', short: 'Sentences', step: ' with a sentence to write' },
  cases: { label: 'Edge cases', step: ' with an edge case' },
  'not-checked': { label: 'Nothing found', step: '' },
};

/** D727 (1): what "Needs you" counts: a line with something waiting on the PM. */
export const needsYou = (i: Item) => waitingOn(i) > 0;

export function keepItem(i: Item, filter: ListFilter): boolean {
  if (filter === 'needs') return needsYou(i);
  if (filter === 'not-checked') return i.notChecked;
  if (isWork(filter)) return workOn(i, filter) > 0;
  return true;
}

/** Search (D719): a section by its number, title or words, or by what its Tests tab lists (a behaviour, its screen, or a part of
 * the app, D734); a ticket by its key or title, landing on the sections it is linked to. */
export function searchItems(items: Item[], query: string, tickets: LinkedTicket[]): Item[] {
  const q = query.trim().toLowerCase();
  if (!q) return items;
  const ticketEntries = new Set(tickets.filter((t) => t.key.toLowerCase().includes(q) || (t.title ?? '').toLowerCase().includes(q)).flatMap((t) => t.entries.map((e) => e.entry)));
  return items.filter((i) => {
    if (i.label.toLowerCase().includes(q)) return true;
    const says = (b: Behaviour) => b.screen.toLowerCase().includes(q) || b.name.toLowerCase().includes(q);
    if (i.behaviours.some(says) || i.noSentence.some(says)) return true;
    if (i.areas.some((area) => plainArea(area.name).toLowerCase().includes(q) || area.name.toLowerCase().includes(q) || area.behaviours.some(says))) return true;
    return i.rows.some((r) => (r.sentences ?? []).some((s) => s.text.toLowerCase().includes(q)) || r.findings.some((f) => (f.entry && ticketEntries.has(f.entry)) || (f.fsd ?? '').toLowerCase().includes(q)));
  });
}

const spell = ['no', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten'];
const num = (n: number) => (n < spell.length ? spell[n] : String(n));

// ---- the page --------------------------------------------------------------------------------------------------------

/** `area`: a part of the app to show opened on the Tests tab (D738: an old `?area=N` link, or an opened row). */
/** `sentence`: the one whose own page is open (D803), over its section's. */
type Selection = { item: string | null; tab: Tab; area?: string | null; sentence?: string | null };
export type Tab = 'text' | 'rulings' | 'tests' | 'tickets';
const tabs: [Tab, string][] = [['text', 'The text'], ['rulings', 'Rulings'], ['tests', 'Tests'], ['tickets', 'Tickets']];

function readSelection(): Selection {
  const p = new URLSearchParams(location.search);
  const t = p.get('tab') as Tab | null;
  // D738: an old link to an area's page opens the section that lists it, on its Tests tab, with the area open.
  if (!p.get('section') && p.get('area')) return { item: null, tab: 'tests', area: p.get('area') };
  return { item: p.get('section'), tab: t && tabs.some(([k]) => k === t) ? t : 'rulings', area: p.get('area'), sentence: p.get('sentence') };
}

/** The address of a section's tab, or of one of its sentences. */
function addressOf(s: Selection): string {
  const p = new URLSearchParams(location.search);
  for (const k of ['section', 'area', 'tab', 'open', 'filter', 'from', 'sentence']) p.delete(k);
  if (s.item) { p.set('section', s.item); p.set('tab', s.tab); if (s.sentence) p.set('sentence', s.sentence); }
  return `/truth-map${p.toString() ? `?${p}` : ''}`;
}

function writeSelection(s: Selection, push: boolean) {
  const url = addressOf(s);
  if (push) history.pushState(null, '', url);
  else history.replaceState(null, '', url);
}

/** Everything the main page reads, loaded again after every write. */
export function useMainData(doc: string) {
  const [map, setMap] = useState<TruthMapData | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [changes, setChanges] = useState<Changes | null>(null);
  const [tests, setTests] = useState<TestsData | null>(null);
  const [testsNote, setTestsNote] = useState<string | null>(null);
  const [tickets, setTickets] = useState<LinkedTicket[]>([]);
  const reload = useCallback(async () => {
    const [m, c, t, k] = await Promise.allSettled([
      getJson<TruthMapData>(`/api/truth-map/${encodeURIComponent(doc)}`),
      getJson<Changes>(`/api/changes/${encodeURIComponent(doc)}`),
      getJson<TestsData>('/api/tests'),
      getJson<TicketsData>(`/api/tickets/${encodeURIComponent(doc)}`),
    ]);
    if (m.status === 'fulfilled') { setMap(m.value); setError(null); } else setError((m.reason as Error).message);
    if (c.status === 'fulfilled') setChanges(c.value);
    if (t.status === 'fulfilled') { setTests(t.value); setTestsNote(null); } else setTestsNote((t.reason as Error).message);
    if (k.status === 'fulfilled') setTickets(k.value.tickets);
  }, [doc]);
  useEffect(() => { reload(); }, [reload]);
  return { map, error, changes, tests, testsNote, tickets, reload };
}

/** D719, D723–D729, D734: the dashboard's one main page: the FSD's sections on the left, the picked one on the right; a part
 * of the app opens there from a Tests tab. The page decides nothing (D18): every status and count comes from the server. */
export function MainPage({ doc, data }: { doc: string; data: ReturnType<typeof useMainData> }) {
  const { map, error, changes, tests, testsNote, tickets, reload } = data;
  // The main page's pane has no padding of its own (its list and section bring theirs): a message alone sits in the same
  // padded column a section does, so reading and failing keep the page's margin.
  if (error) return <div className="detail"><Message title="Truth map" text={`The truth map couldn't be read: ${error}`} alert /></div>;
  if (!map) return <div className="detail"><Message title="Truth map" text="Reading the truth map…" /></div>;
  const answer = async (questions: number[], a: string | null, words?: string, takeOut?: boolean, section?: string) => {
    await postJson(`/api/rule/${encodeURIComponent(doc)}`, { questions, answer: a, words, takeOut, section, mapId: map.mapId });
    await reload();
  };
  const testAnswer: TestAnswer = async (number, call, note) => {
    await postJson('/api/tests/answer', { number, call, note: note ?? null, mapId: tests?.mapId });
    await reload();
  };
  const createTicket = async (key: string) => {
    const made = await postJson<{ notCommitted?: string }>('/api/edge-cases/ticket', { key });
    await reload();
    if (made.notCommitted) throw new Error(made.notCommitted);
  };
  const place: PlaceSentence = async (flow, section, words) => {
    const done = await postJson<{ summary: string; written: { how: string }[] }>(`/api/place/${encodeURIComponent(doc)}`, { flow, section, words, mapId: tests?.mapId });
    await reload();
    return done.written.some((w) => w.how === 'linked') ? done.summary : undefined;
  };
  const ruleOn: RuleOn = async (on, answer) => {
    await postJson(`/api/rule-on/${encodeURIComponent(doc)}`, { on, answer, mapId: tests?.mapId });
    await reload();
  };
  const actions: TicketActions = {
    pull: async (key) => { await postJson('/api/ticket-pull', { key }); await reload(); },
    post: async (key, entry) => { await postJson(`/api/ticket-post/${encodeURIComponent(doc)}`, { key, entry }); await reload(); },
    tracker: tests?.tracker ?? null,
    create: async (entry) => {
      const made = await postJson<{ notCommitted?: string }>(`/api/ruling-ticket/${encodeURIComponent(doc)}`, { entry });
      await reload();
      if (made.notCommitted) throw new Error(made.notCommitted);
    },
  };
  return (
    <Writes.Provider value={answer}><CaseTickets.Provider value={{ tracker: tests?.tracker ?? null, create: createTicket }}>
      <MainView map={map} changes={changes} tests={tests} testsNote={testsNote} tickets={tickets} actions={actions} onTestAnswer={testAnswer}
        onTestsSaved={reload} onPlace={place} onRuleOn={ruleOn} />
    </CaseTickets.Provider></Writes.Provider>
  );
}

export function MainView({ map, changes, tests, testsNote = null, tickets, actions, onTestAnswer, onTestsSaved, onPlace, onRuleOn }: {
  map: TruthMapData;
  changes: Changes | null;
  tests: TestsData | null;
  testsNote?: string | null;
  tickets: LinkedTicket[];
  actions?: TicketActions;
  onTestAnswer?: TestAnswer;
  onTestsSaved?: () => Promise<void>;
  onPlace?: PlaceSentence;
  onRuleOn?: RuleOn;
}) {
  const items = useMemo(() => listItems(map, tests), [map, tests]);
  const [sel, setSel] = useState<Selection>(readSelection);
  const [filter, setFilter] = useState<ListFilter>('all');
  const [query, setQuery] = useState('');
  const detail = useRef<HTMLDivElement>(null);
  // D759: said once, until the PM goes to another section: their sentence was there already, so none was added.
  const [notice, setNotice] = useState<string | null>(null);
  const place: PlaceSentence | undefined = onPlace && (async (flow, section, words) => { setNotice((await onPlace(flow, section, words)) || null); });
  useEffect(() => {
    const back = () => setSel(readSelection());
    addEventListener('popstate', back);
    return () => removeEventListener('popstate', back);
  }, []);

  // The page opens on the first thing that needs the PM, else the first section (D718: the page the dashboard opens on).
  const current = items.find((i) => i.key === sel.item)
    ?? (sel.area ? holdingArea(items, tests, sel.area) : undefined)
    ?? items.find(needsYou) ?? items[0];
  useEffect(() => {
    if (current && current.key !== sel.item) writeSelection({ item: current.key, tab: sel.tab }, false);
  }, [current, sel]);
  const pick = (key: string, tab: Tab = sel.tab, sentence: string | null = null) => {
    setNotice(null);
    const next = { item: key, tab, sentence };
    setSel(next);
    writeSelection(next, true);
    detail.current?.scrollTo?.({ top: 0 });
    window.scrollTo?.({ top: 0 });
    requestAnimationFrame(() => {
      detail.current?.querySelector<HTMLElement>('h1')?.focus({ preventScroll: true });
    });
  };

  // D803: one sentence's own page, over its section's; an address whose words have changed since shows the section, and says so.
  const open = (s: { id?: string | null }, tab?: Tab) => ({ href: addressOf({ item: current!.key, tab: tab ?? sel.tab, sentence: s.id }), go: () => pick(current!.key, tab ?? sel.tab, s.id) });
  const sentences = current && current.key === sel.item ? sentencesOf(current.rows) : [];
  const on = sel.sentence ? sentences.findIndex((s) => s.id === sel.sentence) : -1;
  const near = (s: (typeof sentences)[number] | undefined) => s && { s, ...open(s) };

  const shown = searchItems(items.filter((i) => keepItem(i, filter)), query, tickets);
  // D727 (7): Previous / Next follow the list's filter.
  const order = items.filter((i) => keepItem(i, filter));
  // D778: from where the PM is, though the picked place just left the list (its last one was answered), then round to the first.
  const at = current ? items.indexOf(current) : -1;
  const prev = order.filter((i) => items.indexOf(i) < at).at(-1) ?? null;
  const next = order.find((i) => items.indexOf(i) > at) ?? (current && !order.includes(current) ? order[0] ?? null : null);
  // D778: a kind of work opens where it is done, at the first place that has some unless this one does.
  const narrow = (f: ListFilter) => {
    setFilter(f);
    const tab: Tab = f === 'cases' ? 'tests' : f === 'rulings' || f === 'words' ? 'rulings' : sel.tab;
    const to = current && keepItem(current, f) ? current : items.find((i) => keepItem(i, f)) ?? current;
    if (!to || to.key === current?.key && tab === sel.tab) return;
    setNotice(null);
    setSel({ item: to.key, tab });
    writeSelection({ item: to.key, tab }, true);
  };
  const unsaved = changes?.unsavedAnswers ?? 0;
  const other = (changes?.files.length ?? 0) > 0;
  // D760: rulings saved earlier whose new sentence never went into the FSD: Save puts it in.
  const toWrite = changes?.words.own ?? 0;

  return (
    <div className="split">
      <Contents items={items} shown={shown} current={current?.key ?? null} page={on < 0 ? null : sel.sentence} filter={filter} setFilter={narrow}
        query={query} setQuery={setQuery} onPick={(k) => pick(k)} />
      <div className="detail" ref={detail}>
        {!current ? (
          <Message title="Truth map" text="This FSD has no sections yet." />
        ) : on >= 0 ? (
          <SentenceView key={sel.sentence} s={sentences[on]} row={current.rows.find((r) => r.sentences?.some((s) => s.id === sel.sentence))!} section={current.label}
            map={map} tests={tests} testsNote={testsNote} tickets={tickets} actions={actions} back={open({})} testsTab={open({}, 'tests')}
            near={{ prev: near(sentences[on - 1]), next: near(sentences[on + 1]) }} />
        ) : (<>
          {sel.sentence && <p className="note" role="status">That sentence isn't in the FSD in those words any more. This is the section it was in.</p>}
          <SectionView key={current.key} item={current} map={map} tests={tests} testsNote={testsNote} tickets={tickets} actions={actions}
            tab={sel.item === current.key || !sel.area ? sel.tab : 'tests'} openArea={sel.area ?? null}
            onTab={(t) => { setSel({ item: current.key, tab: t }); writeSelection({ item: current.key, tab: t }, false); }}
            onTestAnswer={onTestAnswer} onTestsSaved={onTestsSaved} onPlace={place} onRuleOn={onRuleOn} openSentence={open} />
        </>)}
        {on < 0 && <nav className="prev-next" aria-label="Sections">
          {prev ? <button type="button" className="link-button" onClick={() => pick(prev.key)}>Previous{filters[filter].step}: {prev.label}</button> : <span />}
          {next && <button type="button" className="link-button" onClick={() => pick(next.key)}>Next{filters[filter].step}: {next.label}</button>}
        </nav>}
        {(unsaved > 0 || other || notice || toWrite > 0) && (
          <div className="save-bar" role="region" aria-label="Not saved yet">
            {notice && <p className="save-said" role="status">{notice}</p>}
            {unsaved === 0 && !other && toWrite > 0 ? (
              <span>
                <strong>{toWrite === 1 ? '1 ruling isn\'t in the FSD yet.' : `${toWrite} rulings aren't in the FSD yet.`}</strong>{' '}
                Saving puts {toWrite === 1 ? 'it' : 'them'} in.
              </span>
            ) : <span>
              <strong>{unsaved === 0 ? "The FSD's changes are" : unsaved === 1 ? '1 answer is' : `${unsaved} answers are`} not saved yet.</strong>{' '}
              They count once saved.
            </span>}
            <a className="button button-primary" href={`/save?doc=${encodeURIComponent(map.doc)}`}>Review and save</a>
          </div>
        )}
      </div>
    </div>
  );
}

function Contents({ items, shown, current, page, filter, setFilter, query, setQuery, onPick }: {
  items: Item[]; shown: Item[]; current: string | null; /** The sentence whose page is open: its title is another. */ page?: string | null; filter: ListFilter; setFilter: (f: ListFilter) => void;
  query: string; setQuery: (q: string) => void; onPick: (key: string) => void;
}) {
  const [folded, setFolded] = useState(true);
  const here = items.find((i) => i.key === current);
  const narrowed = query.trim() !== '' || filter !== 'all';
  const goTo = (k: string) => { setFolded(true); onPick(k); };
  // D788, on a narrow screen: the bar stays at the top, and says which section this is only once its title has scrolled away.
  const [titleGone, setTitleGone] = useState(false);
  const toggle = useRef<HTMLButtonElement>(null);
  const body = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const title = document.getElementById('section-title');
    if (!title || typeof IntersectionObserver === 'undefined') return;
    const seen = new IntersectionObserver(([e]) => setTitleGone(!e.isIntersecting && e.boundingClientRect.top < 100), { rootMargin: '-52px 0px 0px 0px' });
    seen.observe(title);
    return () => seen.disconnect();
  }, [current, page]);
  // Open, the list fills what is left of the screen under the bar and starts at the section picked.
  useLayoutEffect(() => {
    if (folded) return;
    const fit = () => { if (toggle.current && body.current) body.current.style.setProperty('--room', `${innerHeight - toggle.current.getBoundingClientRect().bottom}px`); };
    fit();
    const b = body.current, picked = b?.querySelector<HTMLElement>('[aria-current="true"]');
    if (b && picked) b.scrollTop += picked.getBoundingClientRect().top - b.getBoundingClientRect().top - b.clientHeight / 2;
    const close = (e: globalThis.KeyboardEvent) => { if (e.key === 'Escape' && !e.defaultPrevented) { setFolded(true); toggle.current?.focus(); } };
    addEventListener('resize', fit);
    addEventListener('keydown', close);
    return () => { removeEventListener('resize', fit); removeEventListener('keydown', close); };
  }, [folded]);
  return (
    <nav className="pane" aria-label="Contents">
      {/* Below desktop width the list folds under one bar, so the picked section comes first. */}
      <button type="button" ref={toggle} className="pane-toggle" aria-label={here ? `Contents, now ${here.label}` : 'Contents'} aria-expanded={!folded} aria-controls="pane-body" onClick={() => setFolded(!folded)}>
        <List />
        <span className="pane-here">{folded && titleGone && here ? here.label : 'Contents'}</span>
        <ChevronDown className={folded ? 'chevron-down' : 'chevron-down open'} />
      </button>
      <div id="pane-body" ref={body} className={folded ? 'pane-body' : 'pane-body open'}>
      <div className="pane-top">
        {/* D778: one box: what to find on the left, what to show on the right. */}
        <div className="find">
          <label className="search">
            <Search />
            <span className="visually-hidden">Find a section, a part of the app, a screen or a ticket</span>
            <input type="search" placeholder="Section, screen or ticket" value={query} onChange={(e) => setQuery(e.target.value)} />
          </label>
          <Select id="show-places" prefix="Show" says="Show in the list" value={filter} onPick={setFilter}
            choices={(Object.keys(filters) as ListFilter[]).map((f) => ({ value: f, label: filters[f].label, short: filters[f].short, count: totalOf(items, f) }))} />
        </div>
      </div>
      <PaneList items={shown} current={current} onPick={goTo} openAll={narrowed} countOf={(i) => countUnder(i, filter)} empty={query.trim() ? 'Nothing matches.' : 'Nothing left here.'} />
      </div>
    </nav>
  );
}

/** The list as one tree (D762, D765): each chapter of the FSD, then each screen the app has features on that the FSD has no section
 * for, a heading that folds, its lines set in under it. A folded heading says how much waits under it; the one
 * holding the picked line is never folded, nor any while the list is searched or filtered. The FSD's start open, the others folded. */
function PaneList({ items, current, onPick, openAll, countOf, empty }: { items: Item[]; current: string | null; onPick: (key: string) => void; openAll: boolean; countOf: (i: Item) => number; empty: string }) {
  const [turned, setTurned] = useState<Record<string, boolean>>({});
  if (items.length === 0) return <p className="pane-empty">{empty}</p>;
  // Runs of lines under one heading; a chapter that is one section is a line of its own.
  const runs = runsOf(items, (a, b) => a.chapter !== '' && a.chapter === b.chapter && a.kind === b.kind);
  return (
    <ul className="pane-list">
      {runs.map((run) => {
        const { chapter, kind, key } = run[0];
        if (!chapter) return <li key={key}><PaneLink item={run[0]} count={countOf(run[0])} current={current === key} onPick={onPick} /></li>;
        const name = `${kind} ${chapter}`;
        const open = openAll || (turned[name] ?? (kind === 'section' || run.some((i) => i.key === current)));
        const waits = run.reduce((sum, i) => sum + countOf(i), 0);
        const id = `pane-${name}`.replace(/[^0-9a-zA-Z-]+/g, '-');
        const links = (list: Item[]) => list.map((i) => <li key={i.key}><PaneLink item={i} count={countOf(i)} current={current === i.key} onPick={onPick} /></li>);
        return (
          <li key={name}>
            <button type="button" className="pane-chapter" aria-expanded={open} aria-controls={open ? id : undefined} onClick={() => setTurned({ ...turned, [name]: !open })}>
              <ChevronRight className={open ? 'chevron open' : 'chevron'} />
              <span className="pane-label">{chapter}</span>
              {!open && waits > 0 && <span className="pane-count" aria-label={`${waits} waiting on you under it`}>{waits}</span>}
            </button>
            {open && (
              <ul className="pane-sub" id={id}>
                {runsOf(run, (a, b) => a.menu === b.menu).map((part) => !part[0].menu ? links(part) : (
                  <li key={part[0].menu}>
                    <p className="pane-menu" id={`${id}-${part[0].key}`}>{part[0].menu}</p>
                    <ul className="pane-part" aria-labelledby={`${id}-${part[0].key}`}>{links(part)}</ul>
                  </li>
                ))}
              </ul>
            )}
          </li>
        );
      })}
    </ul>
  );
}

/** Neighbours that belong together, in the list's order. */
function runsOf(items: Item[], together: (a: Item, b: Item) => boolean): Item[][] {
  const runs: Item[][] = [];
  for (const i of items) {
    const last = runs[runs.length - 1];
    if (last && together(last[0], i)) last.push(i);
    else runs.push([i]);
  }
  return runs;
}

function PaneLink({ item, count, current, onPick }: { item: Item; count: number; current: boolean; onPick: (k: string) => void }) {
  const backlog = item.kind === 'section' && item.backlog;
  return (
    <button type="button" className="pane-item" aria-current={current ? 'true' : undefined} onClick={() => onPick(item.key)}>
      <span className="pane-label">{item.label}</span>
      {count > 0 ? (
        <span className="pane-count" aria-label={`${count} waiting on you`}>{count}</span>
      ) : backlog && item.need > 0 ? (
        <span className="pane-count backlog" aria-label={`${item.need} to place in the FSD later`}>{item.need}</span>
      ) : null}
    </button>
  );
}

// ---- a section ---------------------------------------------------------------------------------------------------------

/** The backlog's line (D727 (5)): how many things no section says, and how many of them still wait for a sentence. */
export function backlogSays(rows: Row[]): string {
  const all = rows.flatMap((r) => r.findings);
  const owed = all.filter((f) => f.needsWords).length;
  const waiting = all.filter((f) => f.waiting).length;
  const lead = `${capital(num(all.length))} ${all.length === 1 ? 'thing' : 'things'} the app does that no section of the FSD says.`;
  const rest = [owed ? `${num(owed)} ${owed === 1 ? 'was' : 'were'} kept and ${owed === 1 ? 'waits' : 'wait'} for a sentence in the FSD` : '',
    waiting ? `${num(waiting)} ${waiting === 1 ? 'needs' : 'need'} your ruling` : ''].filter(Boolean);
  return rest.length ? `${lead} ${capital(rest.join('; '))}.` : lead;
}

/** D754, D761: the findings above are what the review listed; its tests list every behaviour with no place, so the two counts
 * differ: said, so a PM adding them up isn't left wondering. */
export function leftoverSays(i: Item): string {
  const all = i.areas.flatMap((a) => a.behaviours);
  const nowhere = all.filter((b) => b.grouped).length;
  if (all.length === 0) return '';
  return ` Tests lists what has no feature: ${all.length - nowhere > 0 ? `${howMany(all.length - nowhere)} not placed yet` : ''}${nowhere > 0 && nowhere < all.length ? ' and ' : ''}${nowhere > 0 ? `${howMany(nowhere)} that belong${nowhere === 1 ? 's' : ''} nowhere` : ''}.`;
}

/** The group a list is in when nothing in it waits or was answered (D764). */
const notInFsd = 'Not in the FSD';
const needsYouFinding = (f: Finding) => f.waiting || f.needsWords || f.committed === false;
const findingGroup = (f: Finding) => (needsYouFinding(f) ? 'Needs you' : f.kind === 'agreed' ? 'Agreed' : f.kind === 'not-a-match' ? 'Not a match' : f.ruling.startsWith('Not in scope') ? 'Out of scope' : 'Ruled');

/** D724: the line under a section's title: what waits on the PM, in words, then where the rest stands. */
export function sectionSays(rows: Row[], waitingTickets: number, cases = 0): string {
  const findings = rows.flatMap((r) => r.findings);
  const rulings = findings.filter((f) => f.waiting).length;
  const old = findings.filter((f) => f.oldWords === 'owed').length;
  const words = findings.filter((f) => !f.waiting && f.needsWords).length - old;
  const sentences = rows.flatMap((r) => r.sentences ?? []);
  const parts: string[] = [];
  if (rulings) parts.push(rulings === 1 ? 'a ruling' : `${num(rulings)} rulings`);
  if (words) parts.push(words === 1 ? 'one thing the FSD doesn\'t say yet' : `${num(words)} things the FSD doesn't say yet`);
  if (old) parts.push(old === 1 ? 'a sentence to change in the FSD' : `${num(old)} sentences to change in the FSD`);
  const lead = parts.length === 0 ? (cases > 0 ? 'No ruling waits on you here.' : 'Nothing waits on you here.') : `${capital(listed(parts))} ${rulings + words + old === 1 ? 'waits' : 'wait'} on you${waitingTickets ? `; a ticket asks ${waitingTickets === 1 ? 'one of them' : 'some of them'} too` : ''}.`;
  if (rows.length === 1 && rows[0].sectionStatus === 'not-checked') return 'The review said nothing about this section, so it may or may not match the app.';
  if (sentences.length === 0) return lead;
  const settled = sentences.filter((s) => s.mark !== 'none' && s.mark !== 'needs-you').length;
  if (sentences.length === 1) return `${lead} Its one sentence ${settled ? 'is settled' : sentences[0].mark === 'none' ? 'has no finding' : old ? 'still has the old words' : 'needs your ruling'}.`;
  const none = sentences.filter((s) => s.mark === 'none').length;
  const rest = [settled ? `${num(settled)} ${settled === 1 ? 'is' : 'are'} settled` : '', none ? `${num(none)} ${none === 1 ? 'has' : 'have'} no finding` : ''].filter(Boolean);
  return `${lead} Of the ${num(sentences.length)} sentences, ${rest.join(' and ') || 'none is settled yet'}.`;
}

/** `count`: how many things waiting it stands for, when not one (a list whose rows are each answered on their own). */
/** `half`: a heading its items sit under, said once above the first one shown (D755). */
type Half = { title: string; says: string };
/** `always`: shown whole whatever the "Show" filter says, in its own place (a feature's question on top, D762). `holds`, `only`: for a list,
 * the group of each of its rows, and the list with one group's rows alone, so the filter narrows its rows as it does boxes (D785, D790). */
type TabItem = { id: string; group: string; waiting: boolean; count?: number; node: ReactNode; bare?: boolean; half?: Half; always?: boolean; holds?: string[]; only?: (group: string) => ReactNode };

function SectionView({ item, map, tests, testsNote, tickets, actions, tab, openArea, onTab, onTestAnswer, onTestsSaved, onPlace, onRuleOn, openSentence }: {
  item: Item; map: TruthMapData; tests: TestsData | null; testsNote: string | null; tickets: LinkedTicket[];
  actions?: TicketActions; tab: Tab; openArea: string | null; onTab: (t: Tab) => void; onTestAnswer?: TestAnswer; onTestsSaved?: () => Promise<void>;
  onPlace?: PlaceSentence; onRuleOn?: RuleOn; openSentence: (s: { id?: string | null }, tab?: Tab) => { href: string; go: () => void };
}) {
  const rows = item.rows;
  const findings = rows.flatMap((r) => r.findings);
  const entries = new Set([...findings, ...(item.feature ? [item.feature.question] : [])].map((f) => f.entry).filter(Boolean) as string[]);
  const linked = tickets.filter((t) => t.entries.some((e) => entries.has(e.entry)) || (item.backlog && t.notCovered));
  const waitingTickets = linked.filter((t) => t.waiting);
  const title = item.label;

  // D733: The text is the section clean, laid out as the FSD page lays it out: no dot, no word, no filter. Its standing is
  // in Rulings.
  // A server older than D733 sends no layout: its sentences, one bullet each, rather than an empty tab.
  const blocks = rows.flatMap((r): ReadingBlock[] => r.blocks ?? (r.sentences?.length ? [{ kind: 'sentences', sentences: r.sentences.map((s) => s.text) }] : []));
  // D803: each sentence is a link to its own page, with no mark on it (D733).
  const pages = new Map(sentencesOf(rows).map((s) => [s.text, s]));
  const opens = { texts: [...pages.keys()], link: (words: string, show = words) => <InPlace {...openSentence(pages.get(words)!)} className="sentence-link"><Inline text={show} /></InPlace> };
  const textItems: TabItem[] = blocks.length === 0 ? [] : [{
    id: 'text', group: 'The text', waiting: false,
    node: <div className="fsd section-text"><Blocks blocks={blocks} opens={opens} /></div>,
  }];
  const answerTest = onTestAnswer ?? (async () => {});
  const choices = sectionChoices(map);
  // D762: every decision is made here, never on the Tests tab: the feature's one question first, then what the FSD doesn't mention.
  const deciding: Deciding | undefined = onPlace && onRuleOn && { sections: choices, onPlace, onRule: onRuleOn };
  const ruledOn = new Set(findings.flatMap((f) => f.flows ?? []));
  const notSaid = (item.backlog ? item.areas.flatMap((a) => a.behaviours) : item.noSentence).filter((b) => b.id && !ruledOn.has(b.id));
  // Rulings: what waits first, then the rest in the FSD's order (D726); what the FSD doesn't mention is one list (D764); pages
  // left out of scope under their page.
  const gapGroup = (f: Finding) => (f.follows && !needsYouFinding(f) ? notInFsd : findingGroup(f));
  const gapsOf = (gaps: Finding[], others: Behaviour[], id: string): TabItem[] => gaps.length + others.length === 0 ? [] : [{
    id, group: notInFsd, holds: [...gaps.map(gapGroup), ...others.map(() => notInFsd)],
    waiting: gaps.some(needsYouFinding), count: gaps.filter(needsYouFinding).length, always: !!item.feature,
    node: gapList(gaps, others), only: (g) => gapList(gaps.filter((f) => gapGroup(f) === g), g === notInFsd ? others : []),
  }];
  const gapList = (gaps: Finding[], others: Behaviour[]) => (
    <GapList findings={gaps} behaviours={others} named={(id) => { const b = tests?.areas.flatMap((a) => a.behaviours).find((x) => x.id === id); return b && (b.shortName || b.name); }} section={item.kind === 'section' && !item.backlog ? item.key : undefined} deciding={deciding} tickets={linked} actions={actions}
      suggested={(b) => choices.filter((c) => c.id === item.key || (b.fits ?? []).some((f) => f.doc === map.doc && f.section === c.id))} />
  );
  const others = deciding ? notSaid : [];
  const openLink = (r: Row, f: Finding) => { const s = sentenceOf(r, f); return s && <InPlace {...openSentence(s)} className="open-link" label={`Open: ${s.text}`}>Open</InPlace>; };
  const rulingItems: TabItem[] = rows.flatMap((r, n) => {
    const found: TabItem[] = r.findings.filter((f) => f.kind !== 'not-in-fsd').map((f, i) => ({
      id: `${r.key}-${i}`, group: findingGroup(f), waiting: needsYouFinding(f), node: <FindingBox f={f} tickets={linked} actions={actions} open={openLink(r, f)} />,
    }));
    const its = [...found, ...gapsOf(r.findings.filter((f) => f.kind === 'not-in-fsd'), n === rows.length - 1 ? others : [], `${r.key}-gaps`)];
    if (rows.length === 1 || its.length === 0) return its;
    const [first, ...rest] = its;
    const titled = (node: ReactNode) => (
      <div className="ruling-item">
        {r.group && r.group !== rows[n - 1]?.group && <h3 className="ruling-group">{r.group}</h3>}
        <h4 className="ruling-page">{r.title}</h4>
        {node}
      </div>
    );
    const { only } = first;
    return [{ ...first, node: titled(first.node), only: only && ((g) => titled(only(g))) }, ...rest];
  });
  if (rows.length === 0) rulingItems.push(...gapsOf([], others, 'gaps'));
  if (item.feature) {
    const q = item.feature.question;
    rulingItems.unshift({ id: 'feature', group: q.waiting || q.committed === false ? 'Needs you' : 'Ruled', waiting: q.waiting || q.committed === false, count: 1, always: true,
      node: <FeatureQuestion feature={item.feature} name={item.label} where={item.where}
        covers={findings.filter((f) => f.follows).length + notSaid.length} deciding={deciding} tickets={linked} actions={actions} /> });
  }
  // D754: the behaviours this section's own sentences link to, and nothing else of their part of the app. On the backlog
  // what has no feature, by part of the app.
  const testItems: TabItem[] = item.backlog
    ? item.areas.map((a) => ({
        id: a.number, half: noPlaceHalf, group: casesWaiting(a) > 0 ? 'Needs you' : noPlaceHalf.title, waiting: casesWaiting(a) > 0,
        node: <AreaRow area={a} startOpen={openArea === a.number} onAnswer={answerTest} />,
      }))
    : item.behaviours.length + item.noSentence.length === 0 ? [] : [{
        id: 'tests', group: item.cases > 0 ? 'Needs you' : 'Tests', waiting: item.cases > 0, count: item.cases, bare: true,
        node: <SectionTests item={item} onAnswer={answerTest} />,
      }];
  const ticketItems: TabItem[] = linked.map((t) => ({
    id: t.key, group: t.waiting ? 'Needs you' : 'Linked', waiting: t.waiting,
    node: (
      <div className="link-row">
        <span className="link-main">
          <span className="link-name">{t.key}{t.title ? `: ${t.title}` : ''}</span>
          <span className="link-why">{ticketSays(t, findings)}</span>
        </span>
        <span className="link-side">
          {t.url && <a className="inline-link" href={t.url} target="_blank" rel="noreferrer">Open in the tracker</a>}
        </span>
      </div>
    ),
  }));
  const all: Record<Tab, TabItem[]> = { text: textItems, rulings: rulingItems, tests: testItems, tickets: ticketItems };
  // Each question counts, as the list's number does: a box holding two questions answered apart waits on two answers.
  const waitingIn = (t: Tab) => (t === 'rulings' ? rulingItems.filter((x) => x.waiting).reduce((n, x) => n + (x.count ?? 1), 0)
    : t === 'tickets' ? waitingTickets.length : t === 'tests' ? item.cases : 0);
  // A section with no sentences of its own (the code no section covers, pages out of scope) opens on its rulings.
  const available = tabs.filter(([t]) => item.kind === 'feature' ? t === 'tests' || t === 'rulings' && !!item.feature || t === 'tickets' && linked.length > 0 : t === 'text' ? blocks.length > 0 || !item.backlog && item.key !== 'not-in-scope' : true);
  const shownTab = available.some(([t]) => t === tab) ? tab : available[0][0] === 'text' ? 'rulings' : available[0][0];

  return (
    <article className="section-view" aria-labelledby="section-title">
      <header className="page-header">
        <h1 id="section-title" tabIndex={-1}>{title}</h1>
        <p className="subtitle">
          {item.kind === 'feature' ? featureSays(item) : item.backlog
            ? `${backlogSays(rows)}${leftoverSays(item)}`
            : item.key === 'not-in-scope'
              ? 'Pages the FSD leaves out on purpose. Nothing here waits on you; earlier rulings are kept on record.'
              : sectionSays(rows, waitingTickets.length, item.cases)}
          {item.cases > 0 && ` ${item.cases === 1 ? 'An edge case' : `${capital(num(item.cases))} edge cases`} in its tests ${item.cases === 1 ? 'waits' : 'wait'} on you.`}
        </p>
        {map.codeChanged === true && (
          <p className="note">{map.prodRef ? <>Prod's code (<code>{map.prodRef}</code>) has changed</> : "The app's code has changed"} since the FSD was compared with it, so some rulings may be out of date until <code>stangent fsd rulings-check</code> runs again.</p>
        )}
      </header>
      <TabbedItems key={item.key} tabs={available} tab={shownTab} onTab={onTab} all={all} waitingIn={waitingIn}
        empty={{
          text: 'This section has no sentences of its own.',
          rulings: 'Nothing was found to rule on in this section.',
          tests: testsNote ? `No test map to read: ${testsNote}` : item.backlog ? 'Everything the app does is with its feature; open it from there.'
            : item.kind === 'feature' ? 'Stangent found no code here that does something a test could check.' : 'No sentence here links to anything the app does, so there are no tests to show.',
          tickets: 'No ticket pulled on this computer, and no ruling from a ticket, is linked to this section.',
        }} />
      {/* D738: the tests' own Save, once under the tab, not once per part. */}
      {shownTab === 'tests' && tests && <TestsSave data={tests} onSaved={onTestsSaved} />}
    </article>
  );
}

const noPlaceHalf: Half = { title: 'No feature yet', says: 'Code can\'t tell which feature these belong to, so they are listed by part of the app, never guessed into one.' };

/** D761: the line under the title of a feature the FSD has no section for. */
export function featureSays(i: Item): string {
  const at = i.where && ` The app has it in ${i.where}.`;
  return `Not in the FSD: no section is about this.${at}`;
}

function HalfHead({ title, says }: Half) {
  return (
    <header className="tests-group">
      <h2 className="behaviours-title">{title}</h2>
      <p className="note">{says}</p>
    </header>
  );
}

const waitSays = (n: number) => (n === 0 ? '' : n === 1 ? ' An edge case waits on you.' : ` ${n} edge cases wait on you.`);
const howMany = (n: number) => (n === 1 ? '1 behaviour' : `${n} behaviours`);

/** D754, D757, D768: a section's or a feature's tests: how well they cover it, its one rank, and its behaviours by screen. Under a section,
 * apart (D761), what belongs to it though no sentence says it: shown where the PM looks for it, counted as covered by nothing. */
function SectionTests({ item, onAnswer }: { item: Item; onAnswer: TestAnswer }) {
  const { rank, behaviours, noSentence } = item;
  const ruledAll = noSentence.find((b) => b.testMark?.feature)?.testMark;
  return (
    <div className="area-row-body only">
      {ruledAll && <p className="feature-ruled">{ruledAll.why} Its tests change when a developer takes it out, not before.</p>}
      {behaviours.length === 0 && item.kind === 'section' && <p className="note">No sentence here links to anything the app does yet.</p>}
      {rank && (item.kind === 'feature' || behaviours.length > 0) && (
        <p className="note">Tests: {coverageWords[rank.coverage]}. {rank.said}{waitSays(casesIn(item.kind === 'feature' ? noSentence : behaviours))}</p>
      )}
      {rank && <RankBox rank={rank} title={item.label} as={item.kind} behaviours={[...behaviours, ...noSentence]} onAnswer={onAnswer} />}
      {rank && behaviours.length > 0 && <AreaDetail as="section" onAnswer={onAnswer} area={{ ...rank, name: item.label, behaviours }} />}
      {noSentence.length > 0 && item.kind === 'feature' && <NoSentence behaviours={noSentence} item={item} onAnswer={onAnswer} />}
      {noSentence.length > 0 && item.kind === 'section' && (
        <section className="no-sentence" aria-labelledby="no-sentence-title">
          <header className="behaviours-head">
            <h2 className="behaviours-title" id="no-sentence-title">Not in the FSD yet</h2>
            <p className="note">
              {noSentence.length === 1 ? 'This belongs here, but no sentence says it.' : `These ${noSentence.length} things belong here, but no sentence says them.`}{' '}
              Rulings is where you say what the FSD should do about {noSentence.length === 1 ? 'it' : 'them'}.{waitSays(casesIn(noSentence))}
            </p>
          </header>
          <NoSentence behaviours={noSentence} item={item} onAnswer={onAnswer} />
        </section>
      )}
    </div>
  );
}

function OpenRow({ id, title, why, waits, side, startOpen = false, children }: {
  id: string; title: string; why: string; waits: number; side?: ReactNode; startOpen?: boolean; children: ReactNode;
}) {
  const [open, setOpen] = useState(startOpen);
  return (
    <div className="area-row">
      <button type="button" className="area-row-head" aria-expanded={open} aria-controls={id} onClick={() => setOpen(!open)}>
        <ChevronRight className={open ? 'chevron open' : 'chevron'} />
        <span className="link-main">
          <span className="link-name">{title}</span>
          <span className="link-why">{why}</span>
          {waits > 0 && <span className="link-why waits">{waitSays(waits).trim()}</span>}
        </span>
        {side}
      </button>
      {open && <div className="area-row-body" id={id}>{children}</div>}
    </div>
  );
}

/** Behaviours without a sentence, by screen; what to do about them is on Rulings (D762), and their rank is the feature's (D768). */
function NoSentence({ behaviours, item, onAnswer }: { behaviours: Behaviour[]; item: Item; onAnswer: TestAnswer }) {
  return (
    <div className="screens">
      <BehaviourList behaviours={behaviours} same={(b) => sameAs(b, item.kind, item.rank?.priority ?? '')} onAnswer={onAnswer} />
    </div>
  );
}

/** D738, D755: what is left of a part of the app, opening in place to its priority and the behaviours that fit no section. */
function AreaRow({ area, startOpen, onAnswer }: { area: TestArea; startOpen: boolean; onAnswer: TestAnswer }) {
  const title = plainArea(area.name);
  return (
    <OpenRow id={`area-body-${area.number}`} title={title} why={area.behaviours.length === 0 ? 'Code other parts share.' : howMany(area.behaviours.length)}
      waits={casesWaiting(area)} side={<Status word={coverageWords[area.coverage]} before="Tests: " />} startOpen={startOpen}>
      <p className="note">{area.said}</p>
      <AreaBody area={area} title={title} onAnswer={onAnswer} />
    </OpenRow>
  );
}

function ticketSays(t: LinkedTicket, findings: Finding[]): string {
  const f = findings.find((x) => x.entry && t.entries.some((e) => e.entry === x.entry));
  if (t.waiting) return 'Needs your ruling. Answer it in Rulings; once you save, you can post the answer to the ticket.';
  if (t.notCovered) return 'Asked about something no section says.';
  const about = f?.fsd ? ` About: “${f.fsd}”` : '';
  if (t.entries.some((e) => e.how === 'created')) return `Created from the ruling here.${about}`;
  if (t.entries.some((e) => e.how === 'ruling')) return `The ruling here came from its reply.${about}`;
  return `Its bug proof stopped on a finding here.${about}`;
}

/** D725, D726, D729: text tabs, a count only for what waits; a "Show" dropdown at the bar's right narrowing the tab, what
 * waits first; a line saying how many the filter hides. */
function TabbedItems({ tabs: shownTabs, tab, onTab, all, waitingIn, empty }: {
  tabs: [Tab, string][]; tab: Tab; onTab: (t: Tab) => void; all: Record<Tab, TabItem[]>; waitingIn: (t: Tab) => number; empty: Record<Tab, string>;
}) {
  const items = all[tab];
  const groups = [...new Set(items.flatMap((i) => i.holds ?? [i.group]))];
  // D785: in the order of the list's own menu: All, what needs the PM, then the rest.
  const choices = ['All', ...['Needs you', ...groups.filter((g) => g !== 'Needs you')].filter((g) => groups.includes(g))];
  const firstWaiting = items.some((i) => i.waiting) && tab !== 'text' ? 'Needs you' : 'All';
  const [show, setShow] = useState<Record<string, string>>({});
  const chosen = show[tab] && choices.includes(show[tab]) ? show[tab] : firstWaiting;
  // What waits first; under All the FSD's order stays for The text (D726's cost).
  const halves = [...new Set(items.map((i) => i.half))];
  const sorted = tab === 'text' && chosen === 'All' ? items
    : [...items].sort((a, b) => halves.indexOf(a.half) - halves.indexOf(b.half) || Number(b.waiting) - Number(a.waiting));
  // D785: things, not boxes, as the tab's own number counts: a list of four waiting rows is four.
  const countOf = (g: string, list = items) => list.reduce((n, i) => n + (i.holds ? i.holds.filter((h) => g === 'All' || h === g).length : g === 'All' || i.group === g ? 1 : 0), 0);
  const visible = sorted.filter((i) => i.always || countOf(chosen, [i]) > 0);
  const hidden = countOf('All') - visible.reduce((n, i) => n + countOf(i.always ? 'All' : chosen, [i]), 0);
  const onKey = (e: KeyboardEvent, i: number) => {
    const d = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
    if (!d) return;
    const t = shownTabs[(i + d + shownTabs.length) % shownTabs.length][0];
    onTab(t);
    requestAnimationFrame(() => document.getElementById(`tab-${t}`)?.focus());
  };
  return (
    <div className="tabbed">
      <div className="tab-bar">
        <div className="text-tabs" role="tablist" aria-label="What to read">
          {shownTabs.map(([t, label], i) => (
            <button key={t} id={`tab-${t}`} type="button" role="tab" className="text-tab" aria-selected={t === tab}
              aria-controls="tab-panel" tabIndex={t === tab ? 0 : -1} onClick={() => onTab(t)} onKeyDown={(e) => onKey(e, i)}>
              {label}
              {waitingIn(t) > 0 && <span className="tab-count">{waitingIn(t)}<span className="visually-hidden"> waiting</span></span>}
            </button>
          ))}
        </div>
        {items.some((i) => !i.always) && choices.length > 2 && (
          <Select key={tab} id="show-choices" prefix="Show" says="Show in this tab" value={chosen} onPick={(c) => setShow({ ...show, [tab]: c })}
            choices={choices.map((c) => ({ value: c, label: c, count: countOf(c) }))} />
        )}
      </div>
      {hidden > 0 && <p className="note">{hidden === 1 ? '1 more is' : `${hidden} more are`} hidden by the filter. Choose All to see them.</p>}
      <div id="tab-panel" role="tabpanel" aria-labelledby={`tab-${tab}`} className={(tab === 'tests' || tab === 'tickets') && visible.length > 0 && !visible.every((i) => i.bare) ? 'tab-panel as-list' : 'tab-panel'}>
        {items.length === 0 ? <p className="empty">{empty[tab]}</p> : visible.map((i, n) => (
          <div key={i.id}>
            {i.half && i.half !== visible[n - 1]?.half && <HalfHead {...i.half} />}
            {i.only && !i.always && chosen !== 'All' ? i.only(chosen) : i.node}
          </div>
        ))}
      </div>
    </div>
  );
}

export function Message({ title, text, alert = false }: { title: string; text: ReactNode; alert?: boolean }) {
  return (
    <div className="page">
      <header className="page-header">
        <h1>{title}</h1>
        <p className="subtitle" role={alert ? 'alert' : 'status'}>{text}</p>
      </header>
    </div>
  );
}
