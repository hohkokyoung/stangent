import { createContext, useContext, useEffect, useState } from 'react';
import type { Answered, Behaviour, FeatureRank, BehaviourRule, RuleTag, Coverage, EdgeCase, Priority, RuleMark, TestArea, TestsData, TestsSaved } from './types';
import { ApiError, postJson } from './api';
import { ChevronRight } from './icons';
import { Dot, Inline } from './TruthMap';

// D708 (1): the server decides the word; the page only says it (DESIGN.md's status words).
export const coverageWords: Record<Coverage, string> = {
  none: 'None', 'very-low': 'Very low', low: 'Low', medium: 'Medium', high: 'High', 'not-measured': 'Not measured',
};
export const priorityWords: Record<Exclude<Priority, ''>, string> = { critical: 'Critical', important: 'Important', 'not-needed': 'Not needed' };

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

/** Bumped by "Open": every screen holding a waiting edge case opens, even one the PM folded. */
const Reveal = createContext(0);

/** D708 (2): one answer as `tests answer` takes it: a number from the server, a call, and for an edge case the PM's note. */
export type TestAnswer = (number: string, call: string, note?: string, weight?: 'serious' | 'minor') => Promise<void>;

/**
 * D714, D719: one area of the app on the main page: where its tests stand in one sentence, its priority (with code's
 * suggestion, D709), then its behaviours by screen (D710), each opening to its three parts (D713) and its edge cases.
 * Its own Save (D708): one commit of the test answers and pages, apart from the FSD's.
 */
export function AreaView({ area, data, title, onAnswer, onSaved, onSave = () => postJson<TestsSaved>('/api/tests/save') }: {
  area: TestArea; data: TestsData; title: string; onAnswer: TestAnswer; onSaved?: () => Promise<void>;
  /** Save's call; the page tests give their own. */
  onSave?: () => Promise<TestsSaved>;
}) {
  const waits = waitingInArea(area);
  return (
    <article className="section-view area-view" aria-labelledby="area-title">
      <header className="page-header">
        <h1 id="area-title" tabIndex={-1}>{title}</h1>
        <p className="subtitle">
          Tests: {coverageWords[area.coverage]}. {area.said}
          {waits > 0 && (waits === 1 ? ' An edge case waits for your answer.' : ` ${waits} edge cases wait for your answer.`)}
        </p>
      </header>
      <AreaBody area={area} title={title} onAnswer={onAnswer} />
      <TestsSave data={data} onSaved={onSaved} onSave={onSave} />
    </article>
  );
}

/** What a set of behaviours is ranked as: an FSD section (D757), a feature the FSD has no section for (D768), or what is left of a part
 * of the app. */
export type RankedAs = 'area' | 'section' | 'feature';

/** D738: a part of the app's priority and its behaviours, with no page header: opened inside a Tests tab. */
export function AreaBody({ area, title, onAnswer }: { area: TestArea; title: string; onAnswer: TestAnswer }) {
  return (
    <>
      <RankBox rank={area} title={title} as="area" behaviours={area.behaviours} onAnswer={onAnswer} />
      <AreaDetail area={area} onAnswer={onAnswer} as="area" />
    </>
  );
}

/** D768: the one priority of a feature, for everything in it: who set it, what code suggests, and what it does. */
export function RankBox({ rank, title, as, behaviours, onAnswer }: { rank: FeatureRank; title: string; as: RankedAs; behaviours: Behaviour[]; onAnswer: TestAnswer }) {
  const who = priorityWho(rank);
  // Ranks given to parts of the app before they went by feature count until the feature has its own.
  const older = as !== 'area' && rank.priority === '' && behaviours.some((b) => b.priority === '' && b.inheritsFrom === 'area');
  return (
    <div className="area-priority">
      <span className="side-label">Priority</span>
      <PriorityPicker label={`Priority for ${title}`} value={rank.priority} saved={rank.saved} none="Not set"
        onPick={(p) => onAnswer(rank.number, p || 'clear')} suggested={rank.priority === '' ? rank.suggested?.call : undefined} />
      {who && <p className="note">{who}</p>}
      {older && <p className="note">Until you set one, the priorities given earlier, before each feature had its own, still count.</p>}
      {rank.suggested && <p className="note">Code suggests {priorityWords[rank.suggested.call]}: {rank.suggested.why}</p>}
      <p className="note">
        {as === 'area' ? 'It covers what is listed here' : 'It covers everything below'}. What is Critical or Important is worked on first: put in plain words, its edge cases looked for, and missing tests written.
        {as === 'area' && rank.priority !== '' && ' It also counts for features that were in this part of the app and have no priority of their own.'}
      </p>
    </div>
  );
}

/** D708: the tests' own Save, shown once wherever test answers are given (D738: once under a Tests tab). */
export function TestsSave({ data, onSaved, onSave = () => postJson<TestsSaved>('/api/tests/save') }: {
  data: TestsData; onSaved?: () => Promise<void>; onSave?: () => Promise<TestsSaved>;
}) {
  const [saved, setSaved] = useState<TestsSaved | null>(null);
  // A new answer after a save shows the "not saved" bar again (unsaved > 0), so the old "Saved as" note can't linger.
  const save = async () => { setSaved(await onSave()); await onSaved?.(); };
  return <SaveBar data={data} saved={data.unsaved > 0 ? null : saved} onSave={save} />;
}

/** D724, D729: on the main page every status is a dot and its word, coverage too. */
const coverageTone: Record<Coverage, string> = { none: 'neutral', 'very-low': 'warn', low: 'low', medium: 'info', high: 'ok', 'not-measured': 'neutral' };
function CoverageTag({ coverage }: { coverage: Coverage }) {
  return <Dot tone={coverageTone[coverage]} word={`Tests: ${coverageWords[coverage]}`} />;
}

/** A priority as a select: changing it back is the undo (D708). "Not saved" beside it until Save. */
export function PriorityPicker({ label, value, saved, none, onPick, suggested }: {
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

/** The rank a behaviour takes with none of its own, named by whose it is (D757, D768). */
export function sameAs(b: Behaviour, as: RankedAs, rank: Priority): string {
  const from = b.inheritsFrom ?? as;
  const taken = b.inheritsFrom ? b.inherits ?? '' : rank;
  if (from === 'area' && as !== 'area' && taken !== '') return `As set earlier (${priorityWords[taken]})`;
  return `Same as the ${from}${taken === '' ? '' : ` (${priorityWords[taken]})`}`;
}

export function AreaDetail({ area, onAnswer, as }: { area: TestArea; onAnswer: TestAnswer; as: RankedAs }) {
  const same = (b: Behaviour) => sameAs(b, as, area.priority);
  const folded = area.behaviours.length > foldAbove;
  const screens = byScreen(area.behaviours);
  return (
    <div className="area-detail">
      {area.behaviours.length === 0 ? (
        <p className="note">No behaviours of its own: this is code other areas share.</p>
      ) : (
        <div className="behaviours-block">
          <h2 className="behaviours-title">Behaviours, by screen</h2>
          {area.behaviours.some((b) => b.codeName) && (
            <p className="note">
              Named from the app’s buttons and code until an AI describes them in plain words, which it does for what is marked Critical or Important.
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

export function ScreenGroup({ screen, behaviours, folded, same, onAnswer }: {
  screen: string; behaviours: Behaviour[]; folded: boolean; same: (b: Behaviour) => string; onAnswer: TestAnswer;
}) {
  // Folded screens start closed, except one with an edge case waiting or an answer not saved.
  const [open, setOpen] = useState(!folded || behaviours.some(needsLook));
  const reveal = useContext(Reveal);
  const waits = behaviours.some((b) => waitingIn(b) > 0);
  useEffect(() => { if (reveal > 0 && waits) setOpen(true); }, [reveal, waits]);
  const id = `screen-${behaviours[0].number.replace(/[^0-9a-zA-Z]+/g, '-')}`;
  // D739: a risk sentence every behaviour of the screen shares is said once, under the screen; a behaviour says its own
  // only where it differs.
  // D740 (3): never over a behaviour whose risks are named one by one.
  const shared = behaviours.every((b) => b.cases.length === 0 && b.risksSaid && b.risksSaid === behaviours[0].risksSaid) ? behaviours[0].risksSaid : null;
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
      {open && shared && <p className="note screen-risk">{shared}</p>}
      {open && (
        <ul className="behaviours" id={id}>
          {behaviours.map((b) => <BehaviourItem key={b.number} b={b} same={same(b)} onAnswer={onAnswer} shared={shared} />)}
        </ul>
      )}
    </section>
  );
}

const ruleWords: Record<RuleMark, [string, string]> = {
  checks: ['Tested', 'ok'], runs: ['Partly tested', 'low'], read: ['Read, not proven', 'low'], none: ['Not tested', 'warn'],
  unmeasured: ['Not measured', 'neutral'], handled: ['Handled in code, not measured', 'neutral'],
};

/** D715: the tag in the PM's words, as the written page says it. */
const tagWords: Record<RuleTag, string> = { access: 'Access', input: 'Input check', business: 'Business rule' };

function Rules({ title, rules, none }: { title: string; rules: BehaviourRule[]; none: string }) {
  return (
    <div className="part">
      <h4 className="part-title">{title}</h4>
      {rules.length === 0 ? <p className="note">{none}</p> : (
        <ul className="rules">
          {rules.map((r, i) => (
            <li key={i} className="rule">
              <span className={r.code ? 'rule-text code-words' : 'rule-text'}>
                {r.tag && <span className="note">{tagWords[r.tag]}: </span>}
                {r.code ? <code>{r.text}</code> : <Inline text={r.text} />}
              </span>
              <Dot tone={ruleWords[r.mark][1]} word={ruleWords[r.mark][0]} />
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

/** D714 (2): one line per behaviour (its name clamped to two lines until D717's short names), opening to D713's three
 * parts: what the app does, who may do it, what could go wrong (the edge cases to answer first). */
function BehaviourItem({ b, same, onAnswer, shared = null }: {
  b: Behaviour; same: string; onAnswer: TestAnswer; shared?: string | null;
}) {
  const reveal = useContext(Reveal);
  const waits = waitingIn(b) > 0;
  const [open, setOpen] = useState(waits);
  useEffect(() => { if (reveal > 0 && waits) setOpen(true); }, [reveal, waits]);
  const id = `behaviour-${b.number.replace(/[^0-9a-zA-Z]+/g, '-')}`;
  const p = b.parts;
  // D739: a behaviour with nothing under it (no risk of its own, no FSD sentence, no parts, no edge cases) has no chevron:
  // an arrow that opens nothing is noise.
  // D740 (3): where the writer named this behaviour's risks one by one (its edge cases, each weighed), they stand in for
  // the generic risk line.
  const risk = b.cases.length === 0 && b.risksSaid !== shared ? b.risksSaid : null;
  // D717: the short name on the row; the full sentence shows when opened.
  const longer = !!b.shortName && b.shortName !== b.name;
  const opens = !!risk || longer || !!b.spec || !!p || b.cases.length > 0;
  const main = (
    <span className="behaviour-main">
      <span className="behaviour-name" title={b.name}><Inline text={b.shortName || b.name} /></span>
      {behaviourLine(b) && <span className="row-why">{behaviourLine(b)}</span>}
    </span>
  );
  return (
    <li className="behaviour">
      <div className="behaviour-head">
        {opens ? (
          <button type="button" className="behaviour-open" aria-expanded={open} aria-controls={open ? id : undefined} onClick={() => setOpen(!open)}>
            <ChevronRight className={open ? 'chevron open' : 'chevron'} />
            {main}
          </button>
        ) : (
          <span className="behaviour-open still">{main}</span>
        )}
        <CoverageTag coverage={b.coverage} />
        <PriorityPicker label={`Priority for ${b.name}`} value={b.priority} saved={b.saved}
          none={same} onPick={(pr) => onAnswer(b.number, pr || 'clear')} />
      </div>
      {b.testMark && (
        <div className="test-mark">
          <Dot tone={b.testMark.word === 'No tests to remove' ? 'neutral' : 'warn'} word={b.testMark.word} />
          {/* A ruling on the whole feature is said once, over its tests. */}
          <p className="note">{b.testMark.feature ? '' : `${b.testMark.why} `}{b.testMark.todo}</p>
          {b.testMark.tests.length + b.testMark.shared.length > 0 && (
            <p className="note">{[...b.testMark.tests.map((t) => ({ t, shared: false })), ...b.testMark.shared.map((t) => ({ t, shared: true }))].slice(0, 6).map(({ t, shared }, i) => (
              <span key={t}>{i > 0 && ', '}<code title={t}>{t.slice(t.lastIndexOf('.') + 1)}</code>{shared && b.testMark!.tests.length > 0 && ' (check this one)'}</span>
            ))}{b.testMark.tests.length + b.testMark.shared.length > 6 && ` and ${b.testMark.tests.length + b.testMark.shared.length - 6} more`}</p>
          )}
        </div>
      )}
      {open && opens && (
        <div className="behaviour-parts" id={id}>
          {longer && <p><Inline text={b.name} /></p>}
          {risk && <p className="note">{risk}</p>}
          {b.spec && <p className="note">The FSD: “<Inline text={b.spec} />”</p>}
          {/* Not described yet: "Behaviours, by screen" says so once for the area, not every behaviour. */}
          {p && (
            <>
              <Rules title="What the app does" rules={p.does} none="Nothing recorded." />
              <Rules title="Who may do it" rules={p.access} none="No check of its own on who may do it." />
            </>
          )}
          {/* Nothing looked for yet: no heading over nothing; the area's header says Critical and Important come first. */}
          {(b.cases.length > 0 || p) && <div className="part">
            <h4 className="part-title">What could go wrong</h4>
            {b.cases.length > 0 && (
              <ul className="edge-cases" aria-label={`Edge cases for ${b.name}`}>
                {b.cases.map((c) => <EdgeCaseItem key={c.number} c={c} onAnswer={onAnswer} />)}
              </ul>
            )}
            {p && p.handled.length > 0 && (
              <p className="note">Already handled by the app: {p.handled.map((h, i) => <span key={i}>{i > 0 && '; '}{h.kind.toLowerCase()} (<Inline text={h.by} />)</span>)}.</p>
            )}
            {p && p.quiet.length > 0 && <p className="note">Judged no real risk here: {p.quiet.map((k) => k.toLowerCase()).join(', ')}.</p>}
            {p && b.cases.length === 0 && p.handled.length === 0 && p.quiet.length === 0 && <p className="note">Nothing found: this behaviour saves nothing and takes no id or text.</p>}
          </div>}
        </div>
      )}
    </li>
  );
}

/** D714 (2): a behaviour's one line: its rules tested and not, and what waits. */
export function behaviourLine(b: Behaviour): string {
  const rules = b.parts ? [...b.parts.does, ...b.parts.access] : [];
  const tested = rules.filter((r) => r.mark === 'checks').length;
  const bits: string[] = [];
  if (rules.length > 0) bits.push(`${rules.length} ${rules.length === 1 ? 'rule' : 'rules'}: ${tested} tested, ${rules.length - tested} not`);
  const w = waitingIn(b);
  if (w > 0) bits.push(w === 1 ? '1 edge case waiting' : `${w} edge cases waiting`);
  // D740 (3): how many named risks are serious, so the row says which behaviour to look at first.
  // A case the PM answered "fine as it is" isn't a risk any more.
  const serious = b.cases.filter((c) => c.weight === 'serious' && c.answer !== 'fine').length;
  if (serious > 0) bits.push(serious === 1 ? '1 serious risk' : `${serious} serious risks`);
  return bits.length ? `${bits.join('. ')}.` : '';
}

/** D742: why a case has its weight, and whose it is. */
export function weightSaid(c: EdgeCase): string {
  if (c.weightBy === 'pm') return 'Your weight.';
  const why = c.weightWhy ? c.weightWhy.replace(/[.!?]?$/, '.') : '';
  return c.weightBy === 'code' ? `${why} Code makes access risks serious.`.trim() : `${why} The AI's weight; you can change it.`.trim();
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

  const send = async (call: string, words?: string, weight?: 'serious' | 'minor') => {
    setBusy(true);
    setError(null);
    try {
      // D742: the PM's own weight is kept when they change their answer.
      const kept = weight ?? (c.weightBy === 'pm' && call !== 'clear' ? c.weight ?? undefined : undefined);
      await (kept ? onAnswer(c.number, call, words, kept) : onAnswer(c.number, call, words));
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
        {c.weight && <><Dot tone={c.weight === 'serious' ? 'warn' : 'neutral'} word={c.weight === 'serious' ? 'Serious' : 'Minor'} />{' '}</>}
        <span className="finding-label">{c.name}.</span> <Inline text={c.text} />
        {c.weight && <span className="note"> {weightSaid(c)}</span>}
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
          <>
            <button type="button" className="link-button" onClick={() => setEditing(true)}>
              {c.ofArea ? 'Answer for this behaviour' : 'Change answer'}
            </button>
            {/* D742: the PM changes a weight with one click, kept with their answer. */}
            {!c.ofArea && c.answer && (
              <button type="button" className="link-button" disabled={busy}
                onClick={() => send(c.answer!, c.note ?? undefined, c.weight === 'serious' ? 'minor' : 'serious')}>
                {c.weight === 'serious' ? 'Mark as minor' : 'Mark as serious'}
              </button>
            )}
          </>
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
