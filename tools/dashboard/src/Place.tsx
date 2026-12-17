import { useState } from 'react';
import { AddToPage, Bin } from './icons';
import { Select } from './Select';

/** A section of the FSD as the form lists it. */
export type SectionChoice = { id: string; label: string };
/** Puts the PM's sentence at the end of a section (POST /api/place): about a behaviour, by its id, or a whole feature,
 * `feature:<id>` (D762). When the section says it already (D759) nothing is added and it is linked to that sentence: what to tell
 * the PM comes back. */
export type PlaceSentence = (on: string, section: string, words: string) => Promise<string | void>;
/** D762: the PM's other answer, or taking one back, on a whole feature (`feature:<id>`) or one behaviour (`flow:<id>`) the review never listed. */
export type RuleOn = (on: string, answer: 'remove' | 'clear') => Promise<void>;

/** D769: the two answers on what the FSD doesn't mention, as a row of the list shows them: an icon each, and nothing above them
 * (D777). What an icon means shows on it to a pointer and the keyboard, and is its name for a screen reader. */
export const gapAnswers = { keep: { label: 'Add it to the FSD', Icon: AddToPage }, remove: { label: 'Take it out of the app', Icon: Bin } };

export function GapAnswer({ answer, disabled, open, onClick }: { answer: keyof typeof gapAnswers; disabled: boolean; /** Its sentence field is open; none when it has no field. */ open?: boolean; onClick: () => void }) {
  const { label, Icon } = gapAnswers[answer];
  return <button type="button" className="icon-button" aria-label={label} data-says={label} aria-expanded={open} disabled={disabled} onClick={onClick}><Icon /></button>;
}

/** Where a sentence goes: the same choice on every row (D767). */
export function SectionPick({ id, value, onPick, suggested = [], sections }: { id: string; value: string; onPick: (section: string) => void; suggested?: SectionChoice[]; sections: SectionChoice[] }) {
  const choices = (list: SectionChoice[], group?: string) => list.map((s) => ({ value: s.id, label: s.label, group }));
  const others = sections.filter((s) => !suggested.some((x) => x.id === s.id));
  return (
    <div className="place">
      <label htmlFor={id}>At the end of</label>
      <Select id={id} value={value} onPick={onPick} choices={[{ value: '', label: 'Pick a section' },
        ...(suggested.length > 0 ? [...choices(suggested, 'Looks like'), ...choices(others, 'Every other section')] : choices(others))]} />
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
      {busy && <p className="note" role="status">Recording…</p>}
      {error && <p className="answer-error" role="alert">{error}</p>}
    </div>
  );
}
