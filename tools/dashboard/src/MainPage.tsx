import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type ReactNode } from 'react';
import type { Behaviour, Changes, Finding, LinkedTicket, ReadingBlock, Row, SectionRank, TestArea, TestsData, TicketsData, TruthMapData } from './types';
import { getJson, postJson } from './api';
import { FindingBox, Writes, mergeFindings, partsOf, type TicketActions } from './TruthMap';
import { AreaBody, byScreen, coverageWords, PriorityPicker, priorityWords, ScreenGroup, TestsSave, type TestAnswer, type UnderBehaviour } from './TestsPage';
import { PlaceBehaviour, type PlaceSentence, type SectionChoice } from './Place';
import { Blocks } from './FsdPage';
import { ChevronDown, ChevronRight } from './icons';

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

export type ListFilter = 'all' | 'needs' | 'not-checked';

/** D755: behaviours no sentence links to that look like they belong to one section (or to either of two, when both fit). */
export type Suggestion = { key: string; label: string; sections: SectionChoice[]; behaviours: Behaviour[] };

/** One line in the list: a section of the FSD, or what the app does that no section says. An area of the app is never a line
 * (D734) and has no page (D738). D754: a section's `behaviours` are the ones its own sentences link to, never the rest of their
 * part of the app; `looksLike` counts those code suggests it has no sentence for. On the backlog, `suggestions` are those, by
 * section, and `areas` the parts holding behaviours that fit no section. `cases`: the edge cases waiting in what the Tests tab
 * lists. */
export type Item = {
  kind: 'section'; key: string; label: string; chapter: string; need: number; notChecked: boolean; backlog: boolean; rows: Row[];
  behaviours: Behaviour[]; rank: SectionRank | null; looksLike: number; suggestions: Suggestion[]; areas: TestArea[]; cases: number;
};

const casesIn = (list: Behaviour[]) => list.reduce((n, b) => n + b.cases.filter((c) => c.answer === null).length, 0);
const casesWaiting = (a: TestArea) => casesIn(a.behaviours);
const nothingElse = { behaviours: [] as Behaviour[], rank: null, looksLike: 0, suggestions: [] as Suggestion[], areas: [] as TestArea[] };

/** The list's lines in order: the FSD's chapters and sections, then "Not in any section". Each behaviour of the app is in one
 * place (D754): with every section whose sentences link to it, else under the section it looks like, else under no section. */
export function listItems(map: TruthMapData, tests: TestsData | null): Item[] {
  const out: Item[] = [];
  const all = (tests?.areas ?? []).flatMap((a) => a.behaviours);
  const linkedHere = (b: Behaviour) => (b.sections ?? []).filter((s) => s.doc === map.doc);
  const fitsHere = (b: Behaviour) => (b.fits ?? []).filter((s) => s.doc === map.doc);
  const unlinked = all.filter((b) => linkedHere(b).length === 0);
  const labels = new Map(sectionChoices(map).map((s) => [s.id, s.label]));
  for (const c of map.chapters) {
    if (c.extra) continue;
    const chapter = c.rows.length > 1 ? [c.number, c.title].filter(Boolean).join(' ') : '';
    for (const r of c.rows) {
      const behaviours = all.filter((b) => linkedHere(b).some((s) => s.section === r.key));
      out.push({
        ...nothingElse, kind: 'section', key: r.key, label: [r.number, r.title].filter(Boolean).join(' '), chapter, need: r.need ?? 0,
        notChecked: r.sectionStatus === 'not-checked', backlog: false, rows: [r],
        behaviours, rank: tests?.sections?.find((s) => s.doc === map.doc && s.section === r.key) ?? null,
        looksLike: unlinked.filter((b) => fitsHere(b).some((s) => s.section === r.key)).length, cases: casesIn(behaviours),
      });
    }
  }
  const suggestions = new Map<string, Suggestion>();
  const placed = new Set<Behaviour>();
  for (const b of unlinked) {
    const fits = fitsHere(b).filter((s) => labels.has(s.section));
    if (fits.length === 0) continue;
    const key = fits.map((s) => s.section).join('+');
    const sections = fits.map((s) => ({ id: s.section, label: labels.get(s.section)! }));
    const at = suggestions.get(key) ?? { key, label: sections.map((s) => s.label).join(' or '), sections, behaviours: [] };
    at.behaviours.push(b);
    suggestions.set(key, at);
    placed.add(b);
  }
  const order = [...labels.keys()];
  const sorted = [...suggestions.values()].sort((a, b) => order.indexOf(a.sections[0].id) - order.indexOf(b.sections[0].id) || a.sections.length - b.sections.length);
  // What is left of each part: a part whose every behaviour has a place isn't listed; shared code, which has none, is.
  const areas = (tests?.areas ?? []).map((a) => {
    const rest = a.behaviours.filter((b) => linkedHere(b).length === 0 && !placed.has(b));
    return rest.length === a.behaviours.length ? a : { ...a, ...a.left, behaviours: rest };
  }).filter((a, i) => a.behaviours.length > 0 || tests!.areas[i].behaviours.length === 0);
  const cases = casesIn([...placed]) + areas.reduce((n, a) => n + casesWaiting(a), 0);
  const extra = map.chapters.filter((c) => c.extra);
  const none = extra.find((c) => c.rows.some((r) => r.backlog));
  const backlogRows = none?.rows ?? [];
  if (backlogRows.length > 0 || areas.length > 0 || sorted.length > 0)
    out.push({ ...nothingElse, kind: 'section', key: backlogRows[0]?.key ?? 'not-in-any-section', label: 'What the app does that no section says', chapter: 'Not in any section',
      need: backlogRows.reduce((n, r) => n + (r.need ?? 0), 0), notChecked: false, backlog: true, rows: backlogRows, suggestions: sorted, areas, cases });
  const scope = extra.find((c) => c !== none);
  if (scope && scope.rows.length > 0)
    out.push({ ...nothingElse, kind: 'section', key: 'not-in-scope', label: 'Pages the FSD leaves out', chapter: 'Not in any section', need: 0, notChecked: false, backlog: false, rows: scope.rows, cases: 0 });
  return out;
}

/** An old link to a part of the app (`?area=5`): the line whose Tests tab lists it, else the first section holding one of its
 * behaviours, else where they look like they belong. */
function holdingArea(items: Item[], tests: TestsData | null, number: string): Item | undefined {
  const its = new Set(tests?.areas.find((a) => a.number === number)?.behaviours ?? []);
  return items.find((i) => i.areas.some((a) => a.number === number)) ?? items.find((i) => i.behaviours.some((b) => its.has(b)))
    ?? items.find((i) => i.suggestions.some((s) => s.behaviours.some((b) => its.has(b))));
}

/** The FSD's sections a sentence can go in, in order. */
export function sectionChoices(map: TruthMapData): SectionChoice[] {
  return map.chapters.filter((c) => !c.extra).flatMap((c) => c.rows.map((r) => ({ id: r.key, label: [r.number, r.title].filter(Boolean).join(' ') })));
}

/** What waits on the PM on a line: rulings and words owed (never the backlog's, D727 (5)), plus the edge cases waiting in
 * what its Tests tab lists (D734, D754). */
export const waitingOn = (i: Item) => (i.backlog ? 0 : i.need) + i.cases;

/** D727 (1): what "Needs you" counts: a line with something waiting on the PM. */
export const needsYou = (i: Item) => waitingOn(i) > 0;

export function keepItem(i: Item, filter: ListFilter): boolean {
  if (filter === 'needs') return needsYou(i);
  if (filter === 'not-checked') return i.notChecked;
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
    if (i.behaviours.some(says) || i.suggestions.some((s) => s.behaviours.some(says))) return true;
    if (i.areas.some((area) => plainArea(area.name).toLowerCase().includes(q) || area.name.toLowerCase().includes(q) || area.behaviours.some(says))) return true;
    return i.rows.some((r) => (r.sentences ?? []).some((s) => s.text.toLowerCase().includes(q)) || r.findings.some((f) => (f.entry && ticketEntries.has(f.entry)) || (f.fsd ?? '').toLowerCase().includes(q)));
  });
}

const spell = ['no', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten'];
const num = (n: number) => (n < spell.length ? spell[n] : String(n));

// ---- the page --------------------------------------------------------------------------------------------------------

/** `area`: a part of the app to show opened on the Tests tab (D738: an old `?area=N` link, or an opened row). */
type Selection = { item: string | null; tab: Tab; area?: string | null; /** D755: "See them": the section whose suggestions to show opened. */ fits?: string | null };
export type Tab = 'text' | 'rulings' | 'tests' | 'tickets';
const tabs: [Tab, string][] = [['text', 'The text'], ['rulings', 'Rulings'], ['tests', 'Tests'], ['tickets', 'Tickets']];

function readSelection(): Selection {
  const p = new URLSearchParams(location.search);
  const t = p.get('tab') as Tab | null;
  // D738: an old link to an area's page opens the section that lists it, on its Tests tab, with the area open.
  if (!p.get('section') && p.get('area')) return { item: null, tab: 'tests', area: p.get('area') };
  return { item: p.get('section'), tab: t && tabs.some(([k]) => k === t) ? t : 'rulings', area: p.get('area') };
}

function writeSelection(s: Selection, push: boolean) {
  const p = new URLSearchParams(location.search);
  p.delete('section'); p.delete('area'); p.delete('tab'); p.delete('open'); p.delete('filter'); p.delete('from');
  if (s.item) { p.set('section', s.item); p.set('tab', s.tab); }
  const url = `/truth-map${p.toString() ? `?${p}` : ''}`;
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
  const answer = async (questions: number[], a: string | null, words?: string, takeOut?: boolean) => {
    await postJson(`/api/rule/${encodeURIComponent(doc)}`, { questions, answer: a, words, takeOut, mapId: map.mapId });
    await reload();
  };
  const testAnswer: TestAnswer = async (number, call, note, weight) => {
    await postJson('/api/tests/answer', { number, call, note: note ?? null, weight: weight ?? null, mapId: tests?.mapId });
    await reload();
  };
  const place: PlaceSentence = async (flow, section, words) => {
    const done = await postJson<{ summary: string; written: { how: string }[] }>(`/api/place/${encodeURIComponent(doc)}`, { flow, section, words, mapId: tests?.mapId });
    await reload();
    return done.written.some((w) => w.how === 'linked') ? done.summary : undefined;
  };
  const actions: TicketActions = {
    pull: async (key) => { await postJson('/api/ticket-pull', { key }); await reload(); },
    post: async (key, entry) => { await postJson(`/api/ticket-post/${encodeURIComponent(doc)}`, { key, entry }); await reload(); },
  };
  return (
    <Writes.Provider value={answer}>
      <MainView map={map} changes={changes} tests={tests} testsNote={testsNote} tickets={tickets} actions={actions} onTestAnswer={testAnswer}
        onTestsSaved={reload} onPlace={place} />
    </Writes.Provider>
  );
}

export function MainView({ map, changes, tests, testsNote = null, tickets, actions, onTestAnswer, onTestsSaved, onPlace }: {
  map: TruthMapData;
  changes: Changes | null;
  tests: TestsData | null;
  testsNote?: string | null;
  tickets: LinkedTicket[];
  actions?: TicketActions;
  onTestAnswer?: TestAnswer;
  onTestsSaved?: () => Promise<void>;
  onPlace?: PlaceSentence;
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
  const pick = (key: string, tab: Tab = sel.tab, fits: string | null = null) => {
    setNotice(null);
    const next = { item: key, tab, fits };
    setSel(next);
    writeSelection(next, true);
    detail.current?.scrollTo?.({ top: 0 });
    window.scrollTo?.({ top: 0 });
    requestAnimationFrame(() => {
      const row = fits ? detail.current?.querySelector<HTMLElement>('.area-row-head[aria-expanded="true"]') : null;
      (row ?? detail.current?.querySelector<HTMLElement>('h1'))?.focus({ preventScroll: true });
      row?.scrollIntoView({ block: 'center' });
    });
  };

  const shown = searchItems(items.filter((i) => keepItem(i, filter)), query, tickets);
  // D727 (7): Previous / Next follow the list's filter.
  const order = items.filter((i) => keepItem(i, filter));
  const at = current ? order.findIndex((i) => i.key === current.key) : -1;
  const prev = at > 0 ? order[at - 1] : null;
  const next = at >= 0 && at < order.length - 1 ? order[at + 1] : at < 0 ? order[0] ?? null : null;
  const unsaved = changes?.unsavedAnswers ?? 0;
  const other = (changes?.files.length ?? 0) > 0;
  // D760: rulings saved earlier whose new sentence never went into the FSD: Save puts it in.
  const toWrite = changes?.words.own ?? 0;

  return (
    <div className="split">
      <Contents items={items} shown={shown} current={current?.key ?? null} filter={filter} setFilter={setFilter}
        query={query} setQuery={setQuery} onPick={(k) => pick(k)} sections={map.sections} />
      <div className="detail" ref={detail}>
        {!current ? (
          <Message title="Truth map" text="This FSD has no sections yet." />
        ) : (
          <SectionView key={`${current.key}|${sel.fits ?? ''}`} item={current} openFits={sel.fits ?? null} map={map} tests={tests} testsNote={testsNote} tickets={tickets} actions={actions}
            tab={sel.item === current.key || !sel.area ? sel.tab : 'tests'} openArea={sel.area ?? null}
            onTab={(t) => { setSel({ item: current.key, tab: t, fits: sel.fits }); writeSelection({ item: current.key, tab: t }, false); }}
            onTestAnswer={onTestAnswer} onTestsSaved={onTestsSaved} onPlace={place}
            onLeftovers={() => { const left = items.find((i) => i.backlog); if (left) pick(left.key, 'tests', current.key); }} />
        )}
        <nav className="prev-next" aria-label="Sections">
          {prev ? <button type="button" className="link-button" onClick={() => pick(prev.key)}>{filter === 'needs' ? 'Previous that needs you: ' : 'Previous: '}{prev.label}</button> : <span />}
          {next && <button type="button" className="link-button" onClick={() => pick(next.key)}>{filter === 'needs' ? 'Next that needs you: ' : 'Next: '}{next.label}</button>}
        </nav>
        {(unsaved > 0 || other || notice || toWrite > 0) && (
          <div className="save-bar" role="region" aria-label="Not saved yet">
            {notice && <p className="save-said" role="status">{notice}</p>}
            {unsaved === 0 && !other && toWrite > 0 ? (
              <span>
                <strong>{toWrite === 1 ? '1 ruling isn’t in the FSD yet.' : `${toWrite} rulings aren’t in the FSD yet.`}</strong>{' '}
                Saving changes the FSD’s sentence.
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

function Contents({ items, shown, current, filter, setFilter, query, setQuery, onPick, sections }: {
  items: Item[]; shown: Item[]; current: string | null; filter: ListFilter; setFilter: (f: ListFilter) => void;
  query: string; setQuery: (q: string) => void; onPick: (key: string) => void; sections: number;
}) {
  const counts: Record<ListFilter, number> = {
    all: items.filter((i) => i.kind === 'section' && !i.backlog && i.key !== 'not-in-scope').length,
    needs: items.filter(needsYou).length,
    'not-checked': items.filter((i) => i.kind === 'section' && i.notChecked).length,
  };
  const fsd = shown;
  const [folded, setFolded] = useState(true);
  const here = items.find((i) => i.key === current);
  let lastChapter = '';
  return (
    <nav className="pane" aria-label="Contents">
      {/* Below tablet width the list folds under one button, so the picked section comes first. */}
      <button type="button" className="pane-toggle" aria-expanded={!folded} aria-controls="pane-body" onClick={() => setFolded(!folded)}>
        <span><span className="show-label">Contents</span> {here?.label ?? ''}</span>
        <ChevronDown className={folded ? 'chevron-down' : 'chevron-down open'} />
      </button>
      <div id="pane-body" className={folded ? 'pane-body' : 'pane-body open'}>
      <div className="pane-top">
        <label className="search">
          <span className="visually-hidden">Find a section, a part of the app, a screen or a ticket</span>
          <input type="search" placeholder="Section, screen or ticket" value={query} onChange={(e) => setQuery(e.target.value)} />
        </label>
        <div className="quiet-tabs" role="group" aria-label="Show">
          {([['all', 'All'], ['needs', 'Needs you'], ['not-checked', 'Not checked']] as [ListFilter, string][]).map(([f, label]) => (
            <button key={f} type="button" className="quiet-tab" aria-pressed={filter === f} onClick={() => setFilter(f)}>
              {label} <span className="quiet-count">{counts[f]}</span>
            </button>
          ))}
        </div>
        <p className="legend">A number is how many things wait on you there. “Not checked” means no code was found to compare.</p>
      </div>
      <div className="pane-group">
        <h2 className="pane-heading">The FSD <span>{sections} sections</span></h2>
        {fsd.length === 0 && <p className="pane-empty">{query ? 'No section matches.' : 'No section matches this filter.'}</p>}
        <ul className="pane-list">
          {fsd.map((i) => {
            const head = i.kind === 'section' && i.chapter && i.chapter !== lastChapter ? i.chapter : null;
            if (i.kind === 'section') lastChapter = i.chapter;
            return (
              <li key={i.key}>
                {head && <span className="pane-chapter">{head}</span>}
                <PaneLink item={i} current={current === i.key} onPick={(k) => { setFolded(true); onPick(k); }} />
              </li>
            );
          })}
        </ul>
      </div>
      </div>
    </nav>
  );
}

function PaneLink({ item, current, onPick }: { item: Item; current: boolean; onPick: (k: string) => void }) {
  const backlog = item.kind === 'section' && item.backlog;
  return (
    <button type="button" className="pane-item" aria-current={current ? 'true' : undefined} onClick={() => onPick(item.key)}>
      <span className="pane-label">{item.label}</span>
      {item.kind === 'section' && item.notChecked ? (
        <span className="pane-note">Not checked</span>
      ) : waitingOn(item) > 0 ? (
        <span className="pane-count" aria-label={`${waitingOn(item)} waiting on you`}>{waitingOn(item)}</span>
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

/** D754, D755: the findings above are what the review listed; its tests list every behaviour no sentence links to, so the two
 * counts differ: said, so a PM adding them up isn't left wondering. */
export function leftoverSays(i: Item): string {
  const looks = i.suggestions.reduce((n, s) => n + s.behaviours.length, 0);
  const all = looks + i.areas.reduce((n, a) => n + a.behaviours.length, 0);
  if (all === 0) return '';
  const lead = ` Tests lists everything without a sentence, found by the review or not: ${howMany(all)}`;
  return looks === 0 ? `${lead}.` : `${lead}, ${looks === all ? 'all' : num(looks)} of which look like a section’s.`;
}

const needsYouFinding = (f: Finding) => f.waiting || f.needsWords || f.committed === false;
const findingGroup = (f: Finding) => (needsYouFinding(f) ? 'Needs you' : f.kind === 'agreed' ? 'Agreed' : f.kind === 'not-a-match' ? 'Not a match' : f.ruling.startsWith('Not in scope') ? 'Out of scope' : 'Ruled');

/** D724: the line under a section's title: what waits on the PM, in words, then where the rest stands. */
export function sectionSays(rows: Row[], waitingTickets: number): string {
  const findings = rows.flatMap((r) => r.findings);
  const rulings = findings.filter((f) => f.waiting).length;
  const old = findings.filter((f) => f.oldWords === 'owed').length;
  const words = findings.filter((f) => !f.waiting && f.needsWords).length - old;
  const sentences = rows.flatMap((r) => r.sentences ?? []);
  const parts: string[] = [];
  if (rulings) parts.push(rulings === 1 ? 'a ruling' : `${num(rulings)} rulings`);
  if (words) parts.push(words === 1 ? 'one thing the FSD doesn’t say yet' : `${num(words)} things the FSD doesn’t say yet`);
  if (old) parts.push(old === 1 ? 'a sentence to change in the FSD' : `${num(old)} sentences to change in the FSD`);
  const lead = parts.length === 0 ? 'Nothing waits on you here.' : `${capital(parts.join(' and '))} ${rulings + words + old === 1 ? 'waits' : 'wait'} on you${waitingTickets ? `; a ticket asks ${waitingTickets === 1 ? 'one of them' : 'some of them'} too` : ''}.`;
  if (rows.length === 1 && rows[0].sectionStatus === 'not-checked') return 'Not checked: no code was found to compare these sentences with.';
  if (sentences.length === 0) return lead;
  const settled = sentences.filter((s) => s.mark !== 'none' && s.mark !== 'needs-you').length;
  if (sentences.length === 1) return `${lead} Its one sentence ${settled ? 'is settled' : sentences[0].mark === 'none' ? 'has no finding' : old ? 'still has the old words' : 'waits on your ruling'}.`;
  const none = sentences.filter((s) => s.mark === 'none').length;
  const rest = [settled ? `${num(settled)} ${settled === 1 ? 'is' : 'are'} settled` : '', none ? `${num(none)} ${none === 1 ? 'has' : 'have'} no finding` : ''].filter(Boolean);
  return `${lead} Of the ${num(sentences.length)} sentences, ${rest.join(' and ') || 'none is settled yet'}.`;
}

/** `count`: how many things waiting it stands for, when not one (a box of merged questions, each answered on its own). */
/** `half`: a heading its items sit under, said once above the first one shown (D755). */
type Half = { title: string; says: string };
type TabItem = { id: string; group: string; waiting: boolean; count?: number; node: ReactNode; bare?: boolean; half?: Half };

function SectionView({ item, openFits, map, tests, testsNote, tickets, actions, tab, openArea, onTab, onTestAnswer, onTestsSaved, onPlace, onLeftovers }: {
  item: Item; openFits: string | null; map: TruthMapData; tests: TestsData | null; testsNote: string | null; tickets: LinkedTicket[];
  actions?: TicketActions; tab: Tab; openArea: string | null; onTab: (t: Tab) => void; onTestAnswer?: TestAnswer; onTestsSaved?: () => Promise<void>;
  onPlace?: PlaceSentence; onLeftovers: () => void;
}) {
  const rows = item.rows;
  const findings = rows.flatMap((r) => r.findings);
  const entries = new Set(findings.map((f) => f.entry).filter(Boolean) as string[]);
  const linked = tickets.filter((t) => t.entries.some((e) => entries.has(e.entry)) || (item.backlog && t.notCovered));
  const waitingTickets = linked.filter((t) => t.waiting);
  const title = item.backlog ? 'What the app does that no section says' : item.label;

  // D733: The text is the section clean, laid out as the FSD page lays it out: no dot, no word, no filter. Its standing is
  // in Rulings.
  // A server older than D733 sends no layout: its sentences, one bullet each, rather than an empty tab.
  const blocks = rows.flatMap((r): ReadingBlock[] => r.blocks ?? (r.sentences?.length ? [{ kind: 'sentences', sentences: r.sentences.map((s) => s.text) }] : []));
  const textItems: TabItem[] = blocks.length === 0 ? [] : [{
    id: 'text', group: 'The text', waiting: false,
    node: <div className="fsd section-text"><Blocks blocks={blocks} /></div>,
  }];
  // Rulings: what waits first, then the rest in the FSD's order (D726); pages left out of scope under their page.
  const rulingItems: TabItem[] = rows.flatMap((r) => {
    const merged = mergeFindings(r.findings);
    return merged.map((f, i) => ({
      id: `${r.key}-${i}`, group: findingGroup(f), waiting: needsYouFinding(f), count: Math.max(1, partsOf(f).length),
      node: (
        <div className="ruling-item">
          {rows.length > 1 && i === 0 && r.group && r.group !== rows[rows.indexOf(r) - 1]?.group && <h3 className="ruling-group">{r.group}</h3>}
          {rows.length > 1 && i === 0 && <h4 className="ruling-page">{r.title}</h4>}
          <FindingBox f={f} tickets={linked} actions={actions} />
        </div>
      ),
    }));
  });
  const answerTest = onTestAnswer ?? (async () => {});
  const choices = sectionChoices(map);
  const placing = (suggested: SectionChoice[]): UnderBehaviour | undefined =>
    onPlace && ((b) => <PlaceBehaviour b={b} suggested={suggested} sections={choices} onPlace={onPlace} />);
  // D754: the behaviours this section's own sentences link to, and nothing else of their part of the app. On the backlog
  // (D755): what looks like a section's first, by section, then what fits none, by part.
  const testItems: TabItem[] = item.backlog
    ? [
        ...item.suggestions.map((s) => ({
          id: s.key, half: looksLikeHalf, group: casesIn(s.behaviours) > 0 ? 'Needs you' : looksLikeHalf.title, waiting: casesIn(s.behaviours) > 0,
          node: <SuggestionRow s={s} startOpen={s.sections.some((x) => x.id === openFits)} listed={item.areas} all={tests?.areas ?? []} onAnswer={answerTest} under={placing(s.sections)} />,
        })),
        ...item.areas.map((a) => ({
          id: a.number, half: noFitHalf, group: casesWaiting(a) > 0 ? 'Needs you' : noFitHalf.title, waiting: casesWaiting(a) > 0,
          node: <AreaRow area={a} startOpen={openArea === a.number} onAnswer={answerTest} under={placing([])} />,
        })),
      ]
    : item.behaviours.length + item.looksLike === 0 ? [] : [{
        id: 'tests', group: item.cases > 0 ? 'Needs you' : 'Tests', waiting: item.cases > 0, count: item.cases, bare: true,
        node: <SectionTests item={item} onAnswer={answerTest} onLeftovers={onLeftovers} />,
      }];
  const ticketItems: TabItem[] = linked.map((t) => ({
    id: t.key, group: t.waiting ? 'Waits on your ruling' : t.status ?? 'Pulled', waiting: t.waiting,
    node: (
      <div className="link-row">
        <span className="link-main">
          <span className="link-name">{t.key}{t.title ? `: ${t.title}` : ''}</span>
          <span className="link-why">{ticketSays(t, findings)}</span>
        </span>
        <span className="link-side">
          {t.status && <span className="link-state">{t.status}</span>}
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
  const available = tabs.filter(([t]) => (t === 'text' ? blocks.length > 0 || !item.backlog && item.key !== 'not-in-scope' : true));
  const shownTab = available.some(([t]) => t === tab) ? tab : 'rulings';

  return (
    <article className="section-view" aria-labelledby="section-title">
      <header className="page-header">
        <h1 id="section-title" tabIndex={-1}>{title}</h1>
        <p className="subtitle">
          {item.backlog
            ? `${backlogSays(rows)}${leftoverSays(item)}`
            : item.key === 'not-in-scope'
              ? 'Pages the FSD leaves out on purpose. Nothing here waits on you; earlier rulings are kept on record.'
              : sectionSays(rows, waitingTickets.length)}
          {item.cases > 0 && ` ${item.cases === 1 ? 'An edge case' : `${capital(num(item.cases))} edge cases`} in its tests ${item.cases === 1 ? 'waits' : 'wait'} on you.`}
        </p>
        {map.codeChanged === true && (
          <p className="note">The app's code has changed since the FSD was compared with it, so some rulings may be out of date until <code>stangent fsd rulings-check</code> runs again.</p>
        )}
      </header>
      <TabbedItems key={item.key} showAll={openFits !== null} tabs={available} tab={shownTab} onTab={onTab} all={all} waitingIn={waitingIn}
        empty={{
          text: 'This section has no sentences of its own.',
          rulings: 'Nothing was found to rule on in this section.',
          tests: testsNote ? `No test map to read: ${testsNote}` : item.backlog ? 'Everything the app does is linked to a section; open it from that section.' : 'No sentence here links to anything the app does, so there are no tests to show.',
          tickets: 'No ticket pulled on this computer, and no ruling from a ticket, is linked to this section.',
        }} />
      {/* D738: the tests' own Save, once under the tab, not once per part. */}
      {shownTab === 'tests' && tests && <TestsSave data={tests} onSaved={onTestsSaved} />}
    </article>
  );
}

/** D755: the two halves of what no section says. */
const looksLikeHalf: Half = {
  title: 'Looks like it belongs to a section',
  says: 'Matched by code, by screen or by name. None counts as covered until the FSD has a sentence about it.',
};
const noFitHalf: Half = { title: 'No section fits', says: 'No sentence of the FSD links to these, and no section matches their screen or name.' };

function HalfHead({ title, says }: Half) {
  return (
    <header className="tests-group">
      <h2 className="behaviours-title">{title}</h2>
      <p className="note">{says}</p>
    </header>
  );
}

const waitSays = (n: number) => (n === 0 ? '' : n === 1 ? ' An edge case waits for your answer.' : ` ${n} edge cases wait for your answer.`);
const howMany = (n: number) => (n === 1 ? '1 behaviour' : `${n} behaviours`);

/** D754, D757: a section's tests: how well its own behaviours are tested, its rank, the behaviours by screen, then how many more
 * look like its own though no sentence says them. */
function SectionTests({ item, onAnswer, onLeftovers }: { item: Item; onAnswer: TestAnswer; onLeftovers: () => void }) {
  const { rank, behaviours, looksLike } = item;
  return (
    <div className="area-row-body only">
      {behaviours.length === 0 && <p className="note">No sentence here links to anything the app does, so there are no tests to show yet.</p>}
      {rank && behaviours.length > 0 && (
        <>
          <p className="note">Tests: {coverageWords[rank.coverage]}. {rank.said}{waitSays(item.cases)}</p>
          <AreaBody as="section" title={item.label} onAnswer={onAnswer} area={{ ...rank, name: item.label, behaviours }} />
        </>
      )}
      {looksLike > 0 && (
        <p className="looks-like">
          {looksLike === 1 ? 'One more thing the app does looks like it belongs here, but no sentence says it.' : `${looksLike} more things the app does look like they belong here, but no sentence says them.`}{' '}
          <button type="button" className="link-button" onClick={onLeftovers}>{looksLike === 1 ? 'See it' : 'See them'}</button>
        </p>
      )}
    </div>
  );
}

function OpenRow({ id, title, why, waits, side, startOpen = false, children }: {
  id: string; title: string; why: string; waits: number; side?: string; startOpen?: boolean; children: ReactNode;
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
        {side && <span className="link-state">{side}</span>}
      </button>
      {open && <div className="area-row-body" id={id}>{children}</div>}
    </div>
  );
}

/** D755: the behaviours that look like one section's, each with a way to add its sentence. A part of the app with nothing left
 * under "No section fits" is ranked here, so every rank stays in reach (D757). */
function SuggestionRow({ s, startOpen, listed, all, onAnswer, under }: {
  s: Suggestion; startOpen: boolean; listed: TestArea[]; all: TestArea[]; onAnswer: TestAnswer; under?: UnderBehaviour;
}) {
  const parts = all.filter((a) => !listed.some((l) => l.number === a.number) && a.behaviours.some((b) => s.behaviours.includes(b)));
  const same = (b: Behaviour) => {
    const taken = b.inherits ?? '';
    return `Same as the area${taken === '' ? '' : ` (${priorityWords[taken]})`}`;
  };
  return (
    <OpenRow id={`fits-${s.key.replace(/[^0-9a-zA-Z]+/g, '-')}`} title={s.label} why={howMany(s.behaviours.length)} waits={casesIn(s.behaviours)} startOpen={startOpen}>
      {parts.map((a) => (
        <div className="area-priority" key={a.number}>
          <span className="side-label">Priority until they have a sentence</span>
          <PriorityPicker label={`Priority for ${plainArea(a.name)}`} value={a.priority} saved={a.saved} none="Not set" onPick={(p) => onAnswer(a.number, p || 'clear')} />
          <p className="note">It covers everything in “{plainArea(a.name)}”, the part of the app these are in, that no section says.</p>
        </div>
      ))}
      <div className="screens">
        {byScreen(s.behaviours).map((g) => (
          <ScreenGroup key={`${g.screen}-${g.behaviours[0].number}`} screen={g.screen} behaviours={g.behaviours} folded={false} same={same} onAnswer={onAnswer} under={under} />
        ))}
      </div>
    </OpenRow>
  );
}

/** D738, D755: what is left of a part of the app, opening in place to its priority and the behaviours that fit no section. */
function AreaRow({ area, startOpen, onAnswer, under }: { area: TestArea; startOpen: boolean; onAnswer: TestAnswer; under?: UnderBehaviour }) {
  const title = plainArea(area.name);
  return (
    <OpenRow id={`area-body-${area.number}`} title={title} why={area.behaviours.length === 0 ? 'Code other parts share.' : howMany(area.behaviours.length)}
      waits={casesWaiting(area)} side={`Tests: ${coverageWords[area.coverage]}`} startOpen={startOpen}>
      <p className="note">{area.said}</p>
      <AreaBody area={area} title={title} onAnswer={onAnswer} under={under} />
    </OpenRow>
  );
}

function ticketSays(t: LinkedTicket, findings: Finding[]): string {
  const f = findings.find((x) => x.entry && t.entries.some((e) => e.entry === x.entry));
  if (t.waiting) return 'Waits on your ruling. Answer it in Rulings; once you save, you can post the answer to the ticket.';
  if (t.notCovered) return 'Asked about something no section says.';
  const about = f?.fsd ? ` About: “${f.fsd}”` : '';
  if (t.entries.some((e) => e.how === 'ruling')) return `The ruling here came from its reply.${about}`;
  return `Its bug proof stopped on a finding here.${about}`;
}

/** D725, D726, D729: text tabs, a count only for what waits; a "Show" dropdown at the bar's right narrowing the tab, what
 * waits first; a line saying how many the filter hides. */
function TabbedItems({ tabs: shownTabs, showAll = false, tab, onTab, all, waitingIn, empty }: {
  /** The tab opens on All, not on what waits: "See them" asked for things that may wait on nothing (D755). */
  showAll?: boolean;
  tabs: [Tab, string][]; tab: Tab; onTab: (t: Tab) => void; all: Record<Tab, TabItem[]>; waitingIn: (t: Tab) => number; empty: Record<Tab, string>;
}) {
  const items = all[tab];
  const groups = [...new Set(items.map((i) => i.group))];
  const order = ['Needs you', 'Waits on your ruling', ...groups.filter((g) => g !== 'Needs you' && g !== 'Waits on your ruling')];
  const choices = [...order.filter((g) => groups.includes(g)), 'All'];
  const firstWaiting = items.some((i) => i.waiting) && tab !== 'text' ? (groups.includes('Needs you') ? 'Needs you' : 'Waits on your ruling') : 'All';
  const [show, setShow] = useState<Record<string, string>>(showAll ? { [tab]: 'All' } : {});
  const chosen = show[tab] && choices.includes(show[tab]) ? show[tab] : firstWaiting;
  const [menu, setMenu] = useState(false);
  const menuRef = useRef<HTMLDivElement>(null);
  const showButton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (!menu) return;
    const close = (e: MouseEvent | KeyboardEvent) => {
      if (e instanceof KeyboardEvent ? e.key === 'Escape' : !menuRef.current?.contains(e.target as Node)) {
        setMenu(false);
        if (e instanceof KeyboardEvent) showButton.current?.focus();
      }
    };
    addEventListener('mousedown', close);
    addEventListener('keydown', close);
    return () => { removeEventListener('mousedown', close); removeEventListener('keydown', close); };
  }, [menu]);
  // What waits first; under All the FSD's order stays for The text (D726's cost).
  const halves = [...new Set(items.map((i) => i.half))];
  const sorted = tab === 'text' && chosen === 'All' ? items
    : [...items].sort((a, b) => halves.indexOf(a.half) - halves.indexOf(b.half) || Number(b.waiting) - Number(a.waiting));
  const visible = sorted.filter((i) => chosen === 'All' || i.group === chosen);
  const hidden = items.length - visible.length;
  const countOf = (g: string) => (g === 'All' ? items.length : items.filter((i) => i.group === g).length);
  const pickTab = (t: Tab) => { onTab(t); setMenu(false); };
  const onKey = (e: ReactKeyboardEvent, i: number) => {
    const d = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
    if (!d) return;
    const t = shownTabs[(i + d + shownTabs.length) % shownTabs.length][0];
    pickTab(t);
    requestAnimationFrame(() => document.getElementById(`tab-${t}`)?.focus());
  };
  return (
    <div className="tabbed">
      <div className="tab-bar">
        <div className="text-tabs" role="tablist" aria-label="What to read">
          {shownTabs.map(([t, label], i) => (
            <button key={t} id={`tab-${t}`} type="button" role="tab" className="text-tab" aria-selected={t === tab}
              aria-controls="tab-panel" tabIndex={t === tab ? 0 : -1} onClick={() => pickTab(t)} onKeyDown={(e) => onKey(e, i)}>
              {label}
              {waitingIn(t) > 0 && <span className="tab-count">{waitingIn(t)}<span className="visually-hidden"> waiting</span></span>}
            </button>
          ))}
        </div>
        {items.length > 0 && choices.length > 2 && (
          <div className="show" ref={menuRef}>
            <button type="button" className="button button-secondary show-button" aria-expanded={menu} aria-controls="show-choices" ref={showButton}
              onClick={() => setMenu(!menu)}>
              <span className="show-label">Show</span> {chosen}
              <ChevronDown className={menu ? 'chevron-down open' : 'chevron-down'} />
            </button>
            {menu && (
              <div className="menu" id="show-choices" role="group" aria-label="Show in this tab">
                {choices.map((c, i) => (
                  <button key={c} type="button" aria-pressed={c === chosen} className="menu-item" autoFocus={i === 0}
                    onKeyDown={(e) => {
                      const d = e.key === 'ArrowDown' ? 1 : e.key === 'ArrowUp' ? -1 : 0;
                      if (!d) return;
                      e.preventDefault();
                      const all = [...(e.currentTarget.parentElement?.querySelectorAll('button') ?? [])];
                      all[(all.indexOf(e.currentTarget) + d + all.length) % all.length]?.focus();
                    }}
                    onClick={() => { setShow({ ...show, [tab]: c }); setMenu(false); showButton.current?.focus(); }}>
                    <span>{c}</span><span className="menu-count">{countOf(c)}</span>
                  </button>
                ))}
              </div>
            )}
          </div>
        )}
      </div>
      {hidden > 0 && <p className="hint">{hidden === 1 ? '1 more is' : `${hidden} more are`} hidden by the filter. Choose All to see them.</p>}
      <div id="tab-panel" role="tabpanel" aria-labelledby={`tab-${tab}`} className={(tab === 'tests' || tab === 'tickets') && visible.length > 0 && !visible.every((i) => i.bare) ? 'tab-panel as-list' : 'tab-panel'}>
        {items.length === 0 ? <p className="empty">{empty[tab]}</p> : visible.map((i, n) => (
          <div key={i.id}>
            {i.half && i.half !== visible[n - 1]?.half && <HalfHead {...i.half} />}
            {i.node}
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
