import { createContext, useContext, useState } from 'react';
import type React from 'react';
import type { ReactNode } from 'react';
import type { Control, Finding, LinkedTicket } from './types';
import { Status } from './Status';
import { dayOf } from './words';
import { GapAnswer, gapAnswers, SectionPick, type SectionChoice } from './Place';

/** D705: records an answer (the questions it answers, the answer, the PM's words; D760: or that its sentence goes out of the
 * FSD; D767: the section the words go in) and shows the page again. */
export type Answer = (questions: number[], answer: string | null, words?: string, takeOut?: boolean, section?: string) => Promise<void>;
/** D767: the sections a sentence can go in, and the one the page is about, picked already. */
export type Places = { sections: SectionChoice[]; at?: string };
export const Writes = createContext<Answer | null>(null);

/** The review writes code names in backticks ("`openFilter` in the code") and screens as routes ("/lists/:id"): both shown
 * as code (DESIGN.md rule 7: monospace for code, paths and routes), never as backticks. */
export function Inline({ text }: { text: string }) {
  const parts = text.split('`');
  const ticks = parts.length % 2 === 1;
  return (
    <>
      {(ticks ? parts : [text]).map((p, i) => (ticks && i % 2 === 1 ? <code key={i}>{p}</code> : <Routes key={i} text={p} />))}
    </>
  );
}

const route = /(^|\s)(\/[\w:.\-/]*[\w:])/g;

function Routes({ text }: { text: string }) {
  const out: (string | React.ReactElement)[] = [];
  let last = 0;
  for (const m of text.matchAll(route)) {
    const start = m.index! + m[1].length;
    out.push(text.slice(last, start), <code key={start}>{m[2]}</code>);
    last = start + m[2].length;
  }
  out.push(text.slice(last));
  return <>{out}</>;
}


/** Who answered and when, and whether the answer is final (committed) or still a draft: "(Planter PM, 18 Nov 2026)". */
export function answeredWords(f: Pick<Finding, 'by' | 'on' | 'committed' | 'waiting'>): string {
  if (f.waiting && f.committed !== false) return '';
  const parts = [f.by, f.on ? dayOf(f.on) : null].filter(Boolean) as string[];
  if (f.committed === false) parts.push('not saved yet');
  return parts.length ? ` (${parts.join(', ')})` : '';
}

/**
 * D680: the ruling as one plain sentence, first in the finding: who, when, then what they decided, the decision in bold.
 * "Planter PM ruled on 18 Nov 2026: **the app is right**." A finding nobody has answered keeps its status words
 * ("Waiting for a ruling"); one with no person behind it keeps the old form.
 */
export function rulingSentence(f: Pick<Finding, 'ruling' | 'by' | 'on' | 'committed' | 'waiting'>): { lead: string; decision: string; tail: string } {
  const when = f.on ? ` on ${dayOf(f.on)}` : '';
  const draft = f.committed === false ? ' Not saved yet.' : '';
  if (f.by && !f.waiting) {
    if (f.ruling.startsWith('Ruled: ')) return { lead: `${f.by} ruled${when}: `, decision: f.ruling.slice('Ruled: '.length), tail: '.' + draft };
    if (f.ruling === 'Confirmed') return { lead: `${f.by} `, decision: 'confirmed it', tail: `${when}.${draft}` };
    if (f.ruling === 'Written into the FSD') return { lead: `${f.by} `, decision: 'wrote it into the FSD', tail: `${when}.${draft}` };
  }
  // D705: an answer just given on this page, not committed, so git can't name anyone yet.
  if (!f.by && f.committed === false && f.ruling.startsWith('Ruled: '))
    return { lead: 'Answered: ', decision: f.ruling.slice('Ruled: '.length), tail: '. Not saved yet.' };
  return { lead: '', decision: f.ruling, tail: answeredWords(f) };
}

/** The question a finding is answered by, when it has one. */
export const questionsOf = (f: Pick<Finding, 'question'>): number[] => (f.question != null ? [f.question] : []);

/** One answer the PM can give: what `fsd rule` is told, the button's words, and whether it needs the PM's sentence. */
export interface Choice {
  answer: string | null;
  label: string;
  /** The PM's sentence is needed (a keep, D417) or offered (in their own words); the field's label. */
  ask?: string;
  /** D760: "the app is right": the FSD's sentence must change. The field starts from it, and it can be left for later. */
  change?: boolean;
  later?: boolean;
  takeOut?: boolean;
  /** D769: a row of the list shows it as this icon. */
  icon?: keyof typeof gapAnswers;
}

const ownWords: Choice = { answer: null, label: 'In my own words', ask: 'The rule, in your words. It becomes the FSD\'s sentence.' };
/** D760: the FSD's sentence, to change so it says what the app does. */
const changeWords: Choice = { answer: 'code', label: 'Write a new sentence', ask: 'Change the FSD\'s sentence to say what the app does.', change: true };
const takeItOut: Choice = { answer: 'code', label: 'Take it out of the FSD', takeOut: true };
/** An answer whose sentence goes at the end of a section: about something the FSD doesn't mention. */
const goesIn = (c: Choice) => c.answer === 'keep' || c.answer === 'restated';
const keepWords = 'What should it do? One sentence. It goes into the FSD.';

/**
 * D705 (was D693's line for Claude): the answers that fit a finding, in the order of the box above them, each named by
 * what happens (DESIGN.md rule 8). The words go to `fsd rule` as `/stangent:rule` sends them (D371). Null when the
 * finding has nothing to answer or no question number.
 */
export function answerChoices(f: Pick<Finding, 'kind' | 'standing' | 'waiting' | 'needsWords' | 'question' | 'controls'> & Partial<Pick<Finding, 'by' | 'committed' | 'rulingCode' | 'oldWords' | 'takeOut' | 'takenOut' | 'follows' | 'needsPlace'>>): Choice[] | null {
  if (questionsOf(f).length === 0 || f.takenOut) return null;
  // D760: the new sentence a saved "the app is right" got since: changed again, or left for later, which keeps the ruling.
  if (!f.waiting && f.committed === false && f.by && f.rulingCode === 'code-right' && f.oldWords)
    return [{ ...changeWords, label: f.takeOut ? 'Write a new sentence instead' : 'Change the new sentence' }, { answer: 'code', label: 'Leave the old words for now' }];
  // Ruled, and the FSD still has the old words.
  if (!f.waiting && f.oldWords === 'owed') return f.kind === 'not-in-app' ? [takeItOut, changeWords] : [changeWords];
  // New words not saved yet on a ruling someone saved before (git still names its author): written again, never undone,
  // since undoing would clear the saved ruling with them.
  if (!f.waiting && f.committed === false && f.by)
    return [f.kind === 'not-in-fsd' ? { answer: 'keep', label: 'Write the sentence again', ask: keepWords } : { ...ownWords, label: 'Write the sentence again' }];
  // A keep that still owes its sentence (D417): the sentence is the answer, or (D764) the PM changes their mind.
  // D781: so is one whose sentence has no section yet; "in my own words" stays that, so the app still has to follow it.
  if (!f.waiting && f.needsWords) return f.needsPlace && f.rulingCode === 'restated' ? kindChoices(f).map((c) => (c.answer === 'keep' ? { ...c, answer: 'restated' } : c)) : kindChoices(f);
  // D762: what goes with its feature's answer can still get one of its own.
  if (!f.waiting && !f.follows) return null;
  const byKind = kindChoices(f);
  return f.standing === 'not-found' ? [{ answer: 'drop', label: 'Take it off the list' }, ...byKind] : byKind;
}

/** The answers a finding of this kind takes, waiting or not: offered again by "Change" on a ruled finding (D727 (4)). */
export function kindChoices(f: Pick<Finding, 'kind' | 'standing'>): Choice[] {
  return f.standing === 'unconfirmed' || f.kind === 'agreed' || f.kind === 'not-a-match'
    ? [{ answer: 'yes', label: 'Yes, the app does this' }, { answer: 'no', label: "No, it doesn't" }]
    : f.kind === 'not-in-fsd'
      ? [{ answer: 'keep', label: gapAnswers.keep.label, ask: keepWords, icon: 'keep' }, { answer: 'remove', label: gapAnswers.remove.label, icon: 'remove' }]
      : [{ answer: 'fsd', label: 'The FSD is right: change the app' }, { ...changeWords, label: 'The app is right: change the FSD', later: true }, ownWords];
}

/** D727 (4), D735: one line under the answer buttons saying what each of two answers changes; empty when it would only repeat
 * what is on screen (the sentence field's label says a sentence goes into the FSD; the ruling line and the save bar say an
 * answer is a draft until saved). */
export function choicesSay(choices: Choice[]): string {
  const has = (a: string) => choices.some((c) => c.answer === a);
  return has('fsd')
    ? '“The FSD is right” asks for the app to change; “The app is right” changes the FSD\'s words to match the app.'
    : has('remove')
      ? '“Add it to the FSD” puts your sentence into the FSD; “Take it out of the app” asks for the app to change.'
      : '';
}

/** D737: the review's descriptions of a row's controls as the FSD's draft sentence, one sentence each; none unless every
 * control has one. */
export function draftOf(controls: Control[]): string | undefined {
  if (controls.length === 0 || controls.some((c) => !c.does?.trim())) return undefined;
  return controls.map((c) => { const d = c.does!.trim(); return /[.!?]$/.test(d) ? d : `${d}.`; }).join(' ');
}

const laterSays = 'Leave it for later and the FSD keeps the old words. On Review and save, an AI can draft new ones under a spending limit you type.';

/** The answers for a finding's question: buttons, and a sentence field in place when one is needed. */
export function AnswerFor({ f, override, onDone, about, places }: { f: Finding; places?: Places; override?: Choice[]; onDone?: () => void; /** The row's name, when it is one of a list (D764): its buttons are quieter and say nothing under them. */ about?: string }) {
  const questions = questionsOf(f);
  const answer = useContext(Writes);
  const [typing, setTyping] = useState<Choice | null>(null);
  const [text, setText] = useState('');
  const [section, setSection] = useState(f.goesIn ?? places?.at ?? '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // D760: something the app doesn't do: the sentence goes, or a new one is written. Asked first, so the field isn't in the way.
  const [rewording, setRewording] = useState(false);
  const choices = override ?? answerChoices(f);
  if (!choices || !answer) return null;
  const open = (c: Choice) => {
    setError(null);
    setRewording(false);
    setTyping(typing === c || typing?.label === c.label ? null : c);
    // D737: what the review says a control does is the sentence to start from.
    setText(c.change ? f.words ?? f.fsd ?? '' : goesIn(c) ? f.words ?? draftOf(f.controls) ?? '' : '');
  };
  const send = async (c: Choice, words?: string, takeOut?: boolean) => {
    setBusy(true);
    setError(null);
    try {
      await (takeOut ? answer(questions, c.answer, undefined, true)
        : words && goesIn(c) && places ? answer(questions, c.answer, words, undefined, section) : answer(questions, c.answer, words));
      setTyping(null);
      setText('');
      onDone?.();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  const fieldId = `answer-${questions.join('-')}`;
  const asksFirst = !!typing?.change && !!typing.later && f.kind === 'not-in-app' && !rewording;
  // The old sentence unchanged isn't an answer.
  const same = !!typing?.change && text.trim() === (f.fsd ?? '').trim();
  // D767: a sentence about what the FSD doesn't mention needs a place in it, as every such row asks.
  const picks = typing && goesIn(typing) ? places : undefined;
  const ready = !!text.trim() && !same && (!picks || !!section);
  return (
    <div className="answer">
      <div className="answer-buttons" role="group" aria-label={about ? `Your answer on ${about}` : 'Your answer'}>
        {choices.map((c) => about && c.icon ? (
          <GapAnswer key={c.label} answer={c.icon} disabled={busy} open={c.ask ? typing?.label === c.label : undefined} onClick={() => (c.ask ? open(c) : send(c))} />
        ) : (
          <button key={c.label} type="button" className={about || c.answer === null ? 'link-button' : 'button button-secondary'} disabled={busy}
            aria-expanded={c.ask ? typing?.label === c.label : undefined} onClick={() => (c.ask ? open(c) : send(c, undefined, c.takeOut))}>
            {c.label}
          </button>
        ))}
      </div>
      {typing && asksFirst ? (
        <div className="answer-words" role="group" aria-label="What happens to the FSD's sentence">
          <p>The app doesn't do this. What should happen to the FSD's sentence?</p>
          <div className="answer-actions">
            <button type="button" className="button button-primary" disabled={busy} onClick={() => send(typing, undefined, true)}>Take it out of the FSD</button>
            <button type="button" className="button button-secondary" disabled={busy} onClick={() => setRewording(true)}>Write a new sentence</button>
            <button type="button" className="link-button" disabled={busy} onClick={() => send(typing)}>Leave the old words for now</button>
          </div>
          <p className="note">{laterSays}</p>
        </div>
      ) : typing && (
        <form className="answer-words" onSubmit={(e) => { e.preventDefault(); if (ready && !busy) send(typing, text.trim()); }}>
          <label htmlFor={fieldId}>{typing.ask}</label>
          <textarea id={fieldId} rows={typing.change ? 3 : 2} value={text} onChange={(e) => setText(e.target.value)} />
          {picks && <SectionPick id={`${fieldId}-section`} value={section} onPick={setSection} sections={picks.sections} />}
          <div className="answer-actions">
            <button type="submit" className="button button-primary" disabled={busy || !ready}>Record answer</button>
            {typing.later && <button type="button" className="link-button" disabled={busy} onClick={() => send(typing)}>Leave the old words for now</button>}
            <button type="button" className="link-button" disabled={busy} onClick={() => setTyping(null)}>Cancel</button>
          </div>
          {typing.later && <p className="note">{laterSays}</p>}
        </form>
      )}
      {!about && choicesSay(choices) && <p className="answer-say">{choicesSay(choices)}</p>}
      {busy && <p className="note" role="status">Recording…</p>}
      {error && <p className="answer-error" role="alert">{error}</p>}
    </div>
  );
}

/** D705: an answer not saved yet can be taken back before Save. */
export function UndoAnswer({ f }: { f: Finding }) {
  const answer = useContext(Writes);
  const [error, setError] = useState<string | null>(null);
  const questions = questionsOf(f);
  // Only a ruling given since the last save: new words on a saved ruling are written again instead (answerChoices).
  // Nor words already in the FSD's chapter (an AI's draft): clearing the ruling wouldn't take them out again.
  if (!answer || f.committed !== false || f.by || questions.length === 0 || f.takenOut || f.ruling === 'Written into the FSD') return null;
  return (
    <>
      <button type="button" className="link-button inline" onClick={() => answer(questions, 'clear').catch((e: Error) => setError(e.message))}>
        Undo this answer
      </button>
      {error && <p className="answer-error" role="alert">{error}</p>}
    </>
  );
}

/** The finding's status word; `Status` gives it its look. */
export function findingMark(f: Finding): string {
  if (f.waiting) return f.standing === 'unconfirmed' ? 'To confirm' : 'Needs your ruling';
  if (f.follows) return 'Goes with the feature';
  if (f.oldWords === 'owed') return 'FSD still to change';
  if (f.needsWords) return 'Words needed';
  if (f.takenOut) return 'Taken out of the FSD';
  if (f.ruling.startsWith('Not in scope')) return 'Out of scope';
  if (f.kind === 'not-a-match') return 'Not a match';
  if (f.kind === 'agreed') return 'Agreed';
  const ruled: Record<string, string> = {
    'code-right': 'Ruled: the app is right', 'fsd-right': 'Ruled: the FSD is right', restated: 'Ruled: new words',
    keep: 'Ruled: keep it', remove: 'Ruled: take it out of the app',
  };
  return ruled[f.rulingCode ?? ''] ?? 'Ruled';
}

/** D681: the kind in plain words, beside the status at the box's top. */
export const kindSays: Record<Finding['kind'], string> = {
  differs: 'The FSD and the app say different things.',
  'not-in-app': "The FSD says it; the app doesn't do it.",
  'not-in-fsd': "The app does it; the FSD doesn't mention it.",
  'not-a-match': 'Ruled not a real match.',
  agreed: 'The app does what the FSD says.',
};

/** D681: what a side says when it has nothing of its own. */
const fsdNone = 'Says nothing about this.';
export const appNone = (f: Finding) => (f.kind === 'agreed' ? 'Does what the FSD says.' : 'No note from the review.');

export function RulingLine({ f }: { f: Finding }) {
  const s = rulingSentence(f);
  return (
    <span className={f.waiting ? 'finding-ruling waiting' : 'finding-ruling'}>
      {s.lead}
      <strong>{s.decision}</strong>
      {s.tail}
    </span>
  );
}

const ago = (iso: string | null | undefined, now = Date.now()) => {
  if (!iso) return '';
  const days = Math.floor((now - Date.parse(iso)) / 86_400_000);
  if (Number.isNaN(days)) return '';
  return days <= 0 ? 'today' : days === 1 ? 'yesterday' : days < 30 ? `${days} days ago` : `on ${dayOf(iso)}`;
};

/** What a finding needs from the page beyond the finding itself: the tickets linked to it and their actions. */
export interface TicketActions {
  /** "Check for new comments": a free pull of the ticket (D721 (3)). */
  pull: (key: string) => Promise<void>;
  /** D722: post this finding's saved ruling to the ticket. */
  post: (key: string, entry: string) => Promise<void>;
  /** D799: the project's tracker, null when it has none, and what makes a ticket of a saved ruling there. */
  tracker?: string | null;
  create?: (entry: string) => Promise<void>;
}

/** A ticket's key, a link when its address is known. */
export const TicketKey = ({ t }: { t: { key: string; url?: string | null } }) =>
  t.url ? <a href={t.url} target="_blank" rel="noreferrer">{t.key}</a> : <>{t.key}</>;

/** D796, D799: the click that makes an edge case or a ruling a ticket in the project's own tracker, under this person's sign-in. */
export function CreateTicket({ tracker, create }: { tracker: string; create: () => Promise<void> }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const make = async () => {
    setBusy(true);
    setError(null);
    try { await create(); } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <>
      <button type="button" className="link-button inline" disabled={busy} onClick={make}>{busy ? `Creating a ${tracker} ticket…` : `Create ${tracker} ticket`}</button>
      {error && <p className="answer-error" role="alert">{error}</p>}
    </>
  );
}

/** D799: a saved ruling that the app must change. Only these become tickets: "the app is right" changes the FSD's words alone. */
export const asksForChange = (f: Finding) => (f.rulingCode === 'fsd-right' || f.rulingCode === 'remove') && f.standing === 'ruled'
  && f.committed === true && !f.waiting && !f.follows && !f.ruling.startsWith('Not in scope');

/** D799: the ticket a ruling became, or the click that creates it; nothing for one whose ticket the box already names. */
export function RulingTicket({ f, tickets, actions, listed = false }: { f: Finding; tickets: LinkedTicket[]; actions?: TicketActions; listed?: boolean }) {
  const linked = tickets.filter((t) => f.entry && t.entries.some((l) => l.entry === f.entry));
  const asks = asksForChange(f);
  const shown = linked.filter((t) => !t.question && t.key !== f.ticket && (asks || t.entries.some((l) => l.entry === f.entry && l.how === 'created')));
  if (shown.length > 0) return listed ? null : <>{shown.map((t) => <p key={t.key} className="note">Ticket <TicketKey t={t} /></p>)}</>;
  if (!asks || !f.entry || linked.length > 0 || f.ticket || !actions?.tracker || !actions.create) return null;
  return <CreateTicket tracker={actions.tracker} create={() => actions.create!(f.entry!)} />;
}

/** D721 (3), D727 (1): a ticket whose posted question asks this finding's ruling is that ruling: one line in its box, with
 * the latest comment after the question, and "Check for new comments". */
export function TicketNote({ t, actions }: { t: LinkedTicket; actions?: TicketActions }) {
  const [busy, setBusy] = useState(false);
  const [said, setSaid] = useState<string | null>(null);
  const check = async () => {
    if (!actions) return;
    setBusy(true);
    setSaid(null);
    try {
      await actions.pull(t.key);
      setSaid(`Checked ${t.key} just now.`);
    } catch (e) {
      setSaid((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className="ticket-note">
      <span className="side-label">Also asked in ticket <TicketKey t={t} /></span>
      {t.comment ? (
        <blockquote className="ticket-comment">
          <p><Inline text={t.comment.text ?? ''} /></p>
          <footer>{t.comment.author ?? 'Someone'} on {t.key}, latest comment, {ago(t.comment.created)}.</footer>
        </blockquote>
      ) : (
        <p className="note">No reply on {t.key} since the question was posted{t.pulled ? ` (pulled ${ago(t.pulled)})` : ''}.</p>
      )}
      {actions && (
        <span className="ticket-actions">
          <button type="button" className="link-button inline" disabled={busy} onClick={check}>
            {busy ? 'Checking…' : 'Check for new comments'}
          </button>
          {said && <span className="note" role="status">{said}</span>}
        </span>
      )}
    </div>
  );
}

/** D722: once the ruling on a finding a ticket asked about is saved, one click posts it to that ticket, never by itself. */
export function PostRuling({ t, entry, actions }: { t: LinkedTicket; entry: string; actions: TicketActions }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const done = t.posted.find((p) => p.entry === entry);
  if (done)
    return <p className="note">Posted to {t.key}{done.by ? ` by ${done.by}` : ''}{done.at ? ` ${ago(done.at)}` : ''}.</p>;
  const post = async () => {
    setBusy(true);
    setError(null);
    try {
      await actions.post(t.key, entry);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return (
    <span className="post-ruling">
      <button type="button" className="button button-secondary" disabled={busy} onClick={post}>
        {busy ? `Posting to ${t.key}…` : `Post to ${t.key}`}
      </button>
      <span className="note">Tells the ticket your saved ruling, as a comment under your own login.</span>
      {error && <span className="answer-error" role="alert">{error}</span>}
    </span>
  );
}

/** What can still be done about a finding beside answering it: change a saved ruling, post it to the ticket that asked, and
 * which ticket it came from. */
export function useFollowUps(f: Finding, tickets: LinkedTicket[], actions?: TicketActions) {
  const answer = useContext(Writes);
  const asking = tickets.filter((t) => t.question && f.entry && t.entries.some((l) => l.entry === f.entry));
  return {
    asking,
    canChange: !f.waiting && !f.needsWords && !f.follows && f.committed !== false && questionsOf(f).length > 0 && !f.ruling.startsWith('Not in scope') && !f.takenOut && !!answer,
    // D722: a saved ruling a ticket asked about, with a "Post to" button per ticket.
    toPost: !f.waiting && f.committed === true && f.entry && actions ? asking : [],
    fromTicket: f.ticket && !asking.some((t) => t.key === f.ticket) ? tickets.find((t) => t.key === f.ticket) ?? { key: f.ticket } : null,
    tickets,
  };
}

/** D681, D729: one finding on a sentence of the FSD, one closed box: its status at the top with the kind in
 * words, the FSD and the app side by side, a ticket asking it, and the answer strip at the bottom (tinted while it waits).
 * What the app does that the FSD doesn't mention is one list instead (`GapList`, D764). */
export function FindingBox({ f, tickets = [], actions, open }: { f: Finding; tickets?: LinkedTicket[]; actions?: TicketActions; /** D803: to its sentence's own page. */ open?: ReactNode }) {
  return (
    <FindingFrame f={f} word={findingMark(f)} says={f.takenOut ? "The FSD said it; the app doesn't do it." : kindSays[f.kind]} tickets={tickets} actions={actions} open={open}>
      <div className="compare">
        <div className="side side-fsd">
          <span className="side-label">{f.takenOut ? 'The FSD said' : 'The FSD says'}</span>
          {f.fsd ? <span className="side-text"><Inline text={f.fsd} /></span> : <span className="side-text none">{fsdNone}</span>}
        </div>
        <div className="side side-app">
          <span className="side-label">The app does</span>
          {f.app.map((a, i) => (
            <span key={i} className="side-text"><Inline text={a} /></span>
          ))}
          {f.app.length === 0 && <span className="side-text none">{appNone(f)}</span>}
        </div>
      </div>
    </FindingFrame>
  );
}

/** The box around a finding, in a section's Rulings and on its sentence's own page (D803): its status, what it says, a ticket asking it,
 * and the answers. `listed`: the page lists its tickets itself. */
export function FindingFrame({ f, word, says, tickets, actions, open, listed = false, children }: {
  f: Finding; word: string; says: string; tickets: LinkedTicket[]; actions?: TicketActions; open?: ReactNode; listed?: boolean; children: ReactNode;
}) {
  const { asking, ...rest } = useFollowUps(f, tickets, actions);
  return (
    <div className="finding">
      <div className="finding-head">
        <Status word={word} />
        <span className="finding-kind-says">{says}</span>
        {open}
      </div>
      {children}
      {asking.map((t) => <TicketNote key={t.key} t={t} actions={actions} />)}
      <div className={f.waiting || f.needsWords ? 'ruling-strip waiting' : 'ruling-strip'}>
        {/* The box's top already says "Needs your ruling": the strip doesn't say it again (fresh review, D728). */}
        {saysMore(f) && <RulingLine f={f} />}
        <StripBody f={f} {...rest} actions={actions} listed={listed} />
      </div>
    </div>
  );
}

/** Whether the ruling line adds anything to the status word. */
export const saysMore = (f: Finding) => !(f.waiting && f.committed !== false && (f.ruling === 'Waiting for a ruling' || f.ruling === 'To confirm'));

/** D760: a ruling that changes the FSD isn't finished while the FSD still has the old words: said, never left to look done. */
export function oldWordsSay(f: Pick<Finding, 'oldWords' | 'takeOut'>): string {
  if (f.oldWords === 'owed') return 'The FSD still has the old words.';
  return f.takeOut ? 'The FSD still has this sentence. Saving takes it out.' : 'The FSD still has the old words. Saving puts the new ones in.';
}

/** The answers and what else can be done, under a finding or in its row of the list (`about`). */
export function StripBody({ f, fromTicket, tickets, canChange, toPost, actions, about, places, listed = false }: {
  f: Finding; listed?: boolean; places?: Places; fromTicket: { key: string; url?: string | null } | null; tickets: LinkedTicket[]; canChange: boolean; toPost: LinkedTicket[]; actions?: TicketActions; about?: string;
}) {
  const [changing, setChanging] = useState(false);
  const goesTo = f.goesIn && places?.sections.find((s) => s.id === f.goesIn)?.label;
  return (
    <div className="strip-body">
      {fromTicket && <span className="note">From the reply on <TicketKey t={fromTicket} />.</span>}
      {f.oldWords && <p className="old-words">{oldWordsSay(f)}</p>}
      {f.words && <span className="ruling-words"><span className="finding-label">The new words: </span>“<Inline text={f.words} />”{goesTo && <> At the end of {goesTo}.</>}</span>}
      <UndoAnswer f={f} />
      {canChange && !changing && (
        <button type="button" className="link-button inline" onClick={() => setChanging(true)}>Change</button>
      )}
      <AnswerFor f={f} override={changing ? kindChoices(f) : undefined} onDone={() => setChanging(false)} about={about} places={places} />
      {changing && <button type="button" className="link-button inline" onClick={() => setChanging(false)}>Keep the ruling as it is</button>}
      {!changing && <RulingTicket f={f} tickets={tickets} actions={actions} listed={listed} />}
      {toPost.map((t) => <PostRuling key={t.key} t={t} entry={f.entry!} actions={actions!} />)}
    </div>
  );
}

/** D722: the saved rulings tickets asked about and not yet posted back: one "Post to KEY" each, shown after Save. */
export function rulingsToPost(findings: Finding[], tickets: LinkedTicket[]): { t: LinkedTicket; f: Finding }[] {
  const out: { t: LinkedTicket; f: Finding }[] = [];
  for (const t of tickets) {
    if (!t.question) continue;
    for (const l of t.entries) {
      const f = findings.find((x) => x.entry === l.entry);
      if (f && !f.waiting && f.committed === true && !t.posted.some((p) => p.entry === l.entry)) out.push({ t, f });
    }
  }
  return out;
}
