import { useState } from 'react';
import { AddToPage, Bin } from './icons';

/** A section of the FSD as the form lists it. */
export type SectionChoice = { id: string; label: string };
/** Puts the PM's sentence at the end of a section (POST /api/place): about a behaviour, by its id, or a whole feature,
 * `feature:<id>` (D762). When the section says it already (D759) nothing is added and it is linked to that sentence: what to tell
 * the PM comes back. */
export type PlaceSentence = (on: string, section: string, words: string) => Promise<string | void>;
/** D762: the PM's other answer, or taking one back, on a whole feature (`feature:<id>`) or one behaviour (`flow:<id>`) the review never listed. */
export type RuleOn = (on: string, answer: 'remove' | 'clear') => Promise<void>;

/** D769: the two answers on what the FSD doesn't mention, as a row of the list shows them: an icon each. What each icon means is
 * said once, at the list's top (`AnswerKey`), and on the button itself to a pointer, the keyboard and a screen reader. */
export const gapAnswers = { keep: { label: 'Add it to the FSD', Icon: AddToPage }, remove: { label: 'Take it out of the app', Icon: Bin } };

export function GapAnswer({ answer, disabled, open, onClick }: { answer: keyof typeof gapAnswers; disabled: boolean; /** Its sentence field is open; none when it has no field. */ open?: boolean; onClick: () => void }) {
  const { label, Icon } = gapAnswers[answer];
  return <button type="button" className="icon-button" aria-label={label} data-says={label} aria-expanded={open} disabled={disabled} onClick={onClick}><Icon /></button>;
}

/** What the rows' icons mean, in words, once. Each button has its own name for a screen reader, so this is only seen. */
export function AnswerKey() {
  return (
    <p className="answer-key" aria-hidden="true">
      {Object.values(gapAnswers).map(({ label, Icon }) => <span key={label}><Icon /> {label}</span>)}
    </p>
  );
}

/** Where a sentence goes: the same choice on every row (D767). */
export function SectionPick({ id, value, onPick, suggested = [], sections }: { id: string; value: string; onPick: (section: string) => void; suggested?: SectionChoice[]; sections: SectionChoice[] }) {
  const options = (list: SectionChoice[]) => list.map((s) => <option key={s.id} value={s.id}>{s.label}</option>);
  const others = sections.filter((s) => !suggested.some((x) => x.id === s.id));
  return (
    <div className="place">
      <label htmlFor={id}>At the end of</label>
      <select id={id} value={value} onChange={(e) => onPick(e.target.value)}>
        <option value="">Pick a section</option>
        {suggested.length > 0 ? (
          <>
            <optgroup label="Looks like">{options(suggested)}</optgroup>
            <optgroup label="Every other section">{options(others)}</optgroup>
          </>
        ) : options(others)}
      </select>
    </div>
  );
}

/**
 * D755, D762: the PM's two answers on something the FSD says nothing about: a sentence in the FSD, at the end of the section
 * they pick, or out of the app. Each is a draft until saved, as every answer is.
 */
export function NotInFsdAnswers({ on, name, start = '', section: at = '', suggested = [], sections, onPlace, onRule, big = false }: {
  /** What the answer is for: `feature:<id>` or `flow:<id>`. */
  on: string; name: string; /** The sentence the field starts from. */ start?: string;
  /** The section its page is about: picked already. */ section?: string; suggested?: SectionChoice[]; sections: SectionChoice[]; onPlace: PlaceSentence; onRule: RuleOn; /** The box's own question, not one row of many. */ big?: boolean;
}) {
  const [open, setOpen] = useState(false);
  const [words, setWords] = useState(start);
  // Two sections fit equally: the PM picks, code never does.
  const [section, setSection] = useState(at || (suggested.length === 1 ? suggested[0].id : ''));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const id = `place-${on.replace(/[^0-9a-zA-Z]+/g, '-')}`;
  const run = async (what: () => Promise<unknown>) => {
    setBusy(true);
    setError(null);
    try {
      await what();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className="answer">
      <div className="answer-buttons" role="group" aria-label={`Your answer on ${name}`}>
        {big ? (
          <>
            <button type="button" className="button button-secondary" disabled={busy} aria-expanded={open} onClick={() => setOpen(!open)}>{gapAnswers.keep.label}</button>
            <button type="button" className="button button-secondary" disabled={busy} onClick={() => run(() => onRule(on, 'remove'))}>{gapAnswers.remove.label}</button>
          </>
        ) : (
          <>
            <GapAnswer answer="keep" disabled={busy} open={open} onClick={() => setOpen(!open)} />
            <GapAnswer answer="remove" disabled={busy} onClick={() => run(() => onRule(on, 'remove'))} />
          </>
        )}
      </div>
      {open && (
        <form className="answer-words" onSubmit={(e) => { e.preventDefault(); if (section && words.trim() && !busy) run(() => onPlace(on.replace(/^flow:/, ''), section, words.trim())); }}>
          <label htmlFor={`${id}-words`}>What should it do? One sentence. It goes into the FSD.</label>
          <textarea id={`${id}-words`} rows={2} value={words} autoFocus onChange={(e) => setWords(e.target.value)} />
          <SectionPick id={`${id}-section`} value={section} onPick={setSection} suggested={suggested} sections={sections} />
          <div className="answer-actions">
            <button type="submit" className="button button-primary" disabled={busy || !section || !words.trim()}>Record answer</button>
            <button type="button" className="link-button" disabled={busy} onClick={() => setOpen(false)}>Cancel</button>
          </div>
        </form>
      )}
      {busy && <p className="note" role="status">Recording your answer…</p>}
      {error && <p className="answer-error" role="alert">{error}</p>}
    </div>
  );
}
