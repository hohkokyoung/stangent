import { useState, type ReactNode } from 'react';
import type { Behaviour, EdgeCase, Finding, LinkedTicket, Row, RowSentence, SentenceClaim, TestsData, TruthMapData } from './types';
import { ChevronLeft, ChevronRight } from './icons';
import { Select } from './Select';
import { Status, statusKind } from './Status';
import { caseState, coverageWords, rulesLine } from './TestsPage';
import { appNone, findingMark, FindingFrame, Inline, kindSays, TicketKey, type TicketActions } from './TruthMap';
import { dayOf } from './words';

/** D803: a link that opens in place and is still an address to copy or open in a new tab. */
export function InPlace({ href, go, className, label, children }: { href: string; go: () => void; className?: string; label?: string; children: ReactNode }) {
  return (
    <a href={href} className={className} aria-label={label} onClick={(e) => { if (e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return; e.preventDefault(); go(); }}>
      {children}
    </a>
  );
}

const plain = (s: string) => s.replace(/[’‘]/g, "'").replace(/[“”]/g, '"').replace(/\s+/g, ' ').trim();

/** The sentences of a section that have a page, in the FSD's order; the same words twice are one. */
export const sentencesOf = (rows: Row[]): RowSentence[] => {
  const seen = new Set<string>();
  return rows.flatMap((r) => r.sentences ?? []).filter((s) => !!s.id && !seen.has(s.id) && !!seen.add(s.id));
};

/** The page a finding's sentence has: the first it quotes. */
export const sentenceOf = (row: Row, f: Finding): RowSentence | undefined => (f.sentences ?? []).map((i) => row.sentences?.[i]).find((s) => s?.id);

/** A sentence's start, where its whole words are too much. */
export function startOf(text: string, most = 34): string {
  if (text.length <= most) return text;
  const cut = text.slice(0, most);
  return `${cut.slice(0, cut.lastIndexOf(' ') > 0 ? cut.lastIndexOf(' ') : most).replace(/[\s.,;:]+$/, '')}…`;
}

/** What a sentence stands under in the FSD, where it says little alone: a list's lead-in, a table's columns, or both. */
export function underSays(under: string[]): string {
  return under.map((u) => {
    const [, lead, , columns] = /^(.*?)\s?a table (with the columns|whose first row is) (.*)$/.exec(u) ?? [, u, , undefined];
    const table = columns && `in a table with ${columns.split(' | ').map((c) => `“${c}”`).join(', ')}`;
    return `In the FSD it stands ${[lead && `under “${lead}”`, table].filter(Boolean).join(', ')}.`;
  }).join(' ');
}

const numbers = ['No', 'One', 'Two', 'Three', 'Four', 'Five', 'Six'];
const off = (claims: SentenceClaim[]) => claims.filter((c) => c.answer === 'different' || c.answer === 'missing');

/** A check that differs in part says how much of the sentence that is. */
export function partsSay(claims: SentenceClaim[]): string | null {
  const n = off(claims).length;
  if (n === 0 || n === claims.length) return null;
  return n === 1 ? 'One part of this sentence differs.' : `${numbers[n] ?? n} parts of this sentence differ.`;
}

/** A part of a sentence, read on its own: without the "and" it starts with or the comma it ends on. */
export function partWords(words: string): string {
  const s = words.trim().replace(/^(and|but|or|with|along with)[\s,]+/i, '').replace(/[.,;]$/, '');
  return s ? s[0].toUpperCase() + s.slice(1) : words;
}

function Fold({ label, children }: { label: string; children: ReactNode }) {
  const [open, setOpen] = useState(false);
  return (
    <div className="fold">
      <button type="button" className="fold-open" aria-expanded={open} onClick={() => setOpen(!open)}>
        <ChevronRight className={open ? 'chevron open' : 'chevron'} />{label}
      </button>
      {open && <div className="fold-body">{children}</div>}
    </div>
  );
}

/** Where in the code, in words ("orders.ts, line 4"), and the line itself when the check copied it. */
function CodeLines({ at }: { at: { at: string; text?: string }[] }) {
  return (
    <ul className="code-lines">
      {at.map((e, i) => {
        const m = /^(.*?):([\d-]+)$/.exec(e.at);
        return (
          <li key={i}>
            <span className="code-at">{m ? `${m[1]}, ${m[2].includes('-') ? 'lines' : 'line'} ${m[2]}` : e.at}</span>
            {e.text && <code>{e.text}</code>}
          </li>
        );
      })}
    </ul>
  );
}

const Code = ({ at }: { at: { at: string; text?: string }[] }) => (at.length > 0 ? <Fold label="The code behind this"><CodeLines at={at} /></Fold> : null);
const Says = ({ text, none = false }: { text: string; none?: boolean }) => <p className={none ? 'sentence-says none' : 'sentence-says'}><Inline text={text} /></p>;
const TheApp = ({ children }: { children: ReactNode }) => <div className="app-does"><h2 className="side-label">The app does</h2>{children}</div>;
const Beside = ({ fsd, children }: { fsd: string; children: ReactNode }) => (
  <div className="compare">
    <div className="side"><h2 className="side-label">The FSD says</h2><Says text={fsd} /></div>
    <div className="side"><h2 className="side-label">The app does</h2>{children}</div>
  </div>
);

/** What the check of this one sentence found. The title is the sentence's one whole copy: a part is quoted only where it differs, and
 * the parts that agree are one row. `more`: what a review said of it besides. */
function ClaimsBody({ claims, more = [] }: { claims: SentenceClaim[]; more?: string[] }) {
  const apart = claims.filter((c) => c.answer !== 'does'), rest = claims.filter((c) => c.answer === 'does');
  const also = more.length > 0 && <div className="app-does"><h2 className="side-label">An earlier review also said</h2>{more.map((m, i) => <Says key={i} text={m} />)}</div>;
  if (apart.length === 0 || claims.length === 1)
    return <><TheApp>{claims.map((c, i) => <Says key={i} text={c.note} />)}</TheApp><Code at={claims.flatMap((c) => c.evidence)} />{also}</>;
  return (
    <>
      {apart.map((c, i) => <div key={i} className="sentence-part"><Beside fsd={partWords(c.words)}><Says text={c.note} /></Beside><Code at={c.evidence} /></div>)}
      {rest.length > 0 && <Fold label="The rest agrees">{rest.map((c, i) => <Says key={i} text={c.note} />)}<CodeLines at={rest.flatMap((c) => c.evidence)} /></Fold>}
      {also}
    </>
  );
}

/** A finding with no check of its own: the review's words and the lines it read. */
function ReviewBody({ f, text }: { f: Finding; text: string }) {
  const about = !!f.fsd && plain(f.fsd) !== plain(text);
  // The box's top line says it already: "The app does what the FSD says."
  if (f.kind === 'agreed' && f.app.length === 0 && !about) return <Code at={(f.evidence ?? []).map((at) => ({ at }))} />;
  const says = f.app.length > 0 ? f.app.map((a, i) => <Says key={i} text={a} />) : <Says none text={appNone(f)} />;
  const code = <Code at={(f.evidence ?? []).map((at) => ({ at }))} />;
  // A finding on part of the sentence, or on more than it, says which words it is about.
  return about ? <><Beside fsd={f.fsd!}>{says}</Beside>{code}</> : <><TheApp>{says}</TheApp>{code}</>;
}

/** The status on the sentence's own page says whether the app does it: a ruling that the app must change leaves it differing until it has. */
function standing(f: Finding, claims?: SentenceClaim[]): { word: string; says: string } {
  if (f.rulingCode === 'fsd-right' && !f.waiting) return { word: 'Differs', says: 'The app still has to change.' };
  return { word: findingMark(f), says: (claims && f.kind === 'differs' && partsSay(claims)) || kindSays[f.kind] };
}

/** A sentence nothing was found on, or nobody looked at: said, with what to do about it. */
function NoFinding({ s, doc }: { s: RowSentence; doc: string }) {
  const c = s.check;
  const frame = (word: string, says: string, body: ReactNode) => (
    <div className="finding"><div className="finding-head"><Status word={word} /><span className="finding-kind-says">{says}</span></div>{body}</div>
  );
  if (!c) return frame('Not checked', 'It may or may not match the app.', (
    <div className="app-does">
      <Says text="The review found nothing to say about this sentence, and it hasn't been checked on its own." />
      <p className="note">A developer can have an AI check it, under a spending limit they set:</p>
      <p className="note"><code>/stangent:fsd-sentences {doc} --line {s.id}</code></p>
    </div>
  ));
  if (c.answer === 'no-claim') return frame('Nothing to check', "It doesn't say anything the app could do.", <div className="app-does"><Says text={c.why ?? ''} /></div>);
  if (c.answer === 'cant-tell') return frame("Can't tell", "The app's code doesn't settle it, so a person has to look.", <ClaimsBody claims={c.claims} />);
  const [word, says] = c.answer === 'does' ? ['Agreed', kindSays.agreed] : c.answer === 'missing' ? ['Not in the app', kindSays['not-in-app']] : ['Differs', partsSay(c.claims) ?? kindSays.differs];
  return frame(word, says, <><ClaimsBody claims={c.claims} /><div className="ruling-strip"><p className="note">It can be ruled on once a developer runs <code>stangent fsd rulings {doc}</code>.</p></div></>);
}

type Kind = 'Edge cases' | 'Tickets' | 'Tests';
type Fact = { kind: Kind; id: string; open: boolean; node: ReactNode };
type Show = 'Still open' | 'All' | Kind;
/** A list this short is read whole: no filter over it. */
const shortList = 5;

/** What is being done about the sentence: its edge cases, its tickets, its tests, then who read the code and when. Many are narrowed
 * to what is still open. */
function Facts({ items, none, elsewhere, checked }: { items: Fact[]; none: Record<Kind, string>; elsewhere: NonNullable<RowSentence['check']>['elsewhere']; checked: ReactNode }) {
  const [picked, setPicked] = useState<Show | null>(null);
  const has = (s: Show) => items.filter((i) => s === 'All' || (s === 'Still open' ? i.open : i.kind === s));
  const choices = (['Still open', 'All', 'Edge cases', 'Tickets', 'Tests'] as Show[]).filter((s) => s === 'All' || has(s).length > 0);
  const filtered = items.length > shortList && choices.length > 2;
  const show = filtered ? (picked && choices.includes(picked) ? picked : choices[0]) : 'All';
  const shown = has(show), hidden = items.length - shown.length;
  return (
    <section className="facts-view" aria-label="What is being done about it">
      {filtered && (
        <div className="facts-bar">
          <p className="note" role="status">{hidden > 0 && `${hidden === 1 ? '1 more is' : `${hidden} more are`} hidden by the filter. Choose All to see them.`}</p>
          <Select id="show-facts" prefix="Show" says="Show on this sentence" value={show} onPick={setPicked} choices={choices.map((c) => ({ value: c, label: c, count: has(c).length }))} />
        </div>
      )}
      <dl className="facts">
        {(['Edge cases', 'Tickets', 'Tests'] as Kind[]).map((kind) => {
          const its = shown.filter((i) => i.kind === kind);
          // Hidden by the filter, its line goes: "none" would be untrue.
          if (its.length === 0 && items.some((i) => i.kind === kind)) return null;
          return <div key={kind} className="fact"><dt>{kind}</dt><dd>{its.length > 0 ? its.map((i) => <div key={i.id} className="fact-item">{i.node}</div>) : <p>{none[kind]}</p>}</dd></div>;
        })}
        {elsewhere.length > 0 && (
          <div className="fact"><dt>Also in the FSD</dt><dd>{elsewhere.map((e, i) => <div key={i} className="fact-item"><span className="fact-name">{e.title}, {e.section}: “<Inline text={e.quote} />”</span>{e.note && <p className="note"><Inline text={e.note} /></p>}</div>)}</dd></div>
        )}
        <div className="fact"><dt>Checked</dt><dd><p>{checked}</p></dd></div>
      </dl>
    </section>
  );
}

const isOpen = (word: string) => !['done', 'neutral'].includes(statusKind(word));

/** D803: one sentence of the FSD: whether the app does it and why, its ruling and the answers, then what is being done about it. */
/** D812, D816: where a ticket's change is, by the branches that hold a commit naming it. Only prod counts as done; the rest is news. */
export function whereSays(where: LinkedTicket['where']): string {
  if (!where || where.length === 0) return '';
  const on = where.filter((w) => w.on).map((w) => w.env);
  const prod = where.find((w) => w.env === 'prod');
  if (on.length === 0) return ' No commit names it yet.';
  if (prod?.on) return ' On prod.';
  const list = on.length === 1 ? on[0] : `${on.slice(0, -1).join(', ')} and ${on[on.length - 1]}`;
  return prod ? ` On ${list}, not on prod yet.` : ` On ${list}; no prod branch here to say more.`;
}

export function SentenceView({ s, row, section, map, tests, testsNote, tickets, actions, back, testsTab, near }: {
  s: RowSentence; row: Row; /** Its section's name. */ section: string; map: TruthMapData; tests: TestsData | null; testsNote: string | null; tickets: LinkedTicket[]; actions?: TicketActions;
  back: { href: string; go: () => void }; /** The section's Tests tab, where a behaviour and its edge cases are. */ testsTab: { href: string; go: () => void };
  near: { prev?: { s: RowSentence; href: string; go: () => void }; next?: { s: RowSentence; href: string; go: () => void } };
}) {
  const at = row.sentences!.flatMap((x, i) => (x.id === s.id ? [i] : []));
  const findings = row.findings.filter((f) => (f.sentences ?? []).some((i) => at.includes(i)));
  // The check is about the whole sentence: it goes with the finding that quotes it whole.
  const whole = s.check && s.check.claims.length > 0 ? findings.find((f) => f.fsd && plain(f.fsd) === plain(s.text)) : undefined;
  const entries = new Set(findings.map((f) => f.entry).filter(Boolean));
  const linked = tickets.filter((t) => t.entries.some((e) => entries.has(e.entry)));

  const flows = new Set(findings.flatMap((f) => f.flows ?? []));
  const says = plain(s.text);
  const behaviours: Behaviour[] = (tests?.areas ?? []).flatMap((a) => a.behaviours)
    .filter((b) => (b.id && flows.has(b.id)) || (b.sections ?? []).some((x) => x.doc === map.doc && x.section === row.key && plain(x.sentence) === says));
  const cases: EdgeCase[] = behaviours.flatMap((b) => b.cases);
  const toTests = (name: string) => <InPlace {...testsTab}><Inline text={name} /></InPlace>;
  const items: Fact[] = [
    ...cases.map((c): Fact => ({
      kind: 'Edge cases', id: c.number, open: isOpen(caseState(c)),
      node: <><span className="fact-name">{toTests(c.name)}</span><Status word={caseState(c)} />{c.text && <p className="note"><Inline text={c.text} /></p>}</>,
    })),
    // How far a ticket is, only its tracker says (D799): it always counts as open here.
    ...linked.map((t): Fact => ({ kind: 'Tickets', id: t.key, open: true, node: <><span className="fact-name"><TicketKey t={t} />{t.title && ` ${t.title}`}</span><p className="note">{howLinked(t, entries)}{whereSays(t.where)}</p></> })),
    ...cases.filter((c) => c.ticket && !linked.some((t) => t.key === c.ticket)).map((c): Fact => ({ kind: 'Tickets', id: c.ticket!, open: true, node: <><span className="fact-name"><TicketKey t={{ key: c.ticket!, url: c.url }} /></span><p className="note">From the edge case “{c.name}”.</p></> })),
    ...behaviours.map((b): Fact => ({
      kind: 'Tests', id: b.number, open: isOpen(coverageWords[b.coverage]),
      node: <><span className="fact-name">{toTests(b.shortName || b.name)}</span><Status word={coverageWords[b.coverage]} />{rulesLine(b) && <p className="note">{rulesLine(b)}</p>}</>,
    })),
  ];
  const unread = tests ? null : testsNote ? `The tests couldn't be read: ${testsNote}` : 'Reading the tests…';
  const none: Record<Kind, string> = {
    Tickets: 'None yet',
    Tests: unread ?? 'None linked to this sentence yet',
    'Edge cases': unread ?? (behaviours.length === 0 ? 'None linked to this sentence yet' : behaviours.some((b) => b.parts?.worded === true) ? 'None found' : 'Not looked for yet'),
  };
  const checked = s.check ? <>An AI read the app's code on {dayOf(s.check.at)}.{s.check.codeChanged === true && ' The code it read has changed since.'}</>
    : findings.length === 0 ? 'Not yet'
    : <>An AI review compared the FSD with the app's code{map.commit && <> at <code>{map.commit}</code></>}.{map.codeChanged === true && " The app's code has changed since."}</>;
  // D813: the app is prod's code; say where it came from, or that there is no prod yet.
  const prodSays = map.prodRef ? <> The app's code is prod's, read from <code>{map.prodRef}</code>.</>
    : map.prodBranch ? <> This project has no prod branch (<code>{map.prodBranch}</code>) yet, so the checked-out code was read.</> : null;

  return (
    <>
      <article className="section-view" aria-labelledby="section-title">
        <header className="page-header">
          <InPlace {...back} className="back"><ChevronLeft />{section}</InPlace>
          <h1 id="section-title" className="sentence-title" tabIndex={-1}><Inline text={s.text} /></h1>
          {s.under && s.under.length > 0 && <p className="subtitle">{underSays(s.under)}</p>}
        </header>
        {findings.length === 0 ? <NoFinding s={s} doc={map.doc} /> : findings.map((f, i) => {
          const claims = f === whole ? s.check!.claims : undefined;
          const more = claims ? f.app.filter((a) => !claims.some((c) => a.startsWith(c.note))) : [];
          return (
            <FindingFrame key={f.entry ?? i} f={f} {...standing(f, claims)} tickets={linked} actions={actions} listed>
              {claims ? <ClaimsBody claims={claims} more={more} /> : <ReviewBody f={f} text={s.text} />}
            </FindingFrame>
          );
        })}
        <Facts items={items} none={none} elsewhere={s.check?.elsewhere ?? []} checked={<>{checked}{s.check || findings.length > 0 ? prodSays : null}</>} />
      </article>
      <nav className="prev-next" aria-label="Sentences">
        {near.prev ? <InPlace href={near.prev.href} go={near.prev.go} className="near">Previous: {startOf(near.prev.s.text)}</InPlace> : <span />}
        {near.next && <InPlace href={near.next.href} go={near.next.go} className="near">Next: {startOf(near.next.s.text)}</InPlace>}
      </nav>
    </>
  );
}

function howLinked(t: LinkedTicket, entries: Set<string | null | undefined>): string {
  const how = new Set(t.entries.filter((e) => entries.has(e.entry)).map((e) => e.how));
  if (t.waiting) return 'It asks for this ruling.';
  return how.has('created') ? 'Created from the ruling here.' : how.has('ruling') ? 'The ruling here came from its reply.' : 'Its bug proof stopped on this sentence.';
}
