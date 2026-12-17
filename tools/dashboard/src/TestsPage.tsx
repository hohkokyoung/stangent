import { createContext, useContext, useState, type ReactNode } from 'react';
import type { Answered, Behaviour, BehaviourParts, FeatureRank, BehaviourRule, Coverage, EdgeCase, Priority, RuleMark, TestArea, TestsData, TestsSaved } from './types';
import { ApiError, postJson } from './api';
import { ChevronRight, Flag } from './icons';
import { Select } from './Select';
import { Dot, Inline } from './TruthMap';
import { dayOf, listed, noGitName } from './words';

// D708 (1): the server decides the word; the page only says it (DESIGN.md's status words).
export const coverageWords: Record<Coverage, string> = {
  none: 'None', 'very-low': 'Very low', low: 'Low', medium: 'Medium', high: 'High', 'not-measured': 'Not measured',
};
export const priorityWords: Record<Exclude<Priority, ''>, string> = { critical: 'Critical', important: 'Important', 'not-needed': 'Not needed' };

/** Edge cases waiting for the PM's answer (none given, for the behaviour or its area). */
const waitingIn = (b: Behaviour) => b.cases.filter((c) => c.answer === null).length;
const waitingInArea = (a: TestArea) => a.behaviours.reduce((n, b) => n + waitingIn(b), 0);

const onDay = (on?: string) => (on ? ` on ${dayOf(on)}` : '');

/** Who set a priority, in words: "Set by Pat on 18 Nov 2026.", "Not saved yet.", or nothing when none was ever set. */
export function priorityWho(a: Answered & { priority: Priority }): string {
  if (!a.saved) return a.priority === '' ? 'Priority taken off. Not saved yet.' : 'Priority not saved yet.';
  if (a.priority === '') return '';
  return a.by ? `Priority set by ${a.by}${onDay(a.on)}.` : '';
}

/** D708 (2): one answer as `tests answer` takes it: a number from the server, a call, and for an edge case the PM's note. */
export type TestAnswer = (number: string, call: string, note?: string) => Promise<void>;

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
          {waits > 0 && (waits === 1 ? ' An edge case waits on you.' : ` ${waits} edge cases wait on you.`)}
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
      <span className="field-label">Priority</span>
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
export const coverageTone: Record<Coverage, string> = { none: 'neutral', 'very-low': 'warn', low: 'low', medium: 'info', high: 'ok', 'not-measured': 'neutral' };
function CoverageCell({ coverage }: { coverage: Coverage }) {
  // D770: the column's title says "Tests"; a screen reader and a phone, which has no columns, get it on the row.
  return <span className="dot-word tests-cell"><span className={`dot dot-${coverageTone[coverage]}`} aria-hidden="true" /><span><span className="tests-word">Tests: </span>{coverageWords[coverage]}</span></span>;
}

/** A priority as a drop-down: changing it back is the undo (D708). "Not saved" beside it until Save. */
export function PriorityPicker({ label, value, saved, none, onPick, suggested, quiet = false, says = 'Give it its own priority', words = priorityWords }: {
  label: string; value: Priority; saved: boolean; none: string; onPick: (p: Priority) => Promise<void>;
  /** D709: offered as one click while nothing is set; never chosen for the PM. */
  suggested?: Exclude<Priority, ''>;
  /** D770: one row of many: a flag until it has a priority of its own, then that word. */
  quiet?: boolean;
  /** What the flag is for, on hover and keyboard focus; and the three words, where "Not needed" needs saying in full (D774). */
  says?: string; words?: typeof priorityWords;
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
        <Select says={label} value={value} disabled={busy} onPick={pick} look={!quiet ? 'box' : value === '' ? 'flag' : 'row'} hint={says} icon={<Flag />}
          choices={[{ value: '' as Priority, label: none }, ...(Object.keys(priorityWords) as Exclude<Priority, ''>[]).map((p) => ({ value: p as Priority, label: words[p], short: priorityWords[p] }))]} />
        {!saved && <Dot tone="neutral" word="Not saved" />}
      </span>
      {suggested && !busy && (
        <button type="button" className="link-button" onClick={() => pick(suggested)}>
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
  return `Same as ${from === 'area' ? 'this part of the app' : `the ${from}`}${taken === '' ? '' : ` (${priorityWords[taken]})`}`;
}

export function AreaDetail({ area, onAnswer, as }: { area: TestArea; onAnswer: TestAnswer; as: RankedAs }) {
  const same = (b: Behaviour) => sameAs(b, as, area.priority);
  const folded = area.behaviours.length > foldAbove;
  return (
    <div className="area-detail">
      {area.behaviours.length === 0 ? (
        <p className="note">No behaviours of its own: this is code other parts share.</p>
      ) : (
        <div className="behaviours-block">
          {/* D775: in a section they are what its sentences describe, beside "Not in the FSD yet". */}
          <header className="behaviours-head">
            <h2 className="behaviours-title">{as === 'section' ? 'In the FSD' : 'Behaviours'}</h2>
            {area.behaviours.some((b) => b.codeName) && <p className="note">Names come from the app's buttons and code until an AI writes plain ones.</p>}
          </header>
          {folded ? (
            <div className="screens">
              {byScreen(area.behaviours).map((g) => <ScreenGroup key={g.screen} screen={g.screen} behaviours={g.behaviours} same={same} onAnswer={onAnswer} />)}
            </div>
          ) : <div className="screens"><BehaviourList behaviours={area.behaviours} same={same} onAnswer={onAnswer} /></div>}
        </div>
      )}
    </div>
  );
}

/** A big area's screen, folded (D710 (3)). */
function ScreenGroup({ screen, behaviours, same, onAnswer }: {
  screen: string; behaviours: Behaviour[]; same: (b: Behaviour) => string; onAnswer: TestAnswer;
}) {
  // Folded screens start closed, except one with an edge case waiting or an answer not saved.
  const [open, setOpen] = useState(behaviours.some(needsLook));
  const id = `screen-${behaviours[0].number.replace(/[^0-9a-zA-Z]+/g, '-')}`;
  return (
    <section className="screen-group" aria-labelledby={`${id}-name`}>
      <button type="button" className="screen-head" aria-expanded={open} aria-controls={open ? id : undefined} onClick={() => setOpen(!open)}>
        <ChevronRight className={open ? 'chevron open' : 'chevron'} />
        <span className="row-main">
          <span className="screen-name" id={`${id}-name`}>{screen}</span>
          <span className="row-why">{behaviours.length === 1 ? '1 behaviour' : `${behaviours.length} behaviours`}</span>
        </span>
      </button>
      {open && <div id={id}><BehaviourList behaviours={behaviours} at={false} same={same} onAnswer={onAnswer} /></div>}
    </section>
  );
}

/** Where a behaviour is, as its row says it. A page opening names its page already. */
export function whereOf(b: Behaviour): string {
  return b.screen === 'Opening a page' ? '' : b.screen === 'Background jobs' ? 'Background job' : `On “${b.screen}”`;
}

/** Whether a row has more to show than fits on it: what an AI wrote about it (its rules, its edge cases, its full sentence). */
const rulesOf = (b: Behaviour) => (b.parts ? [...b.parts.does, ...b.parts.access] : []);
/** D791: a behaviour no AI has worded opens to the code's rules, when it has more than the usual way, which its row says already. */
const opensUp = (b: Behaviour) => (!!b.parts && (b.parts.worded !== false || rulesOf(b).length > 1)) || b.cases.length > 0 || (!!b.shortName && b.shortName !== b.name);

/** "Worth testing: it saves data." as a row's own line: "Saves data." */
export const riskLine = (said: string) => { const m = /^Worth testing: it (.)(.*)$/.exec(said); return m ? m[1].toUpperCase() + m[2] : said; };

/**
 * D770 (the owner: "the test is so messy, so hard to read … why is this a drop down for one sentence"): behaviours as one table,
 * a row each: what it is and where, how well tests cover it, its own priority. The column titles say once what every row repeated.
 */
export function BehaviourList({ behaviours, at = true, same, onAnswer }: {
  behaviours: Behaviour[]; /** Each row says its screen; not under a screen's own name. */ at?: boolean; same: (b: Behaviour) => string; onAnswer: TestAnswer;
}) {
  // D739: why they are worth testing is said once when every row would say the same.
  // D740 (3): never over a behaviour whose risks are named one by one.
  const first = behaviours[0].risksSaid;
  const shared = behaviours.length > 1 && first && behaviours.every((b) => b.cases.length === 0 && b.risksSaid === first) ? first : null;
  return (
    <div className="tests-list">
      <div className="tests-head" aria-hidden="true"><span>Behaviour</span><span>Tests</span><span>Priority</span></div>
      {shared && <p className="note screen-risk">{shared}</p>}
      <ul className="behaviours">
        {behaviours.map((b) => <BehaviourItem key={b.number} b={b} where={at ? whereOf(b) : ''} same={same(b)} onAnswer={onAnswer} shared={shared} />)}
      </ul>
    </div>
  );
}

const ruleWords: Record<RuleMark, [string, string]> = {
  checks: ['Tested', 'ok'], runs: ['Partly tested', 'low'], read: ['Read, not proven', 'low'], none: ['Not tested', 'warn'],
  unmeasured: ['Not measured', 'neutral'], handled: ['Not measured', 'neutral'],
};

/**
 * D774: the start of a sentence that says which case it is about, bold on its line so the eye runs down the starts: the "If …" or "When …" up to
 * its comma, else what the sentence is about, up to its verb. Null when code can't tell: the sentence then stands as it is.
 */
export function leadOf(text: string): [string, string] | null {
  const cut = (at: number): [string, string] => [text.slice(0, at), text.slice(at)];
  const wordsIn = (s: string) => s.trim().split(/\s+/).length;
  if (/^(If|When|While|Once|After|Before|Unless|Until)\s/.test(text)) {
    const commas = [...text.matchAll(/, /g)].map((m) => m.index);
    // "When adding, if …" goes on to the comma that ends the case; so does a list ("If the name, the date or the place is empty, …").
    const at = commas.find((i) => wordsIn(text.slice(0, i)) > 3 && !/^, (if|when|or|and) /.test(text.slice(i))) ?? commas[0];
    return at === undefined ? null : cut(at);
  }
  const verb = /\s(?:is|are|isn['’]t|aren['’]t|can|can['’]t|cannot|may|must|has|have|doesn['’]t|don['’]t|won['’]t|will|gets?)\s/.exec(text);
  if (!verb) return null;
  const lead = text.slice(0, verb.index);
  return wordsIn(lead) > 1 && !/,|\b(that|which|who|while|so|and|if|when)\b/.test(lead) ? cut(verb.index) : null;
}

function Sentence({ text, name }: { text: string; /** Stands at the start when the sentence has no start of its own to show. */ name?: string }) {
  const lead = leadOf(text);
  if (lead) return <><strong><Inline text={lead[0]} /></strong><Inline text={lead[1]} /></>;
  return <>{name && <><strong>{name}</strong>{' '}</>}<Inline text={text} /></>;
}

/** D774: a group under a behaviour's row: its name at the side, its lines beside it. */
function Part({ title, says, children }: { title: ReactNode; says?: string; children: ReactNode }) {
  return (
    <section className="part">
      <div className="part-side"><h3 className="part-title">{title}</h3>{says && <p className="note">{says}</p>}</div>
      <div className="part-lines">{children}</div>
    </section>
  );
}

const usualWay = (r: BehaviourRule) => /^The usual way, start to finish$/.test(r.text);

/** D773, D774: rules are rows of the table they are in: what it says, its tests, its own priority. The usual way says what the behaviour does. */
function Rules({ title, rules, none, usual, onAnswer }: {
  title: string; rules: BehaviourRule[]; none: string; /** The behaviour in one sentence, once an AI has written it. */ usual?: string; onAnswer: TestAnswer;
}) {
  return (
    <Part title={title}>
      {rules.length === 0 ? <p className="note part-none">{none}</p> : (
        <ul className="rules">
          {rules.map((r, i) => (
            <li key={r.number ?? i} className={r.priority === 'not-needed' ? 'rule sub-row set-aside' : 'rule sub-row'}>
              <span className="rule-text">
                {/* D715, D771: only the tag that says something: an access rule is under "Who may do it", and the rest are business rules. */}
                {r.tag === 'input' && <span className="note">Input check: </span>}
                {usualWay(r) ? <><strong>The usual way</strong>{usual && <>: <Inline text={usual} /></>}</> : r.code ? <code>{r.text}</code> : <Sentence text={r.text} />}
              </span>
              <Dot tone={ruleWords[r.mark][1]} word={ruleWords[r.mark][0]} />
              {r.number && (
                <PriorityPicker quiet label={`Priority for the rule: ${usualWay(r) ? 'The usual way' : r.text}`} value={r.priority ?? ''} saved={r.saved ?? true}
                  none="Same as the behaviour" onPick={(p) => onAnswer(r.number!, p || 'clear')} />
              )}
            </li>
          ))}
        </ul>
      )}
    </Part>
  );
}

/** D714 (2), D770: one row per behaviour, all of it in sight: only what an AI wrote about it (D713's three parts, its edge cases)
 * opens under it, so an arrow never hides a single sentence. */
function BehaviourItem({ b, where, same, onAnswer, shared = null }: {
  b: Behaviour; where: string; same: string; onAnswer: TestAnswer; shared?: string | null;
}) {
  const [open, setOpen] = useState(false);
  const id = `behaviour-${b.number.replace(/[^0-9a-zA-Z]+/g, '-')}`;
  const p = b.parts;
  // D740 (3): where the writer named this behaviour's risks one by one (its edge cases, each weighed), they stand in for
  // the generic risk line.
  const risk = b.cases.length === 0 && b.risksSaid !== shared ? b.risksSaid : null;
  // D717: the short name on the row; the full sentence shows when opened.
  const longer = !!b.shortName && b.shortName !== b.name;
  const opens = opensUp(b);
  const sentence = !b.codeName && !!p?.does.some(usualWay);
  const rules = rulesLine(b), line = behaviourLine(b);
  const main = (
    <span className="behaviour-main">
      <span className="behaviour-name" title={b.name}><Inline text={b.shortName || b.name} />{where && <span className="note behaviour-at"> {where}</span>}</span>
      {(rules || line) && <span className="row-why">{rules}{rules && line && ' '}{line && <span className={waitingIn(b) > 0 ? 'waits' : undefined}>{line}</span>}</span>}
      {risk && <span className="row-why">{riskLine(risk)}</span>}
      {b.spec && <span className="row-why">The FSD: “<Inline text={b.spec} />”</span>}
    </span>
  );
  // What handles a kind is named only when it isn't one of the rules listed just above.
  const unlisted = (by: string) => ([...(p?.does ?? []), ...(p?.access ?? [])].reduce((left, x) => left.replace(x.text.replace(/\.$/, ''), ''), by).replace(/[.\s]/g, '') === '' ? '' : by);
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
        <CoverageCell coverage={b.coverage} />
        <PriorityPicker quiet says={p && p.does.length + p.access.length > 0 ? 'Set the priority for all its rules' : undefined} label={`Priority for ${b.name}`} value={b.priority} saved={b.saved}
          none={same} onPick={(pr) => onAnswer(b.number, pr || 'clear')} />
      </div>
      {b.testMark && (
        // D776: a group like the ones a row opens to, but always in sight; its text keeps to the table's first column.
        <div className="behaviour-parts test-mark">
          <Part title={<Dot tone={b.testMark.word === 'No tests to remove' ? 'neutral' : 'warn'} word={b.testMark.word} />}>
            <div className="rule sub-row"><div className="rule-text">
              {/* A ruling on the whole feature is said once, over its tests. */}
              <p>{b.testMark.feature ? '' : `${b.testMark.why} `}{b.testMark.todo}</p>
              {b.testMark.tests.length + b.testMark.shared.length > 0 && (
                <p className="note">{[...b.testMark.tests.map((t) => ({ t, shared: false })), ...b.testMark.shared.map((t) => ({ t, shared: true }))].slice(0, 6).map(({ t, shared }, i) => (
                  <span key={t}>{i > 0 && ', '}<code title={t}>{t.slice(t.lastIndexOf('.') + 1)}</code>{shared && b.testMark!.tests.length > 0 && ' (check this one)'}</span>
                ))}{b.testMark.tests.length + b.testMark.shared.length > 6 && ` and ${b.testMark.tests.length + b.testMark.shared.length - 6} more`}</p>
              )}
            </div></div>
          </Part>
        </div>
      )}
      {open && opens && (
        <div className="behaviour-parts" id={id}>
          {/* The usual way says the full sentence; without rules, or while it is still the code's name, it stands on its own. */}
          {longer && !sentence && <p className="full-name"><Inline text={b.name} /></p>}
          {/* What waits on the PM comes first (DESIGN.md rule 1). Nothing looked for yet: no heading over nothing. */}
          {(b.cases.length > 0 || (p && p.worded !== false)) && (
            <Part title="Edge cases" says={b.cases.length > 0 ? 'Found by an AI. You decide if each matters.' : undefined}>
              {b.cases.length > 0 && (
                <ul className="rules" aria-label={`Edge cases for ${b.name}`}>{b.cases.map((c) => <EdgeCaseRow key={c.number} c={c} onAnswer={onAnswer} />)}</ul>
              )}
              {p && p.handled.length + p.quiet.length > 0 && (
                <p className="note part-none">{b.cases.length > 0 ? 'Also checked' : 'Checked'}, no problem found: {[...p.handled.map((h) => ({ kind: h.kind, by: unlisted(h.by) })), ...p.quiet.map((kind) => ({ kind, by: '' }))]
                  .map((x, i) => <span key={i}>{i > 0 && '; '}{x.kind.toLowerCase()}{x.by && <> (<Inline text={x.by.replace(/\.$/, '')} />)</>}</span>)}.</p>
              )}
              {p && b.cases.length === 0 && p.handled.length === 0 && p.quiet.length === 0 && <p className="note part-none">None: this behaviour saves nothing and takes no id or text.</p>}
            </Part>
          )}
          {p && (
            <>
              <Rules title="What the app does" rules={p.does} none="Nothing recorded." usual={sentence ? b.name : undefined} onAnswer={onAnswer} />
              <Rules title="Who may do it" rules={p.access} none={p.worded === false ? 'No check on who may do it found.' : 'No check of its own on who may do it.'} onAnswer={onAnswer} />
              {moreSaid(p) && <p className="note part-more">{moreSaid(p)}</p>}
            </>
          )}
        </div>
      )}
    </li>
  );
}

/** D791: what an opened behaviour doesn't list, counted. */
export function moreSaid(p: BehaviourParts): string {
  const own = p.moreHandled, shared = p.moreShared ?? 0;
  const bits = [own > 0 && `${own} more of its own`, shared > 0 && `${shared} shared with other parts of the app`,
    p.dropped && `${p.dropped === 1 ? '1 edge-case answer' : `${p.dropped} edge-case answers`} from the AI that didn't hold up`].filter(Boolean);
  return bits.length ? `Not listed: ${bits.join('; ')}.` : '';
}

/** D714 (2), D771: how many of a behaviour's rules no test runs; one code can't measure isn't counted as that. */
export function rulesLine(b: Behaviour): string {
  // D791: the usual way alone is what the row's Tests word is about.
  if (b.parts?.worded === false && rulesOf(b).length < 2) return '';
  const rules = rulesOf(b);
  const count = (mark: RuleMark) => rules.filter((r) => r.mark === mark).length;
  const n = rules.length, none = count('none'), tested = count('checks');
  if (n === 0) return '';
  const of = `of its ${n} rules`;
  return tested === n ? (n === 1 ? 'Its 1 rule is tested.' : `All ${n} rules are tested.`) : n === 1 ? (none ? 'Its 1 rule is not tested.' : '') : none > 0 ? `${none} ${of} not tested.` : `${tested} ${of} tested.`;
}

/** D714 (2), D774: what waits on a behaviour, how much of it looks serious, and what the PM called critical. */
export function behaviourLine(b: Behaviour): string {
  const bits: string[] = [];
  const w = waitingIn(b), serious = b.cases.filter((c) => c.answer === null && c.weight === 'serious').length;
  if (w > 0) bits.push(`${w === 1 ? '1 edge case' : `${w} edge cases`} to decide${serious === 0 ? '' : w === 1 ? ', looks serious' : `, ${serious} ${serious === 1 ? 'looks' : 'look'} serious`}`);
  const critical = b.cases.filter((c) => c.answer === 'critical').length;
  if (critical > 0) bits.push(critical === 1 ? '1 critical edge case' : `${critical} critical edge cases`);
  return bits.length ? `${bits.join('. ')}.` : '';
}

/** D774: an edge case is ranked like everything else; "Not needed" says what it means for one. */
const caseWords: typeof priorityWords = { ...priorityWords, 'not-needed': 'Not needed: fine as it is' };
const caseState = (c: EdgeCase): [string, string] => (c.answer === null ? ['To decide', 'accent'] : c.answer === 'not-needed' ? ['Fine as it is', 'ok'] : ['Not handled', 'warn']);

/** D742: why a case matters, and that it looks serious where code or the AI says so and the PM hasn't decided yet. */
export function weightSaid(c: EdgeCase): string {
  const why = c.weightWhy ? c.weightWhy.replace(/[.!?]?$/, '.') : '';
  return c.weight === 'serious' && c.answer === null ? `Looks serious. ${why}`.trim() : why;
}

/** Who decided an edge case, and what they said should happen. */
export function caseSaid(c: EdgeCase): string {
  if (c.answer === null) return '';
  const who = c.by && c.saved ? `Decided by ${c.by}${onDay(c.on)}.` : '';
  const note = c.note ? `${c.answer === 'not-needed' ? 'Note' : 'What should happen instead'}: “${c.note}”` : '';
  return [who, note].filter(Boolean).join(' ');
}

/** D797: the project's tracker and what makes a ticket of an edge case, for every row below. */
export const CaseTickets = createContext<{ tracker: string | null; create: (key: string) => Promise<void> }>({ tracker: null, create: async () => undefined });

/** What was done about a known edge case on this machine; nothing said when nothing was. */
export function fixSaid(c: EdgeCase): string {
  if (!c.fix) return '';
  if (c.fix.stop === null) return 'A fix was started.';
  return c.fix.stop === 'fixed' ? `Fixed on the branch ${c.fix.branch}, to review and merge.` : 'A fix was tried and stopped; its report says why.';
}

/** D796, D797: the ticket a real problem became, or the click that makes it one in the project's own tracker, under this person's sign-in. */
function CaseTicket({ c }: { c: EdgeCase }) {
  const { tracker, create } = useContext(CaseTickets);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  if (!c.key) return null;
  const make = async () => {
    setBusy(true);
    setError(null);
    try { await create(c.key!); } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  const also = c.tickets?.length ? `${listed(c.tickets)} ${c.tickets.length === 1 ? 'touches' : 'touch'} this code too.` : '';
  return (
    <>
      {c.ticket ? <p className="note">Ticket {c.url ? <a href={c.url} target="_blank" rel="noreferrer">{c.ticket}</a> : c.ticket}</p>
        : !tracker ? <p className="note"><code>{c.key}</code></p>
        : c.saved && <button type="button" className="link-button inline" disabled={busy} onClick={make}>{busy ? `Creating a ${tracker} ticket…` : `Create ${tracker} ticket`}</button>}
      {(fixSaid(c) || also) && <p className="note">{[fixSaid(c), also].filter(Boolean).join(' ')}</p>}
      {error && <p className="answer-error" role="alert">{error}</p>}
    </>
  );
}

/** D774: an edge case is a row like a rule's: what could happen, its state, its flag. A real problem can say what should happen instead. */
function EdgeCaseRow({ c, onAnswer }: { c: EdgeCase; onAnswer: TestAnswer }) {
  const [noting, setNoting] = useState(false);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const problem = c.answer === 'critical' || c.answer === 'important';
  const said = caseSaid(c), id = `note-${c.number.replace(/[^0-9a-zA-Z]+/g, '-')}`;
  // Ranked again, a real problem keeps what the PM said should happen.
  const pick = (p: Priority) => (problem && c.note && (p === 'critical' || p === 'important') ? onAnswer(c.number, p, c.note) : onAnswer(c.number, p || 'clear'));
  const record = async () => {
    setBusy(true);
    setError(null);
    try {
      await onAnswer(c.number, c.answer!, note.trim() || undefined);
      setNoting(false);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return (
    <li className={c.answer === 'not-needed' ? 'rule sub-row set-aside' : 'rule sub-row'}>
      <div className="rule-text">
        <p><Sentence text={c.text} name={`${c.name.replace(/[.!?]$/, '')}.`} /></p>
        {weightSaid(c) && <p className="note">{weightSaid(c)}</p>}
        {c.stale && <p className="note">The code it cited has changed since; check it still holds.</p>}
        {said && <p className="note">{said}</p>}
        {problem && !noting && (
          <button type="button" className="link-button inline" onClick={() => { setNote(c.note ?? ''); setNoting(true); }}>{c.note ? 'Change what should happen' : 'Say what should happen instead'}</button>
        )}
        {problem && !noting && <CaseTicket c={c} />}
        {noting && problem && (
          <div className="answer-words">
            <label htmlFor={id}>What should happen instead? (optional)</label>
            <textarea id={id} rows={2} value={note} onChange={(e) => setNote(e.target.value)} />
            <div className="answer-actions">
              <button type="button" className="button button-primary" disabled={busy} onClick={record}>Record answer</button>
              <button type="button" className="link-button" disabled={busy} onClick={() => setNoting(false)}>Cancel</button>
            </div>
            {busy && <p className="note" role="status">Recording…</p>}
          </div>
        )}
        {error && <p className="answer-error" role="alert">{error}</p>}
      </div>
      <Dot tone={caseState(c)[1]} word={caseState(c)[0]} />
      <PriorityPicker quiet says="Decide how much it matters" words={caseWords} label={`Priority for the edge case: ${c.name}`} value={c.answer ?? ''} saved={c.saved}
        none="Not decided" onPick={pick} />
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
          : <>{noGitName.says} Run <code>{noGitName.command}</code>, then reload.</>}
        {error && (
          <span className="answer-error" role="alert">
            {' '}{error.message}{error.details.length > 0 ? ` ${error.details.join('; ')}` : ''}
          </span>
        )}
      </span>
      <button type="button" className="button button-primary" disabled={!data.user || busy} onClick={save}>{busy ? 'Saving…' : 'Save'}</button>
    </div>
  );
}
