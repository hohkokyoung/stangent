import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import type { Answered, Behaviour, Coverage, EdgeCase, Priority, TestArea, TestsData, TestsSaved } from './types';
import { ApiError, getJson, postJson } from './api';
import { Attention, ChevronRight } from './icons';
import { Inline } from './TruthMap';
import type { Load } from './App';

// D708 (1): the server decides the word; the page only says it (DESIGN.md's status words).
export const coverageWords: Record<Coverage, string> = {
  none: 'None', 'very-low': 'Very low', low: 'Low', medium: 'Medium', high: 'High', 'not-measured': 'Not measured',
};
export const priorityWords: Record<Exclude<Priority, ''>, string> = { critical: 'Critical', important: 'Important', 'not-needed': 'Not needed' };

export type TestFilter = 'all' | 'not-set' | 'critical' | 'important';
const filters: [TestFilter, string][] = [['all', 'All'], ['not-set', 'Not set'], ['critical', 'Critical'], ['important', 'Important']];

export function keepArea(a: TestArea, filter: TestFilter): boolean {
  if (filter === 'not-set') return a.priority === '';
  if (filter === 'all') return true;
  return a.priority === filter;
}

/** Edge cases waiting for the PM's answer (none given, for the behaviour or its area). */
const waitingIn = (b: Behaviour) => b.cases.filter((c) => c.answer === null).length;
const waitingInArea = (a: TestArea) => a.behaviours.reduce((n, b) => n + waitingIn(b), 0);

const day = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
const onDay = (on?: string) => (on ? ` on ${day.format(new Date(`${on}T00:00:00Z`))}` : '');

/** Who set a priority, in words: "Set by Pat on 18 Nov 2026.", "Not saved yet.", or nothing when none was ever set. */
export function priorityWho(a: Answered & { priority: Priority }): string {
  if (!a.saved) return a.priority === '' ? 'Priority taken off. Not saved yet.' : 'Priority not saved yet.';
  if (a.priority === '') return '';
  return a.by ? `Priority set by ${a.by}${onDay(a.on)}.` : '';
}

/** Bumped by the notice's "Open": every screen holding a waiting edge case opens, even one the PM folded. */
const Reveal = createContext(0);

/** D708 (2): one answer as `tests answer` takes it: a number from the server, a call, and for an edge case the PM's note. */
export type TestAnswer = (number: string, call: string, note?: string) => Promise<void>;

/** The Tests page (D708): loads the test map, sends each answer, and Save. */
export function TestsPage({ project }: { project: string }) {
  const [data, setData] = useState<Load<TestsData>>({ state: 'loading' });
  const [saved, setSaved] = useState<TestsSaved | null>(null);
  const reload = useCallback(async () => {
    try {
      setData({ state: 'ready', value: await getJson<TestsData>('/api/tests') });
    } catch (e) {
      setData({ state: 'error', message: (e as Error).message });
    }
  }, []);
  useEffect(() => { reload(); }, [reload]);

  if (data.state === 'loading') return <Header project={project} text="Reading the test map…" />;
  if (data.state === 'error') return <Header project={project} text={`The test map couldn't be read: ${data.message}`} alert />;
  const map = data.value;
  const answer: TestAnswer = async (number, call, note) => {
    await postJson('/api/tests/answer', { number, call, note: note ?? null, mapId: map.mapId });
    setSaved(null);
    await reload();
  };
  const save = async () => {
    const result = await postJson<TestsSaved>('/api/tests/save');
    setSaved(result);
    await reload();
  };
  return <TestsView data={map} project={project} onAnswer={answer} onSave={save} saved={saved} />;
}

function Header({ project, text, alert = false }: { project: string; text: string; alert?: boolean }) {
  return (
    <div className="page">
      <header className="page-header">
        <h1>Test coverage</h1>
        <p className="subtitle" role={alert ? 'alert' : 'status'}>{project ? `${project}: ` : ''}{text}</p>
      </header>
    </div>
  );
}

const rowId = (number: string) => `area-${number.replace(/[^0-9a-zA-Z]+/g, '-')}`;

export function TestsView({ data, project, onAnswer, onSave, saved = null, initialFilter = 'all' }: {
  data: TestsData;
  project: string;
  onAnswer: TestAnswer;
  onSave: () => Promise<void>;
  saved?: TestsSaved | null;
  initialFilter?: TestFilter;
}) {
  const [filter, setFilter] = useState<TestFilter>(initialFilter);
  const [open, setOpen] = useState<Record<string, boolean>>({});
  const [reveal, setReveal] = useState(0);
  const toggle = (n: string) => setOpen((o) => ({ ...o, [n]: !o[n] }));
  const waiting = data.areas.filter((a) => waitingInArea(a) > 0);
  const shown = data.areas.filter((a) => keepArea(a, filter));

  // "Open" on the notice opens each area with an edge case waiting, under All, and goes to the first.
  const openWaiting = () => {
    setFilter('all');
    setOpen((o) => ({ ...o, ...Object.fromEntries(waiting.map((a) => [a.number, true])) }));
    setReveal((r) => r + 1);
    // Two frames: the areas open, then their screens do.
    requestAnimationFrame(() => requestAnimationFrame(() => {
      const first = document.querySelector<HTMLElement>('.edge-case.waiting');
      first?.scrollIntoView({ block: 'center' });
      first?.querySelector('button')?.focus({ preventScroll: true });
    }));
  };

  return (
    <Reveal.Provider value={reveal}>
    <div className="page">
      <header className="page-header">
        <h1>Test coverage</h1>
        <p className="subtitle">
          {project ? `${project}'s` : 'The app’s'} tests, area by area. {data.ranked} of {data.areas.length} {data.areas.length === 1 ? 'area has' : 'areas have'} a priority.
        </p>
        <p className="guidance">
          Areas marked Critical or Important are worked on first: their behaviours put in plain words, their edge cases looked for, and missing tests written.
          Each area has a suggestion from what its code does; use it or pick another.
        </p>
      </header>

      {data.casesWaiting > 0 && (
        <div className="notice">
          <Attention className="notice-icon" />
          <span className="notice-text">
            <strong>
              {data.casesWaiting === 1 ? 'An edge case waits for your answer' : `${data.casesWaiting} edge cases wait for your answer`}
              {waiting.length === 1 ? ` in ${waiting[0].name}.` : '.'}
            </strong>
          </span>
          <button type="button" className="link-button" onClick={openWaiting}>Open</button>
        </div>
      )}

      <section className="sections" aria-labelledby="areas-heading">
        <div className="sections-head">
          <h2 id="areas-heading">Areas</h2>
          <div role="group" aria-label="Show" className="tabs">
            {filters.map(([f, label]) => (
              <button key={f} type="button" className="tab" aria-pressed={f === filter} onClick={() => setFilter(f)}>{label}</button>
            ))}
          </div>
        </div>
        <p className="visually-hidden" aria-live="polite">
          {filter === 'all' ? '' : `Showing ${shown.length} areas: ${filters.find(([f]) => f === filter)![1]}.`}
        </p>
        {shown.length === 0 ? (
          <p className="empty">No area matches this filter.</p>
        ) : (
          <div className="list">
            <table className="test-table">
              <thead>
                <tr>
                  <th scope="col">Area</th>
                  <th scope="col">Coverage</th>
                  <th scope="col">Priority</th>
                </tr>
              </thead>
              {shown.map((a) => (
                <AreaRows key={a.number} area={a} open={!!open[a.number]} onToggle={() => toggle(a.number)} onAnswer={onAnswer} />
              ))}
            </table>
          </div>
        )}
      </section>

      <SaveBar data={data} saved={saved} onSave={onSave} />
    </div>
    </Reveal.Provider>
  );
}

function CoverageTag({ coverage }: { coverage: Coverage }) {
  return <span className={`tag tag-cov-${coverage}`}>{coverageWords[coverage]}</span>;
}

function AreaRows({ area, open, onToggle, onAnswer }: { area: TestArea; open: boolean; onToggle: () => void; onAnswer: TestAnswer }) {
  const id = rowId(area.number);
  const waits = waitingInArea(area);
  return (
    <tbody id={id}>
      <tr className="t-row">
        <th scope="row" className="t-name">
          <button type="button" className="t-head" aria-expanded={open} aria-controls={open ? `${id}-detail` : undefined} onClick={onToggle}>
            <ChevronRight className={open ? 'chevron open' : 'chevron'} />
            <span className="row-main">
              <span className="row-name">{area.name}</span>
              {area.priority === '' && area.suggested && (
                <span className="row-why">Suggested: {priorityWords[area.suggested.call]}. {area.suggested.brief}</span>
              )}
              {waits > 0 && <span className="row-why">{waits === 1 ? 'An edge case waits for your answer.' : `${waits} edge cases wait for your answer.`}</span>}
            </span>
          </button>
        </th>
        <td className="t-coverage"><CoverageTag coverage={area.coverage} /></td>
        <td className="t-priority">
          <PriorityPicker label={`Priority for ${area.name}`} value={area.priority} saved={area.saved} none="Not set"
            onPick={(p) => onAnswer(area.number, p || 'clear')}
            suggested={area.priority === '' ? area.suggested?.call : undefined} />
        </td>
      </tr>
      {open && (
        <tr className="t-detail" id={`${id}-detail`}>
          <td colSpan={3}>
            <AreaDetail area={area} onAnswer={onAnswer} />
          </td>
        </tr>
      )}
    </tbody>
  );
}

/** A priority as a select: changing it back is the undo (D708). "Not saved" beside it until Save. */
function PriorityPicker({ label, value, saved, none, onPick, suggested }: {
  label: string; value: Priority; saved: boolean; none: string; onPick: (p: Priority) => Promise<void>;
  /** D709: offered as one click while nothing is set; never chosen for the PM. */
  suggested?: Exclude<Priority, ''>;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const pick = async (p: Priority) => {
    setBusy(true);
    setError(null);
    try {
      await onPick(p);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return (
    <span className="priority">
      <span className="priority-pick">
        <select aria-label={label} value={value} disabled={busy} onChange={(e) => pick(e.target.value as Priority)}>
          <option value="">{none}</option>
          {(Object.keys(priorityWords) as Exclude<Priority, ''>[]).map((p) => <option key={p} value={p}>{priorityWords[p]}</option>)}
        </select>
        {!saved && <span className="tag tag-unsaved">Not saved</span>}
      </span>
      {suggested && !busy && (
        <button type="button" className="link-button use-suggested" onClick={() => pick(suggested)}>
          Use {priorityWords[suggested]}
        </button>
      )}
      {busy && <span className="note" role="status">Recording…</span>}
      {error && <span className="answer-error" role="alert">{error}</span>}
    </span>
  );
}

/** D710 (3): an area with more than this many behaviours shows its screens folded, each opening to its behaviours. */
const foldAbove = 10;
const needsLook = (b: Behaviour) => waitingIn(b) > 0 || !b.saved || b.cases.some((c) => !c.saved);

/** The server's order, cut into runs of one screen each. */
export function byScreen(behaviours: Behaviour[]): { screen: string; behaviours: Behaviour[] }[] {
  const out: { screen: string; behaviours: Behaviour[] }[] = [];
  for (const b of behaviours) {
    const last = out[out.length - 1];
    if (last && last.screen === b.screen) last.behaviours.push(b);
    else out.push({ screen: b.screen, behaviours: [b] });
  }
  return out;
}

function AreaDetail({ area, onAnswer }: { area: TestArea; onAnswer: TestAnswer }) {
  const who = priorityWho(area);
  const same = area.priority === '' ? 'Same as the area' : `Same as the area (${priorityWords[area.priority]})`;
  const folded = area.behaviours.length > foldAbove;
  const screens = byScreen(area.behaviours);
  return (
    <div className="area-detail">
      <p className="area-said">{area.said}{who ? ` ${who}` : ''}</p>
      {area.suggested && (
        <p className="area-said">Code suggests {priorityWords[area.suggested.call]}: {area.suggested.why}</p>
      )}
      {area.behaviours.length === 0 ? (
        <p className="note">No behaviours of its own: this is code other areas share.</p>
      ) : (
        <div className="behaviours-block">
          <h4 className="behaviours-title">Behaviours, by screen</h4>
          {area.behaviours.some((b) => b.codeName) && (
            <p className="note">
              Named from the app’s buttons and code until an AI describes them in plain words, which it does for areas marked Critical or Important.
            </p>
          )}
          <div className="screens">
            {screens.map((g) => (
              <ScreenGroup key={g.screen} screen={g.screen} behaviours={g.behaviours} folded={folded} same={same} onAnswer={onAnswer} />
            ))}
          </div>
        </div>
      )}
    </div>
  );
}

function ScreenGroup({ screen, behaviours, folded, same, onAnswer }: {
  screen: string; behaviours: Behaviour[]; folded: boolean; same: string; onAnswer: TestAnswer;
}) {
  // Folded screens start closed, except one with an edge case waiting or an answer not saved.
  const [open, setOpen] = useState(!folded || behaviours.some(needsLook));
  const reveal = useContext(Reveal);
  const waits = behaviours.some((b) => waitingIn(b) > 0);
  useEffect(() => { if (reveal > 0 && waits) setOpen(true); }, [reveal, waits]);
  const id = `screen-${behaviours[0].number.replace(/[^0-9a-zA-Z]+/g, '-')}`;
  return (
    <section className="screen-group" aria-labelledby={`${id}-name`}>
      {folded ? (
        <button type="button" className="screen-head" aria-expanded={open} aria-controls={open ? id : undefined} onClick={() => setOpen(!open)}>
          <ChevronRight className={open ? 'chevron open' : 'chevron'} />
          <span className="row-main">
            <span className="screen-name" id={`${id}-name`}>{screen}</span>
            <span className="row-why">{behaviours.length === 1 ? '1 behaviour' : `${behaviours.length} behaviours`}</span>
          </span>
        </button>
      ) : (
        <h5 className="screen-title" id={`${id}-name`}>{screen}</h5>
      )}
      {open && (
        <ul className="behaviours" id={id}>
          {behaviours.map((b) => (
            <li key={b.number} className="behaviour">
              <div className="behaviour-head">
                <span className="behaviour-main">
                  <span className="behaviour-name"><Inline text={b.name} /></span>
                  {b.risksSaid && <span className="row-why">{b.risksSaid}</span>}
                  {b.spec && <span className="row-why">The FSD: “<Inline text={b.spec} />”</span>}
                </span>
                <CoverageTag coverage={b.coverage} />
                <PriorityPicker label={`Priority for ${b.name}`} value={b.priority} saved={b.saved}
                  none={same} onPick={(p) => onAnswer(b.number, p || 'clear')} />
              </div>
              {b.cases.length > 0 && (
                <ul className="edge-cases" aria-label={`Edge cases for ${b.name}`}>
                  {b.cases.map((c) => <EdgeCaseItem key={c.number} c={c} onAnswer={onAnswer} />)}
                </ul>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

/** The PM's answer on an edge case, in one sentence: who and when, the answer in bold, the note. */
export function caseSentence(c: EdgeCase): { lead: string; decision: string; tail: string } {
  const decision = c.answer === 'gap' ? 'a real problem' : 'fine as it is';
  // The note ends the sentence when it ends in its own full stop: "“… is saved.”", never "“… is saved.”.".
  const note = c.note ? `: “${c.note}”` : '';
  const stop = /[.!?]$/.test(c.note ?? '') ? '' : '.';
  const draft = c.saved ? '' : ' Not saved yet.';
  if (c.ofArea) return { lead: c.by ? `${c.by} answered for the whole area${onDay(c.on)}: ` : 'Answered for the whole area: ', decision, tail: `${note}${stop}${draft}` };
  if (c.by && c.saved) return { lead: `${c.by} said${onDay(c.on)}: `, decision, tail: `${note}${stop}` };
  return { lead: 'Answered: ', decision, tail: `${note}${stop}${draft}` };
}

function EdgeCaseItem({ c, onAnswer }: { c: EdgeCase; onAnswer: TestAnswer }) {
  const [editing, setEditing] = useState(false);
  const [gap, setGap] = useState(false);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const waiting = c.answer === null;
  const asking = waiting || editing;

  const send = async (call: string, words?: string) => {
    setBusy(true);
    setError(null);
    try {
      await onAnswer(c.number, call, words);
      setEditing(false);
      setGap(false);
      setNote('');
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const s = waiting ? null : caseSentence(c);
  return (
    <li className={waiting ? 'edge-case finding waiting' : 'edge-case finding'}>
      <div className="edge-case-text">
        <span className="finding-label">{c.name}.</span> <Inline text={c.text} />
        {c.own && <span className="note"> The AI’s own case: code checked the lines it read, not that the risk is real, so your answer decides.</span>}
        {c.stale && <span className="note"> The code it cited has changed since; check it still holds.</span>}
      </div>
      <div className={asking ? 'ruling-strip waiting' : 'ruling-strip'}>
        {s && (
          <p className="finding-ruling">
            {s.lead}<strong>{s.decision}</strong>{s.tail}
          </p>
        )}
        {asking ? (
          <div className="answer">
            {waiting && <p className="how-to-rule">Is this a real problem in the app?{c.saved ? '' : ' Your answer was taken back. Not saved yet.'}</p>}
            <div className="answer-buttons">
              <button type="button" className="button button-secondary" aria-pressed={gap} disabled={busy}
                onClick={() => { setGap(true); if (!gap && c.answer === 'gap' && !c.ofArea) setNote(c.note ?? ''); }}>
                A real problem
              </button>
              <button type="button" className="button button-secondary" disabled={busy} onClick={() => send('fine')}>
                Fine as it is
              </button>
              {editing && !c.ofArea && (
                <button type="button" className="link-button" disabled={busy} onClick={() => send('clear')}>Take the answer back</button>
              )}
              {editing && <button type="button" className="link-button" disabled={busy} onClick={() => { setEditing(false); setGap(false); }}>Cancel</button>}
            </div>
            {gap && (
              <div className="answer-words">
                <label htmlFor={`note-${c.number}`}>What should happen instead? (optional)</label>
                <textarea id={`note-${c.number}`} rows={2} value={note} onChange={(e) => setNote(e.target.value)} />
                <div className="answer-actions">
                  <button type="button" className="button button-primary" disabled={busy} onClick={() => send('gap', note.trim() || undefined)}>
                    Record answer
                  </button>
                </div>
              </div>
            )}
          </div>
        ) : (
          <button type="button" className="link-button" onClick={() => setEditing(true)}>
            {c.ofArea ? 'Answer for this behaviour' : 'Change answer'}
          </button>
        )}
        {busy && <p className="note" role="status">Recording your answer…</p>}
        {error && <p className="answer-error" role="alert">{error}</p>}
      </div>
    </li>
  );
}

/** D708 (3): its own Save, one commit of the test answers and pages, never pushed. */
function SaveBar({ data, saved, onSave }: { data: TestsData; saved: TestsSaved | null; onSave: () => Promise<void> }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<{ message: string; details: string[] } | null>(null);
  if (data.unsaved === 0 && !saved?.saved) return null;
  if (data.unsaved === 0 && saved?.saved)
    return (
      <div className="save-bar" role="status">
        <span>
          Saved as {saved.by} on branch <code>{saved.branch}</code> (commit <code>{saved.commit}</code>). Nothing was pushed.
        </span>
      </div>
    );
  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await onSave();
    } catch (e) {
      setError({ message: (e as Error).message, details: e instanceof ApiError ? e.details : [] });
    } finally {
      setBusy(false);
    }
  };
  const count = data.unsaved === 1 ? '1 answer is' : `${data.unsaved} answers are`;
  return (
    <div className="save-bar" role="region" aria-label="Not saved yet">
      <span>
        <strong>{count} not saved yet.</strong>{' '}
        {data.user
          ? <>They count once saved, as a commit by {data.user}{data.branch ? <> on <code>{data.branch}</code></> : null}. Nothing is pushed.</>
          : <>Git doesn’t know your name on this computer, so a save couldn’t say who answered. Run <code>git config --global user.name "Your Name"</code>, then reload.</>}
        {busy && <span role="status"> Saving…</span>}
        {error && (
          <span className="answer-error" role="alert">
            {' '}{error.message}{error.details.length > 0 ? ` ${error.details.join('; ')}` : ''}
          </span>
        )}
      </span>
      <button type="button" className="button button-primary" disabled={!data.user || busy} onClick={save}>Save</button>
    </div>
  );
}
