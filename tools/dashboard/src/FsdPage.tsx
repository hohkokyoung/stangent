import { Fragment, useEffect, useState, type ReactNode } from 'react';
import type { Reading, ReadingBlock } from './types';
import { getJson } from './api';
import { Inline } from './TruthMap';
import { dayOf } from './words';


/** The version line under the title: which commit, when and by whom the words were approved (D380), and when this copy was made. */
export function versionLine(r: Pick<Reading, 'commit' | 'date' | 'by' | 'made'>): string {
  const last = r.commit ? `Last changed on ${r.date ? dayOf(r.date) : ''} by ${r.by} (commit ${r.commit}).` : 'Not committed yet.';
  return `${last} Made on ${r.made ? dayOf(r.made) : ''}.`;
}

/** The last reading of each FSD this tab has shown (D748). */
const kept = new Map<string, Reading>();

/** D706: the FSD as last committed, laid out for reading: title, version, contents, each sentence on its own line.
 * "Save as PDF" is the browser's own print, with a print layout (styles.css, @media print): light on paper whatever the
 * screen's theme, and no browser title, address, date or page count in the corners (D746). */
export function FsdPage({ doc }: { doc: string }) {
  // D748: the copy read last time shows at once when the page opens again; the server is still asked each time (reading
  // the commit takes a moment), and the page changes only if the words did, after a Save.
  const [reading, setReading] = useState<Reading | null>(() => kept.get(doc) ?? null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    getJson<Reading>(`/api/fsd/${encodeURIComponent(doc)}`).then(
      (fresh) => {
        const last = kept.get(doc);
        if (last && JSON.stringify(last) === JSON.stringify(fresh)) return;
        kept.set(doc, fresh);
        setReading(fresh);
      },
      (e: Error) => { if (!kept.has(doc)) setError(e.message); },
    );
  }, [doc]);
  if (error)
    return (
      <div className="page">
        <header className="page-header"><h1>FSD</h1><p className="subtitle" role="alert">The FSD couldn't be read: {error}</p></header>
      </div>
    );
  if (!reading)
    return (
      <div className="page">
        <header className="page-header"><h1>FSD</h1><p className="subtitle" role="status">Reading the FSD…</p></header>
      </div>
    );
  return <FsdView reading={reading} />;
}

export function FsdView({ reading }: { reading: Reading }) {
  return (
    <article className="page fsd">
      <header className="page-header fsd-title">
        <h1>{reading.title}</h1>
        <p className="subtitle">{versionLine(reading)} Only saved words are shown.</p>
        <div className="fsd-actions">
          <button type="button" className="button button-secondary" onClick={() => window.print()}>Save as PDF</button>
          <span className="note">Opens the browser's print window: pick “Save as PDF” as the printer.</span>
        </div>
      </header>

      <nav className="fsd-contents" aria-labelledby="contents-heading">
        <h2 id="contents-heading">Contents</h2>
        <ol>
          {reading.contents.map((c) => (
            <li key={c.id} className={`fsd-contents-${Math.min(c.level, 3)}`}>
              <a href={`#${c.id}`}>{c.number && <span className="num">{c.number}</span>}{c.title}</a>
            </li>
          ))}
        </ol>
      </nav>

      {reading.front.length > 0 && <div className="fsd-front"><Blocks blocks={reading.front} intro /></div>}

      {reading.sections.map((s) => {
        const H = (`h${Math.min(6, s.level + 1)}`) as 'h2';
        return (
          <section key={s.id} id={s.id} className={`fsd-section fsd-level-${Math.min(s.level, 3)}`} aria-labelledby={`${s.id}-h`}>
            <H id={`${s.id}-h`}>{s.number && <span className="num">{s.number}</span>}{s.title}</H>
            <Blocks blocks={s.blocks} />
          </section>
        );
      })}
    </article>
  );
}

/** D803: the sentences that have a page of their own: their words, and the link to one (`show`: the part of it to show). */
export interface Opens { texts: string[]; link: (words: string, show?: string) => ReactNode }

/** A text with each sentence that has a page as its link, and the rest as it stands: a list's item can hold several. */
function Linked({ text, opens }: { text: string; opens?: Opens }) {
  const out: ReactNode[] = [];
  let rest = opens ? text.replace(/\s+/g, ' ').trim() : text;
  while (rest) {
    const at = (opens?.texts ?? []).map((t) => ({ t, i: rest.indexOf(t) })).filter((x) => x.i >= 0).sort((a, b) => a.i - b.i || b.t.length - a.t.length)[0];
    if (!at) { out.push(<Inline text={rest} />); break; }
    if (at.i > 0) out.push(<Inline text={rest.slice(0, at.i)} />);
    out.push(opens!.link(at.t));
    rest = rest.slice(at.i + at.t.length);
  }
  return <>{out.map((x, i) => <Fragment key={i}>{x}</Fragment>)}</>;
}

/** A section's sentences are its requirements, one bullet each; the introduction before the first heading stays paragraphs.
 * `opens` (D803): each sentence a link to its own page; the FSD page has none. */
export function Blocks({ blocks, intro = false, opens }: { blocks: ReadingBlock[]; intro?: boolean; opens?: Opens }) {
  return (
    <>
      {blocks.map((b, i) => {
        if (b.kind === 'sentences' && intro) return <div key={i} className="fsd-para">{b.sentences.map((s, j) => <p key={j}><Inline text={s} /></p>)}</div>;
        if (b.kind === 'sentences') return <ul key={i} className="fsd-list fsd-reqs">{b.sentences.map((s, j) => <li key={j}><Linked text={s} opens={opens} /></li>)}</ul>;
        if (b.kind === 'list') {
          const L = b.ordered ? 'ol' : 'ul';
          return <L key={i} className="fsd-list">{b.items.map((it, j) => <li key={j}><Linked text={it} opens={opens} /></li>)}</L>;
        }
        if (b.kind === 'table')
          return (
            <div key={i} className="fsd-table-wrap">
              <table className="fsd-table">
                <thead><tr>{b.rows[0]?.map((c, j) => <th key={j}>{c}</th>)}</tr></thead>
                {/* A row is one sentence: its first cell with words opens it. */}
                <tbody>{b.rows.slice(1).map((r, j) => {
                  const words = r.filter((x) => x).join(' | '), first = opens?.texts.includes(words) ? r.findIndex((x) => x) : -1;
                  return <tr key={j}>{r.map((c, k) => <td key={k}>{k === first ? opens!.link(words, c) : c}</td>)}</tr>;
                })}</tbody>
              </table>
            </div>
          );
        return <p key={i} className="fsd-picture">Picture: {b.caption}</p>;
      })}
    </>
  );
}
