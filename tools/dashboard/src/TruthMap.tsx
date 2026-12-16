import { createContext, useContext, useState } from 'react';
import type React from 'react';
import type { Control, Finding, LinkedTicket } from './types';
import { Check, ChevronDown, Pencil } from './icons';

/** D705: records an answer (the questions it answers, the answer, the PM's words; D760: or that its sentence goes out of the
 * FSD) and shows the page again. */
export type Answer = (questions: number[], answer: string | null, words?: string, takeOut?: boolean) => Promise<void>;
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

/** Findings that only list controls and stand the same way (same kind, ruling, who, when) read as one: the tag and the
 * ruling once, the controls under their screen (D677). Nothing is dropped: every control of every finding stays. */
export function mergeFindings(findings: Finding[]): Finding[] {
  const out: Finding[] = [];
  const onlyControls = (f: Finding) => f.controls.length > 0 && !f.fsd && f.app.length === 0 && !f.words;
  for (const f of findings) {
    const last = out[out.length - 1];
    if (last && onlyControls(last) && onlyControls(f) && last.kind === f.kind && last.ruling === f.ruling && last.waiting === f.waiting
      && last.by === f.by && last.on === f.on && last.committed === f.committed)
      // D705: each question in the group keeps its own controls, so each is answered on its own.
      out[out.length - 1] = { ...last, controls: [...last.controls, ...f.controls], parts: [...partsOf(last), ...partsOf(f)] };
    else out.push(f);
  }
  return out;
}

const day = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });

/** Who answered and when, and whether the answer is final (committed) or still a draft: "(Planter PM, 18 Nov 2026)". */
export function answeredWords(f: Pick<Finding, 'by' | 'on' | 'committed' | 'waiting'>): string {
  if (f.waiting && f.committed !== false) return '';
  const parts = [f.by, f.on ? day.format(new Date(`${f.on}T00:00:00Z`)) : null].filter(Boolean) as string[];
  if (f.committed === false) parts.push('not saved yet');
  return parts.length ? ` (${parts.join(', ')})` : '';
}

/**
 * D680: the ruling as one plain sentence, first in the finding: who, when, then what they decided, the decision in bold.
 * "Planter PM ruled on 18 Nov 2026: **the app is right**." A finding nobody has answered keeps its status words
 * ("Waiting for a ruling"); one with no person behind it keeps the old form.
 */
export function rulingSentence(f: Pick<Finding, 'ruling' | 'by' | 'on' | 'committed' | 'waiting'>): { lead: string; decision: string; tail: string } {
  const when = f.on ? ` on ${day.format(new Date(`${f.on}T00:00:00Z`))}` : '';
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

function controlName(c: Control) {
  const kind = c.kind;
  return c.label !== null ? (
    <>“<Inline text={c.label} />” {kind}</>
  ) : (
    <>{kind[0].toUpperCase() + kind.slice(1)} with no label (<code>{c.code}</code>)</>
  );
}

/** Where a control is: its screen, and its page when one address shows several (D676). */
const placeOf = (c: Control) => `${c.screen}${c.page ?? ''}`;

function ControlList({ controls }: { controls: Control[] }) {
  const places = [...new Set(controls.map(placeOf))];
  return (
    <>
      {places.map((place) => {
        const first = controls.find((c) => placeOf(c) === place)!;
        return (
        <div key={place} className="controls">
          <span className="finding-label">
            {first.pageTitle ? <>On the page “<Inline text={first.pageTitle} />” (<code>{place}</code>)</> : <>On <code>{place}</code></>}
          </span>
          <ul>
            {controls.filter((c) => placeOf(c) === place).map((c, i) => (
              <li key={i}>
                <span className="control-name">{controlName(c)}</span>
                {c.does && <>: <Inline text={c.does} /></>}
              </li>
            ))}
          </ul>
        </div>
        );
      })}
    </>
  );
}

/** D735: in a box of several controls, the app side says where they are and how many; each is a row under the ruling. */
function ControlsWhere({ controls }: { controls: Control[] }) {
  const places = [...new Set(controls.map(placeOf))];
  const first = controls[0];
  const where = places.length > 1 ? <>On {places.length} screens</> : first.pageTitle
    ? <>On the page “<Inline text={first.pageTitle} />” (<code>{places[0]}</code>)</> : <>On <code>{places[0]}</code></>;
  return <>{where}: {controls.length} things the FSD doesn’t mention.</>;
}

/** The questions a finding (or a merged group of them) stands for, each with its controls. */
export const partsOf = (f: Pick<Finding, 'question' | 'parts' | 'controls'>): { question: number; controls: Control[] }[] =>
  f.parts ?? (f.question != null ? [{ question: f.question, controls: f.controls }] : []);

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
}

const ownWords: Choice = { answer: null, label: 'In my own words', ask: 'The rule, in your words. It becomes the FSD\'s sentence.' };
/** D760: the FSD's sentence, to change so it says what the app does. */
const changeWords: Choice = { answer: 'code', label: 'Write the new sentence', ask: 'Change the FSD\'s sentence to say what the app does.', change: true };
const takeItOut: Choice = { answer: 'code', label: 'Take the sentence out of the FSD', takeOut: true };
const keepWords = 'What should it do? One sentence. It goes into the FSD.';

/**
 * D705 (was D693's line for Claude): the answers that fit a finding, in the order of the box above them, each named by
 * what happens (DESIGN.md rule 8). The words go to `fsd rule` as `/stangent:rule` sends them (D371). Null when the
 * finding has nothing to answer or no question number.
 */
export function answerChoices(f: Pick<Finding, 'kind' | 'standing' | 'waiting' | 'needsWords' | 'question' | 'parts' | 'controls'> & Partial<Pick<Finding, 'by' | 'committed' | 'rulingCode' | 'oldWords' | 'takeOut' | 'takenOut'>>): Choice[] | null {
  if (partsOf(f).length === 0 || f.takenOut) return null;
  // D760: the new sentence a saved "the app is right" got since: changed again, or left for later, which keeps the ruling.
  if (!f.waiting && f.committed === false && f.by && f.rulingCode === 'code-right' && f.oldWords)
    return [{ ...changeWords, label: f.takeOut ? 'Write a new sentence instead' : 'Change the new sentence' }, { answer: 'code', label: 'Leave the old words for now' }];
  // Ruled, and the FSD still has the old words.
  if (!f.waiting && f.oldWords === 'owed') return f.kind === 'not-in-app' ? [takeItOut, { ...changeWords, label: 'Write a new sentence' }] : [changeWords];
  // New words not saved yet on a ruling someone saved before (git still names its author): written again, never undone,
  // since undoing would clear the saved ruling with them.
  if (!f.waiting && f.committed === false && f.by)
    return [f.kind === 'not-in-fsd' ? { answer: 'keep', label: 'Write the words again', ask: keepWords } : { ...ownWords, label: 'Write the words again' }];
  // A keep that still owes its sentence (D417): the sentence is the answer. D727 (4): "Add this to the FSD".
  if (!f.waiting && f.needsWords) return [{ answer: 'keep', label: 'Add it to the FSD', ask: keepWords }];
  if (!f.waiting) return null;
  const byKind = kindChoices(f);
  return f.standing === 'not-found' ? [{ answer: 'drop', label: 'Take it off the list' }, ...byKind] : byKind;
}

/** The answers a finding of this kind takes, waiting or not: offered again by "Change" on a ruled finding (D727 (4)). */
export function kindChoices(f: Pick<Finding, 'kind' | 'standing'>): Choice[] {
  return f.standing === 'unconfirmed' || f.kind === 'agreed' || f.kind === 'not-a-match'
    ? [{ answer: 'yes', label: 'Yes, the app does this' }, { answer: 'no', label: "No, it doesn't" }]
    : f.kind === 'not-in-fsd'
      ? [{ answer: 'keep', label: 'Add it to the FSD', ask: keepWords }, { answer: 'remove', label: 'Take it out of the app' }]
      : [{ answer: 'fsd', label: 'The FSD is right: change the app' }, { ...changeWords, label: 'The app is right: change the FSD', later: true }, ownWords];
}

/** D727 (4), D735: one line under the answer buttons saying what each of two answers changes; empty when it would only repeat
 * what is on screen (the sentence field's label says a sentence goes into the FSD; the ruling line and the save bar say an
 * answer is a draft until saved). */
export function choicesSay(choices: Choice[]): string {
  const has = (a: string) => choices.some((c) => c.answer === a);
  return has('fsd')
    ? '“The FSD is right” asks for the app to change; “The app is right” changes the FSD’s words to match the app.'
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

/** D705: the answer buttons in a finding's strip. A group of controls shown as one (D677) is answered control by control:
 * each needs its own sentence. D735: each control is a row with what it does, its answer folded behind "Answer", and the
 * outcome line said once under the rows. */
function AnswerBox({ f, choices, onDone }: { f: Finding; choices?: Choice[]; onDone?: () => void }) {
  const parts = partsOf(f);
  if (parts.length <= 1) return <AnswerFor f={f} questions={parts.map((p) => p.question)} override={choices} onDone={onDone} draft={draftOf(parts[0]?.controls ?? [])} />;
  const say = choicesSay(choices ?? answerChoices(f) ?? []);
  return (
    <div className="answer-parts">
      {parts.map((p) => <AnswerPart key={p.question} f={f} question={p.question} controls={p.controls} choices={choices} onDone={onDone} />)}
      {say && <p className="answer-say">{say}</p>}
    </div>
  );
}

/** D735, D736: one control of a group: its name and what it does, its answer buttons at the row's right (a sentence field
 * opens under the row, full width). */
function AnswerPart({ f, question, controls, choices, onDone }: { f: Finding; question: number; controls: Control[]; choices?: Choice[]; onDone?: () => void }) {
  return (
    <div className="answer-part">
      <span className="answer-part-name">
        {/* Two controls in one row read one per line (D737). */}
        {controls.map((c, i) => (
          <span key={i} className="answer-part-control"><span className="control-name">{controlName(c)}</span>{c.does && <>: <Inline text={c.does} /></>}</span>
        ))}
      </span>
      <AnswerFor f={f} questions={[question]} override={choices} onDone={onDone} quiet draft={draftOf(controls)} />
    </div>
  );
}

const laterSays = 'Leave it for later and the FSD keeps the old words. On Review and save, an AI can draft new ones under a spending limit you type.';

/** The answers for one question (or a finding's one question): buttons, and a sentence field in place when one is needed. */
function AnswerFor({ f, questions, override, onDone, quiet = false, draft }: { f: Finding; questions: number[]; override?: Choice[]; onDone?: () => void; quiet?: boolean; draft?: string }) {
  const answer = useContext(Writes);
  const [typing, setTyping] = useState<Choice | null>(null);
  const [text, setText] = useState('');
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
    setText(c.change ? f.words ?? f.fsd ?? '' : '');
  };
  const send = async (c: Choice, words?: string, takeOut?: boolean) => {
    setBusy(true);
    setError(null);
    try {
      await (takeOut ? answer(questions, c.answer, undefined, true) : answer(questions, c.answer, words));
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
  return (
    <div className="answer">
      <div className="answer-buttons" role="group" aria-label={`Your answer${questions.length === 1 && partsOf(f).length > 1 ? ` (question ${questions[0]})` : ''}`}>
        {choices.map((c) => (c.answer === 'keep' && c.ask && draft ? (
          // D737: with the review's description at hand, a keep is one click (the description as the FSD's sentence) or an
          // edit that starts from it. Each icon says what it does on hover and to a screen reader.
          <span key={c.label} className="icon-pair">
            <button type="button" className="icon-button" disabled={busy} title="Add this description to the FSD as it is"
              aria-label="Add this description to the FSD as it is" onClick={() => send(c, draft)}>
              <Check />
            </button>
            <button type="button" className="icon-button" disabled={busy} title="Edit the sentence first"
              aria-label="Edit the sentence first" aria-expanded={typing === c}
              onClick={() => { if (typing === c) setTyping(null); else { setTyping(c); setText(draft); } }}>
              <Pencil />
            </button>
          </span>
        ) : (
          <button key={c.label} type="button" className={c.answer === null ? 'link-button' : 'button button-secondary'} disabled={busy}
            aria-expanded={c.ask ? typing?.label === c.label : undefined} onClick={() => (c.ask ? open(c) : send(c, undefined, c.takeOut))}>
            {c.label}
          </button>
        )))}
      </div>
      {typing && asksFirst ? (
        <div className="answer-words" role="group" aria-label="What happens to the FSD's sentence">
          <p>The app doesn’t do this. What should happen to the FSD’s sentence?</p>
          <div className="answer-actions">
            <button type="button" className="button button-primary" disabled={busy} onClick={() => send(typing, undefined, true)}>Take it out of the FSD</button>
            <button type="button" className="button button-secondary" disabled={busy} onClick={() => setRewording(true)}>Write a new sentence</button>
            <button type="button" className="link-button" disabled={busy} onClick={() => send(typing)}>Leave the old words for now</button>
          </div>
          <p className="note">{laterSays}</p>
        </div>
      ) : typing && (
        <form className="answer-words" onSubmit={(e) => { e.preventDefault(); if (text.trim() && !same) send(typing, text.trim()); }}>
          <label htmlFor={fieldId}>{typing.ask}</label>
          <textarea id={fieldId} rows={typing.change ? 3 : 2} value={text} onChange={(e) => setText(e.target.value)} />
          <div className="answer-actions">
            <button type="submit" className="button button-primary" disabled={busy || !text.trim() || same}>Record answer</button>
            {typing.later && <button type="button" className="link-button" disabled={busy} onClick={() => send(typing)}>Leave the old words for now</button>}
            <button type="button" className="link-button" onClick={() => setTyping(null)}>Cancel</button>
          </div>
          {typing.later && <p className="note">{laterSays}</p>}
        </form>
      )}
      {!quiet && choicesSay(choices) && <p className="answer-say">{choicesSay(choices)}</p>}
      {busy && <p className="note" role="status">Recording your answer…</p>}
      {error && <p className="answer-error" role="alert">{error}</p>}
    </div>
  );
}

/** D705: an answer not saved yet can be taken back before Save. */
function UndoAnswer({ f }: { f: Finding }) {
  const answer = useContext(Writes);
  const [error, setError] = useState<string | null>(null);
  const questions = partsOf(f).map((p) => p.question);
  // Only a ruling given since the last save: new words on a saved ruling are written again instead (answerChoices).
  // Nor words already in the FSD's chapter (an AI's draft): clearing the ruling wouldn't take them out again.
  if (!answer || f.committed !== false || f.by || questions.length === 0 || f.takenOut || f.ruling === 'Written into the FSD') return null;
  return (
    <>
      <button type="button" className="link-button undo" onClick={() => answer(questions, 'clear').catch((e: Error) => setError(e.message))}>
        {questions.length === 1 ? 'Undo this answer' : 'Undo these answers'}
      </button>
      {error && <p className="answer-error" role="alert">{error}</p>}
    </>
  );
}


/** The finding's status as a dot and its word (D724, D729): the colour only backs the word up (DESIGN.md rule 5). */
export function findingMark(f: Finding): { word: string; tone: string } {
  if (f.waiting) return { word: 'Needs your ruling', tone: 'accent' };
  if (f.oldWords === 'owed') return { word: 'FSD still to change', tone: 'info' };
  if (f.needsWords) return { word: 'Words needed', tone: 'info' };
  if (f.takenOut) return { word: 'Taken out of the FSD', tone: 'ruled' };
  if (f.ruling.startsWith('Not in scope')) return { word: 'Out of scope', tone: 'neutral' };
  if (f.kind === 'not-a-match') return { word: 'Not a match', tone: 'neutral' };
  if (f.kind === 'agreed') return { word: 'Agreed', tone: 'ok' };
  const ruled: Record<string, string> = {
    'code-right': 'Ruled: the app is right', 'fsd-right': 'Ruled: the FSD is right', restated: 'Ruled: new words',
    keep: 'Ruled: keep it', remove: 'Ruled: take it out of the app',
  };
  return { word: ruled[f.rulingCode ?? ''] ?? 'Ruled', tone: 'ruled' };
}

export function Dot({ tone, word, hollow = false }: { tone: string; word: string; hollow?: boolean }) {
  return (
    <span className="dot-word">
      <span className={`dot dot-${tone}${hollow ? ' dot-hollow' : ''}`} aria-hidden="true" />
      {word}
    </span>
  );
}

/** D681: the kind in plain words, beside the status at the box's top. */
const kindSays: Record<Finding['kind'], string> = {
  differs: 'The FSD and the app say different things.',
  'not-in-app': "The FSD says it; the app doesn't do it.",
  'not-in-fsd': "The app does it; the FSD doesn't say it.",
  'not-a-match': 'Ruled not a real match.',
  agreed: 'The app does what the FSD says.',
};

/** D681: what a side says when it has nothing of its own. */
const fsdNone = 'Says nothing about this.';
const appNone = (f: Finding) => (f.kind === 'agreed' ? 'Does what the FSD says.' : 'No note from the review.');

function RulingLine({ f }: { f: Finding }) {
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
  return days <= 0 ? 'today' : days === 1 ? 'yesterday' : days < 30 ? `${days} days ago` : `on ${day.format(new Date(iso))}`;
};

/** What a finding needs from the page beyond the finding itself: the tickets linked to it and their actions. */
export interface TicketActions {
  /** "Check for new comments": a free pull of the ticket (D721 (3)). */
  pull: (key: string) => Promise<void>;
  /** D722: post this finding's saved ruling to the ticket. */
  post: (key: string, entry: string) => Promise<void>;
}

/** D721 (3), D727 (1): a ticket whose posted question asks this finding's ruling is that ruling: one line in its box, with
 * the latest comment after the question, and "Check for new comments". */
function TicketNote({ t, actions }: { t: LinkedTicket; actions?: TicketActions }) {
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
      <span className="side-label">Also asked in ticket {t.url ? <a href={t.url} target="_blank" rel="noreferrer">{t.key}</a> : t.key}</span>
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

/** D681, D729: one finding, one closed box: its status as a dot and word at the top with the kind in words, the FSD and the
 * app side by side, a ticket asking it, and the answer strip at the bottom (tinted while it waits). */
export function FindingBox({ f, tickets = [], actions }: { f: Finding; tickets?: LinkedTicket[]; actions?: TicketActions }) {
  const [changing, setChanging] = useState(false);
  const answer = useContext(Writes);
  const appEmpty = f.app.length === 0 && f.controls.length === 0;
  const mark = findingMark(f);
  const asking = tickets.filter((t) => t.question && f.entry && t.entries.some((l) => l.entry === f.entry));
  const canChange = !f.waiting && !f.needsWords && f.committed !== false && partsOf(f).length > 0 && !f.ruling.startsWith('Not in scope') && !f.takenOut && !!answer;
  // D722: a saved ruling a ticket asked about, with a "Post to" button per ticket.
  const toPost = !f.waiting && f.committed === true && f.entry && actions ? asking : [];
  const fromTicket = f.ticket && !asking.some((t) => t.key === f.ticket) ? f.ticket : null;
  // D736: a strip of several questions folds behind one toggle beside its ruling line, starting hidden; a strip with one
  // question has no toggle (the owner: "if its just one no need this toggle").
  const many = partsOf(f).length;
  const hasMore = many > 1 && ((!!answer && !!answerChoices(f)) || canChange || !!f.words || toPost.length > 0 || (!!answer && f.committed === false && !f.by));
  const [shown, setShown] = useState(false);
  const open = !hasMore || shown;
  const stripId = `strip-${f.entry ?? f.question ?? ''}`;
  const group = many > 1 && f.controls.length > 0;
  const body = <StripBody f={f} id={stripId} group={group} fromTicket={fromTicket} canChange={canChange} changing={changing}
    setChanging={setChanging} toPost={toPost} actions={actions} />;
  return (
    <div className="finding">
      <div className="finding-head">
        <Dot tone={mark.tone} word={mark.word} />
        <span className="finding-kind-says">{f.takenOut ? "The FSD said it; the app doesn't do it." : kindSays[f.kind]}</span>
      </div>
      {group ? (
        // D739: a group of controls has nothing on the FSD's side; one line says where and how many.
        <p className="controls-where"><ControlsWhere controls={f.controls} /></p>
      ) : <div className="compare">
        <div className="side side-fsd">
          <span className="side-label">{f.takenOut ? 'The FSD said' : 'The FSD says'}</span>
          {f.fsd ? <span className="side-text"><Inline text={f.fsd} /></span> : <span className="side-text none">{fsdNone}</span>}
        </div>
        <div className="side side-app">
          <span className="side-label">The app does</span>
          {f.app.map((a, i) => (
            <span key={i} className="side-text"><Inline text={a} /></span>
          ))}
          {f.controls.length > 0 && <ControlList controls={f.controls} />}
          {appEmpty && <span className="side-text none">{appNone(f)}</span>}
        </div>
      </div>}
      {asking.map((t) => <TicketNote key={t.key} t={t} actions={actions} />)}
      <div className={f.waiting || f.needsWords ? 'ruling-strip waiting' : 'ruling-strip'}>
        <div className="strip-head">
          {/* The box's top already says "Needs your ruling": the strip doesn't say it again (fresh review, D728). */}
          {!(f.waiting && f.committed !== false && f.ruling === 'Waiting for a ruling') ? <RulingLine f={f} /> : <span />}
          {hasMore && (
            <button type="button" className="button button-secondary strip-toggle" aria-expanded={shown} aria-controls={stripId} onClick={() => setShown(!shown)}>
              {shown ? 'Hide answers' : `Show ${many} answers`}
              <ChevronDown className={shown ? 'chevron-down open' : 'chevron-down'} />
            </button>
          )}
        </div>
        {open && !group && body}
      </div>
      {/* D739: a group's controls sit below the tinted line, on the box's own background. */}
      {open && group && body}
    </div>
  );
}

/** D760: a ruling that changes the FSD isn't finished while the FSD still has the old words: said, never left to look done. */
export function oldWordsSay(f: Pick<Finding, 'oldWords' | 'takeOut'>): string {
  if (f.oldWords === 'owed') return 'The FSD still has the old words.';
  return f.takeOut ? 'The FSD still has this sentence. Saving takes it out.' : 'The FSD still has the old words. Saving puts the new ones in.';
}

function StripBody({ f, id, group, fromTicket, canChange, changing, setChanging, toPost, actions }: {
  f: Finding; id: string; group: boolean; fromTicket: string | null; canChange: boolean; changing: boolean;
  setChanging: (c: boolean) => void; toPost: LinkedTicket[]; actions?: TicketActions;
}) {
  return (
        <div className={group ? 'strip-body control-list' : 'strip-body'} id={id}>
        {fromTicket && <span className="note">From the reply on {fromTicket}.</span>}
        {f.oldWords && <p className="old-words">{oldWordsSay(f)}</p>}
        {f.words && <span className="ruling-words"><span className="finding-label">The new words: </span>“<Inline text={f.words} />”</span>}
        <UndoAnswer f={f} />
        {canChange && !changing && (
          <button type="button" className="link-button inline" onClick={() => setChanging(true)}>Change</button>
        )}
        {changing ? (
          <>
            <AnswerBox f={f} choices={kindChoices(f)} onDone={() => setChanging(false)} />
            <button type="button" className="link-button inline" onClick={() => setChanging(false)}>Keep the ruling as it is</button>
          </>
        ) : (
          <AnswerBox f={f} />
        )}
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
