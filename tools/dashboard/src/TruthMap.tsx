import { useState } from 'react';
import type React from 'react';

const smooth = () => (matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth');
import type { Control, Finding, Row, TruthMapData } from './types';
import { kindWords, statusWords } from './words';
import { Attention, ChevronRight } from './icons';

type Filter = 'all' | 'ruling' | 'words' | 'differs';
const filters: [Filter, string][] = [
  ['all', 'All'],
  ['ruling', 'Ruling needed'],
  ['words', 'Words needed'],
  ['differs', 'Differs or not in the app'],
];

function keep(row: Row, filter: Filter): boolean {
  if (filter === 'ruling') return row.needsRuling;
  if (filter === 'words') return row.needsWords;
  if (filter === 'differs') return row.differsOrMissing;
  return true;
}

const rowId = (key: string) => `row-${key}`;

/** The truth map, read only (D673, D674): where things stand, the one thing waiting, then one list per FSD chapter. */
export function TruthMap({ data }: { data: TruthMapData }) {
  const [filter, setFilter] = useState<Filter>('all');
  const [open, setOpen] = useState<Record<string, boolean>>({});
  const toggle = (key: string) => setOpen((o) => ({ ...o, [key]: !o[key] }));

  // "Open" on the notice opens the waiting row in place (glance, then open), or shows every waiting row when there are several.
  const openWaiting = () => {
    if (data.waiting.length !== 1) {
      setFilter('ruling');
      requestAnimationFrame(() => {
        const h = document.getElementById('sections-heading');
        h?.scrollIntoView({ block: 'start', behavior: smooth() });
        h?.focus({ preventScroll: true });
      });
      return;
    }
    const key = data.waiting[0].key;
    setFilter('all');
    setOpen((o) => ({ ...o, [key]: true }));
    requestAnimationFrame(() => {
      const el = document.getElementById(rowId(key));
      el?.scrollIntoView({ block: 'start', behavior: smooth() });
      el?.querySelector('button')?.focus({ preventScroll: true });
    });
  };

  const chapters = data.chapters
    .map((c) => ({ ...c, rows: c.rows.filter((r) => keep(r, filter)) }))
    .filter((c) => c.rows.length > 0);

  return (
    <div className="page">
      <header className="page-header">
        <h1>Truth map</h1>
        <p className="subtitle">
          {data.project}'s FSD compared with the app's code{data.commit ? <> at <code>{data.commit}</code></> : null}.{' '}
          {data.settled} of {data.sections} sections are settled.{' '}
          {data.codeChanged === false && "The app's code hasn't changed since, so every ruling still stands on the code it was made on. "}
          {data.codeChanged === true && <>The app's code has changed since, so some rulings may be out of date until <code>stangent fsd rulings-check</code> runs again. </>}
          Open a section to see what was found.
        </p>
      </header>

      {data.waiting.length > 0 && (
        <div className="notice">
          <Attention className="notice-icon" />
          <span className="notice-text">
            {data.waiting.length === 1 ? (
              <>
                <strong>Ruling needed in {[data.waiting[0].number, data.waiting[0].title].filter(Boolean).join(' ')}.</strong>{' '}
                {data.waiting[0].what}
              </>
            ) : (
              <strong>Rulings needed in {data.waiting.length} sections.</strong>
            )}
          </span>
          <button type="button" className="link-button" onClick={openWaiting}>
            Open
          </button>
        </div>
      )}

      <section className="sections" aria-labelledby="sections-heading">
        <div className="sections-head">
          <h2 id="sections-heading" tabIndex={-1}>Sections</h2>
          <div role="group" aria-label="Show" className="tabs">
            {filters.map(([f, label]) => (
              <button key={f} type="button" className="tab" aria-pressed={f === filter} onClick={() => setFilter(f)}>
                {label}
              </button>
            ))}
          </div>
        </div>

        <p className="visually-hidden" aria-live="polite">
          {filter === 'all' ? '' : `Showing ${chapters.reduce((n, c) => n + c.rows.length, 0)} sections: ${filters.find(([f]) => f === filter)![1]}.`}
        </p>
        {chapters.length === 0 ? (
          <p className="empty">No section matches this filter.</p>
        ) : (
          <div className="chapters">
            {chapters.map((c) => (
              <div key={`${c.number}-${c.title}`} className="list" role="group" aria-labelledby={`chapter-${c.number || 'extra'}`}>
                <h3 className="list-title" id={`chapter-${c.number || 'extra'}`}>
                  {c.number && <span className="num">{c.number}</span>}
                  <span>{c.title}</span>
                </h3>
                {c.rows.map((r) => (
                  <SectionRow key={r.key} row={r} open={!!open[r.key]} onToggle={() => toggle(r.key)} />
                ))}
              </div>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}

function SectionRow({ row, open, onToggle }: { row: Row; open: boolean; onToggle: () => void }) {
  const detail = `${rowId(row.key)}-detail`;
  return (
    <div className="row" id={rowId(row.key)}>
      <button type="button" className="row-head" aria-expanded={open} aria-controls={open ? detail : undefined} onClick={onToggle}>
        <ChevronRight className={open ? 'chevron open' : 'chevron'} />
        <span className="row-name">
          {row.number && !row.whole && <span className="num">{row.number}</span>}
          {row.whole ? 'The chapter as a whole' : row.title}
        </span>
        <span className={`tag tag-${row.sectionStatus}`}>{statusWords[row.sectionStatus]}</span>
      </button>
      {open && (
        <div className="row-detail" id={detail}>
          {row.findings.length === 0 ? (
            <p className="note">Stangent found no code to compare these sentences with.</p>
          ) : (
            <ul className="findings">
              {mergeFindings(row.findings).map((f, i) => (
                <FindingLine key={i} f={f} />
              ))}
            </ul>
          )}
        </div>
      )}
    </div>
  );
}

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
      out[out.length - 1] = { ...last, controls: [...last.controls, ...f.controls] };
    else out.push(f);
  }
  return out;
}

const day = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });

/** Who answered and when, and whether the answer is final (committed) or still a draft: "(Planter PM, 18 Nov 2026)". */
export function answeredWords(f: Pick<Finding, 'by' | 'on' | 'committed' | 'waiting'>): string {
  if (f.waiting && f.committed !== false) return '';
  const parts = [f.by, f.on ? day.format(new Date(`${f.on}T00:00:00Z`)) : null].filter(Boolean) as string[];
  if (f.committed === false) parts.push('not committed yet, a draft');
  return parts.length ? ` (${parts.join(', ')})` : '';
}

function controlName(c: Control) {
  const kind = c.kind;
  return c.label !== null ? (
    <>“<Inline text={c.label} />” {kind}</>
  ) : (
    <>{kind[0].toUpperCase() + kind.slice(1)} with no label (<code>{c.code}</code>)</>
  );
}

function ControlList({ controls }: { controls: Control[] }) {
  const screens = [...new Set(controls.map((c) => c.screen))];
  return (
    <>
      {screens.map((screen) => (
        <div key={screen} className="controls">
          <span className="finding-label">On <code>{screen}</code></span>
          <ul>
            {controls.filter((c) => c.screen === screen).map((c, i) => (
              <li key={i}>
                <span className="control-name">{controlName(c)}</span>
                {c.does && <>: <Inline text={c.does} /></>}
              </li>
            ))}
          </ul>
        </div>
      ))}
    </>
  );
}

function FindingLine({ f }: { f: Finding }) {
  return (
    <li className="finding">
      <span className={`tag tag-${f.kind}`}>{kindWords[f.kind]}</span>
      <div className="finding-text">
        {f.fsd && <span className="finding-fsd"><Inline text={f.fsd} /></span>}
        {f.app.map((a, i) => (
          <span key={i} className="finding-app">
            {f.fsd ? <span className="finding-label">In the app: </span> : null}
            <Inline text={a} />
          </span>
        ))}
        {f.controls.length > 0 && <ControlList controls={f.controls} />}
        {f.words && <span className="finding-app"><span className="finding-label">The new words: </span>“<Inline text={f.words} />”</span>}
        <span className={f.waiting ? 'finding-ruling waiting' : 'finding-ruling'}>
          {f.ruling}
          {answeredWords(f)}
        </span>
      </div>
    </li>
  );
}
