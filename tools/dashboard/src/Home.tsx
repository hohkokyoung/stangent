import { useEffect, useState } from 'react';
import type { Changes, Docs, Finding, TruthMapData } from './types';
import { getJson } from './api';
import { rulingSentence } from './TruthMap';
import { statusWords } from './words';

/** One FSD's truth map and saving state, as Home reads them. */
interface DocState {
  id: string;
  title: string;
  map: TruthMapData | null;
  changes: Changes | null;
  error: string | null;
}

/** An item that waits on someone, one line each: what, where, and where "Open" goes. */
export interface OpenItem {
  tag: 'ruling-needed' | 'words-needed' | 'unsaved';
  text: string;
  href: string;
}

const tagWords: Record<OpenItem['tag'], string> = {
  'ruling-needed': statusWords['ruling-needed'],
  'words-needed': statusWords['words-needed'],
  unsaved: 'Not saved',
};

/** The items Home lists for one FSD (D705): each section waiting for a ruling, the sections owing words, answers not saved. */
export function openItems(map: TruthMapData, changes: Changes | null): OpenItem[] {
  const doc = encodeURIComponent(map.doc);
  const items: OpenItem[] = map.waiting.map((w) => ({
    tag: 'ruling-needed',
    text: `${[w.number, w.title].filter(Boolean).join(' ')}: ${w.what}`,
    href: `/truth-map?doc=${doc}&filter=ruling&open=${encodeURIComponent(w.key)}`,
  }));
  const words = map.chapters.flatMap((c) => c.rows).filter((r) => r.needsWords && !r.needsRuling);
  if (words.length > 0)
    items.push({
      tag: 'words-needed',
      text: words.length === 1
        ? `${[words[0].number, words[0].title].filter(Boolean).join(' ')}: a kept finding still needs the PM's words of what it should do.`
        : `${words.length} sections have kept findings that still need the PM's words of what they should do.`,
      href: `/truth-map?doc=${doc}&filter=words${words.length === 1 ? `&open=${encodeURIComponent(words[0].key)}` : ''}`,
    });
  const unsaved = changes?.unsavedAnswers ?? 0;
  if (unsaved > 0 || (changes?.files.length ?? 0) > 0)
    items.push({
      tag: 'unsaved',
      text: unsaved === 0 ? "The FSD's changes are written but not saved yet." : unsaved === 1 ? 'Your answer is written but not saved yet.' : `${unsaved} answers are written but not saved yet.`,
      href: `/save?doc=${doc}`,
    });
  return items;
}

/** The latest answers people gave, newest first: who, when, what, and in which section. */
export function latestAnswers(map: TruthMapData, count = 5): { f: Finding; where: string }[] {
  const all = map.chapters.flatMap((c) =>
    c.rows.flatMap((r) => r.findings.filter((f) => f.by && f.on && !f.waiting).map((f) => ({
      f,
      where: r.whole ? [c.number, c.title].filter(Boolean).join(' ') : [r.number, r.title].filter(Boolean).join(' '),
    }))));
  return all.sort((a, b) => (b.f.on ?? '').localeCompare(a.f.on ?? '')).slice(0, count);
}

/** Home (D705): what waits on the PM across the project's FSDs, then the latest answers. Nothing here writes. */
export function Home({ docs }: { docs: Docs }) {
  const [states, setStates] = useState<DocState[] | null>(null);
  useEffect(() => {
    Promise.all(docs.docs.map(async (d): Promise<DocState> => {
      try {
        const [map, changes] = await Promise.all([
          getJson<TruthMapData>(`/api/truth-map/${encodeURIComponent(d.id)}`),
          getJson<Changes>(`/api/changes/${encodeURIComponent(d.id)}`).catch(() => null),
        ]);
        return { id: d.id, title: d.title, map, changes, error: null };
      } catch (e) {
        return { id: d.id, title: d.title, map: null, changes: null, error: (e as Error).message };
      }
    })).then(setStates);
  }, [docs]);
  return <HomeView project={docs.project} states={docs.docs.length === 0 ? [] : states} />;
}

/** Home as drawn, from data already read (tested on its own). */
export function HomeView({ project, states }: { project: string; states: DocState[] | null }) {
  if (states === null)
    return (
      <div className="page">
        <header className="page-header"><h1>Home</h1><p className="subtitle" role="status">Reading the project…</p></header>
      </div>
    );
  if (states.length === 0)
    return (
      <div className="page">
        <header className="page-header">
          <h1>Home</h1>
          <p className="subtitle">{project} has no FSD with a truth map yet. It's written by <code>stangent fsd rulings-check</code> after the FSD is reviewed.</p>
        </header>
      </div>
    );
  const ready = states.filter((s) => s.map);
  const items = ready.flatMap((s) => openItems(s.map!, s.changes).map((i) => ({ ...i, doc: s.title })));
  const latest = ready.flatMap((s) => latestAnswers(s.map!).map((a) => ({ ...a, doc: s.title })))
    .sort((a, b) => (b.f.on ?? '').localeCompare(a.f.on ?? '')).slice(0, 5);
  const several = states.length > 1;
  return (
    <div className="page">
      <header className="page-header">
        <h1>Home</h1>
        <p className="subtitle">
          {ready.map((s) => (
            <span key={s.id}>
              {several ? `${s.title}: ` : `${project}'s FSD: `}
              {s.map!.settled} of {s.map!.sections} sections are settled
              {s.map!.codeChanged === true ? ", and the app's code has changed since it was compared" : ''}.{' '}
            </span>
          ))}
          {items.length === 0 ? 'Nothing waits on you.' : null}
        </p>
      </header>

      {states.filter((s) => s.error).map((s) => (
        <p key={s.id} className="subtitle" role="alert">{s.title} couldn't be read: {s.error}</p>
      ))}

      {items.length > 0 && (
        <section className="sections" aria-labelledby="open-heading">
          <h2 id="open-heading">Waiting on you</h2>
          <div className="list">
            {items.map((i) => (
              <div key={i.href + i.text} className="home-row">
                <span className="row-main">
                  <span className="home-text">{i.text}</span>
                  {several && <span className="row-why">{i.doc}</span>}
                </span>
                <span className={`tag tag-${i.tag}`}>{tagWords[i.tag]}</span>
                <a className="home-open" href={i.href} aria-label={`Open: ${i.text}`}>Open</a>
              </div>
            ))}
          </div>
        </section>
      )}

      {latest.length > 0 && (
        <section className="sections" aria-labelledby="latest-heading">
          <h2 id="latest-heading">Latest answers</h2>
          <div className="list">
            {latest.map((a, i) => {
              const s = rulingSentence(a.f);
              return (
                <div key={i} className="home-row">
                  <span className="row-main">
                    <span className="home-text">{s.lead}<strong>{s.decision}</strong>{s.tail}</span>
                    <span className="row-why">{several ? `${a.doc}, ` : ''}{a.where}</span>
                  </span>
                </div>
              );
            })}
          </div>
        </section>
      )}
    </div>
  );
}
