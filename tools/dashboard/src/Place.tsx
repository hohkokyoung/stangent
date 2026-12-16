import { useState } from 'react';
import type { Behaviour } from './types';

/** A section of the FSD as the form lists it. */
export type SectionChoice = { id: string; label: string };
/** Puts the PM's sentence about a behaviour at the end of a section (POST /api/place). When the section says it already (D759)
 * nothing is added and the behaviour is linked to that sentence: what to tell the PM comes back. */
export type PlaceSentence = (flow: string, section: string, words: string) => Promise<string | void>;

/**
 * D755: a behaviour no sentence of the FSD mentions gets one here: the sentence in the PM's words, at the end of the section
 * they pick. Code's suggestion is picked already and any other can be chosen, so "belongs elsewhere" is the same list. It is
 * a draft until saved, as every answer is.
 */
export function PlaceBehaviour({ b, suggested, sections, onPlace }: {
  b: Behaviour; suggested: SectionChoice[]; sections: SectionChoice[]; onPlace: PlaceSentence;
}) {
  const [open, setOpen] = useState(false);
  const [words, setWords] = useState('');
  // Two sections fit equally: the PM picks, code never does.
  const [section, setSection] = useState(suggested.length === 1 ? suggested[0].id : '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  if (!b.id) return null;
  const id = `place-${b.id}`;
  const name = b.shortName || b.name;
  const others = sections.filter((s) => !suggested.some((x) => x.id === s.id));
  const send = async () => {
    setBusy(true);
    setError(null);
    try {
      await onPlace(b.id!, section, words.trim());
    } catch (e) {
      setError((e as Error).message);
      setBusy(false);
    }
  };
  if (!open)
    return (
      <div className="place-line">
        <button type="button" className="link-button" aria-label={`Add “${name}” to the FSD`} onClick={() => { setOpen(true); if (!b.codeName) setWords(b.name); }}>
          Add it to the FSD
        </button>
        {b.fitWhy && <span className="note">{b.fitWhy}</span>}
      </div>
    );
  return (
    <form className="answer-words place-line open" onSubmit={(e) => { e.preventDefault(); if (section && words.trim() && !busy) send(); }}>
      <label htmlFor={`${id}-words`}>The FSD’s sentence about it</label>
      <textarea id={`${id}-words`} rows={2} value={words} autoFocus onChange={(e) => setWords(e.target.value)} />
      <div className="place">
        <label htmlFor={`${id}-section`}>At the end of</label>
        <select id={`${id}-section`} value={section} onChange={(e) => setSection(e.target.value)}>
          <option value="">Pick a section</option>
          {suggested.length > 0 ? (
            <>
              <optgroup label="Looks like">{suggested.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}</optgroup>
              <optgroup label="Every other section">{others.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}</optgroup>
            </>
          ) : others.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}
        </select>
      </div>
      <div className="answer-actions">
        <button type="submit" className="button button-primary" disabled={busy || !section || !words.trim()}>Add to this section</button>
        <button type="button" className="link-button" disabled={busy} onClick={() => setOpen(false)}>Cancel</button>
      </div>
      {busy && <p className="note" role="status">Adding the sentence…</p>}
      {error && <p className="answer-error" role="alert">{error}</p>}
    </form>
  );
}
