import { useContext } from 'react';
import type { Behaviour, Control, Finding, LinkedTicket } from './types';
import { AnswerKey, NotInFsdAnswers, type SectionChoice } from './Place';
import type { Deciding } from './Features';
import { answerChoices, Inline, RulingLine, StripBody, TicketNote, useFollowUps, Writes, type Places, type TicketActions } from './TruthMap';

/** Where a control is: its screen, and its page when one address shows several (D676). */
const placeOf = (c: Control) => `${c.screen}${c.page ?? ''}`;
const needsPm = (f: Finding) => f.waiting || f.needsWords;
const waits = (f: Finding) => needsPm(f) || f.committed === false;
/** A row not answered yet, whether it waits on the PM or is only there to answer. */
const open = (f: Finding) => waits(f) || !!f.follows;

/** A row's name, for a screen reader: what its buttons answer. */
export function gapName(f: Pick<Finding, 'controls' | 'app'>, own?: string): string {
  if (own) return own;
  const c = f.controls[0];
  return (c ? c.label ?? c.does ?? c.code ?? c.kind : f.app[0] ?? 'this').replace(/`/g, '').replace(/[.:]$/, '');
}

/** "Edit Information: Opens the chapter edit dialog.", its kind said when nothing else says what it is. One with no label is what it does. */
function ControlLine({ c, at }: { c: Control; at: boolean }) {
  const name = c.label !== null ? <Inline text={c.does ? c.label.replace(/[.:]$/, '') : c.label} /> : c.does ? <Inline text={c.does} /> : <>{c.kind[0].toUpperCase() + c.kind.slice(1)} with no label (<code>{c.code}</code>)</>;
  return (
    <span className="gap-line">
      <span className="control-name">{name}</span>
      {c.label !== null && (c.does ? <>: <Inline text={c.does} /></> : ` (${c.kind})`)}
      {at && <span className="note"> {c.pageTitle ? <>On “<Inline text={c.pageTitle} />”</> : <>On <code>{c.screen}</code></>}</span>}
    </span>
  );
}

function FindingRow({ f, at, own, places, tickets, actions }: { f: Finding; at: boolean; places?: Places; /** The behaviour's name, when the answer is the PM's own on it. */ own?: string; tickets: LinkedTicket[]; actions?: TicketActions }) {
  const { asking, ...rest } = useFollowUps(f, tickets, actions);
  // D767: no tag. One still open has its answers beside it; one answered says so in one sentence. Why a ruled one waits again
  // ("the code changed since") is said too.
  const unanswered = f.waiting ? f.ruling === 'Waiting for a ruling' : f.needsWords || !!f.follows;
  const said = !unanswered && f.ruling !== 'Not in scope: nothing to answer';
  return (
    <li className="gap-row">
      <div className="gap-what">
        {f.controls.map((c, i) => <ControlLine key={i} c={c} at={at} />)}
        {own ? <span className="gap-line"><span className="control-name"><Inline text={own} /></span></span> : f.app.map((a, i) => <span key={i} className="gap-line"><Inline text={a} /></span>)}
        {f.controls.length > 1 && open(f) && <span className="note">One answer covers these {f.controls.length}: the app gives them the same name.</span>}
        {said && <span className="gap-mark"><RulingLine f={f} /></span>}
      </div>
      {asking.map((t) => <TicketNote key={t.key} t={t} actions={actions} />)}
      <StripBody f={f} {...rest} actions={actions} about={gapName(f, own)} places={places} />
    </li>
  );
}

/** How the tests' map names the screen of a behaviour that is a page opening (`TestPages`). */
const opensAPage = 'Opening a page';
/** A page opening has only its address for a name until an AI writes one. */
const unnamedPage = (b: Behaviour) => b.screen === opensAPage && !b.shortName && /^(Opens )?\//.test(b.name);

function BehaviourRow({ b, at, pages, section, suggested, deciding }: { b: Behaviour; at: boolean; /** The list has several page openings: each says its address. */ pages: boolean; section?: string; suggested: SectionChoice[]; deciding: Deciding }) {
  const name = unnamedPage(b) ? 'Opening this page' : b.shortName || b.name;
  const where = b.screen !== opensAPage ? at && <> On “{b.screen}”</> : pages && unnamedPage(b) && <> On <code>{b.name.replace(/^Opens /, '')}</code></>;
  return (
    <li className="gap-row">
      <div className="gap-what">
        <span className="gap-line"><span className="control-name"><Inline text={name} /></span>{where && <span className="note">{where}</span>}</span>
      </div>
      <NotInFsdAnswers on={`flow:${b.id}`} name={name} start={b.codeName ? '' : b.name} section={section} suggested={suggested} sections={deciding.sections}
        onPlace={deciding.onPlace} onRule={deciding.onRule} />
    </li>
  );
}

/** The line under the list's title: how many wait, when only some do: they come first (D767). With none, a feature's question above says it. */
export function gapsSay(findings: Finding[], others: number, ofFeature: boolean): string {
  // An answer not saved yet waits on Save, not on an answer.
  const waiting = findings.filter(needsPm).length, rest = findings.filter((f) => f.follows).length + others;
  if (rest === 0 || ofFeature && waiting === 0) return '';
  return waiting === 0 ? 'Nothing waits on you here. Answer any if you want to.'
    : `The first ${waiting === 1 ? 'one waits' : `${waiting} wait`} on you. Answer the other${rest === 1 ? '' : `s`} if you want to.`;
}

/**
 * D764 (the owner: "why not everything just show like the bare bone … same idea but different design is confusing"): everything
 * the app does here that the FSD doesn't mention, one open list, one row and the same two answers each, whether the FSD's review
 * or Stangent's own reading of the code found it. What waits comes first, then what can be answered, then what was.
 */
export function GapList({ findings, behaviours = [], named = () => undefined, section, suggested = () => [], deciding, ofFeature = false, tickets = [], actions }: {
  findings: Finding[]; behaviours?: Behaviour[]; /** A behaviour's name by its id. */ named?: (id: string) => string | undefined; /** The section the page is about: where a sentence goes unless the PM picks another. */ section?: string;
  suggested?: (b: Behaviour) => SectionChoice[]; deciding?: Deciding; ofFeature?: boolean; tickets?: LinkedTicket[]; actions?: TicketActions;
}) {
  const places = new Set(findings.flatMap((f) => f.controls.map(placeOf))).size > 1;
  const screens = new Set(behaviours.map((b) => b.screen).filter((s) => s !== opensAPage)).size > 1;
  const pages = behaviours.filter((b) => b.screen === opensAPage).length > 1;
  // D769: nothing to explain when no row has an icon.
  const answers = useContext(Writes);
  const icons = !!deciding && behaviours.length > 0 || !!answers && findings.some((f) => answerChoices(f)?.some((c) => c.icon));
  const say = gapsSay(findings, behaviours.length, ofFeature);
  const row = (f: Finding, i: number) => <FindingRow key={`${f.entry ?? ''}${f.question ?? i}`} f={f} at={places} own={f.own ? named(f.flows?.[0] ?? '') : undefined} places={deciding && { sections: deciding.sections, at: section }} tickets={tickets} actions={actions} />;
  return (
    <div className="finding">
      <div className="gaps-head">
        <p className="gaps-title">The app does {findings.length + behaviours.length === 1 ? 'this; the FSD doesn’t mention it' : 'these; the FSD doesn’t mention them'}</p>
        {say && <p className="note">{say}</p>}
        {icons && <AnswerKey />}
      </div>
      <ul className="gap-list">
        {findings.filter(needsPm).map(row)}
        {findings.filter((f) => waits(f) && !needsPm(f)).map(row)}
        {findings.filter((f) => f.follows && !waits(f)).map(row)}
        {deciding && behaviours.map((b) => <BehaviourRow key={b.id} b={b} at={screens} pages={pages} section={section} suggested={suggested(b)} deciding={deciding} />)}
        {findings.filter((f) => !open(f)).map(row)}
      </ul>
    </div>
  );
}
