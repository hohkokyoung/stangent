import { createContext, useContext, useState } from 'react';
import type React from 'react';

const smooth = () => (matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth');
import type { Control, Finding, Row, TruthMapData } from './types';
import { kindWords, statusWords } from './words';
import { Attention, ChevronRight } from './icons';

export type Filter = 'all' | 'ruling' | 'words' | 'differs';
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

/** D693: the document's id, for the line that says how to rule. */
const DocId = createContext('');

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
    // D694: under "Ruling needed", so the opened row shows the waiting finding (the rest one click away, "Show the other …"),
    // scrolled to its chapter's list, so the chapter's heading stays in sight above it.
    const key = data.waiting[0].key;
    setFilter('ruling');
    setOpen((o) => ({ ...o, [key]: true }));
    requestAnimationFrame(() => {
      const el = document.getElementById(rowId(key));
      (el?.closest('.list') ?? el)?.scrollIntoView({ block: 'start', behavior: smooth() });
      el?.querySelector('button')?.focus({ preventScroll: true });
    });
  };

  const chapters = data.chapters
    .map((c) => ({ ...c, rows: c.rows.filter((r) => keep(r, filter)) }))
    .filter((c) => c.rows.length > 0);

  return (
    <DocId.Provider value={data.doc}>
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
            {chapters.map((c, ci) => (
              // Unnumbered chapters ("Not in any section", "Not in scope") each get their own id, so each list is named by its own heading.
              <div key={`${c.number}-${c.title}`} className="list" role="group" aria-labelledby={`chapter-${c.number || `extra-${ci}`}`}>
                <h3 className="list-title" id={`chapter-${c.number || `extra-${ci}`}`}>
                  {c.number && <span className="num">{c.number}</span>}
                  <span>{c.title}</span>
                </h3>
                {byGroup(c.rows).map((g) =>
                  g.group === undefined ? (
                    g.rows.map((r) => <SectionRow key={r.key} row={r} filter={filter} open={!!open[r.key]} onToggle={() => toggle(r.key)} />)
                  ) : (
                    <div key={g.group} className="list-group" role="group" aria-labelledby={groupId(g.group)}>
                      <h4 className="list-group-title" id={groupId(g.group)}>{g.group}</h4>
                      {g.rows.map((r) => (
                        <SectionRow key={r.key} row={r} filter={filter} open={!!open[r.key]} onToggle={() => toggle(r.key)} />
                      ))}
                    </div>
                  ),
                )}
              </div>
            ))}
          </div>
        )}
      </section>
    </div>
    </DocId.Provider>
  );
}

/** D679: rows side by side under the same menu heading, in the server's order; rows with no heading stay as they are. */
function byGroup(rows: Row[]): { group: string | undefined; rows: Row[] }[] {
  const out: { group: string | undefined; rows: Row[] }[] = [];
  for (const r of rows) {
    const last = out[out.length - 1];
    if (last && last.group === r.group) last.rows.push(r);
    else out.push({ group: r.group, rows: [r] });
  }
  return out;
}

const groupId = (group: string) => `group-${group.toLowerCase().replace(/[^a-z0-9]+/g, '-')}`;

/** D680: a finding that answers the filter: waiting for a ruling, owing words, or differing / not in the app. */
export function matches(f: Finding, filter: Filter): boolean {
  if (filter === 'ruling') return f.waiting;
  if (filter === 'words') return f.needsWords;
  if (filter === 'differs') return f.kind === 'differs' || f.kind === 'not-in-app';
  return true;
}

function SectionRow({ row, filter, open, onToggle }: { row: Row; filter: Filter; open: boolean; onToggle: () => void }) {
  const detail = `${rowId(row.key)}-detail`;
  // D680: under a filter, an opened row shows the findings that answer it; the rest are one click away, never gone.
  const [allFor, setAllFor] = useState<Filter | null>(null);
  const all = allFor === filter;
  const shown = all ? row.findings : row.findings.filter((f) => matches(f, filter));
  const rest = row.findings.length - shown.length;
  return (
    <div className="row" id={rowId(row.key)}>
      <button type="button" className="row-head" aria-expanded={open} aria-controls={open ? detail : undefined} onClick={onToggle}>
        <ChevronRight className={open ? 'chevron open' : 'chevron'} />
        <span className="row-main">
          <span className="row-name">
            {row.number && !row.whole && <span className="num">{row.number}</span>}
            {row.whole ? 'The chapter as a whole' : row.title}
          </span>
          <span className="row-why">{row.why}</span>
        </span>
        <span className={`tag tag-${row.sectionStatus}`}>{statusWords[row.sectionStatus]}</span>
      </button>
      {open && (
        <div className="row-detail" id={detail}>
          {row.findings.length === 0 ? (
            <p className="note">Stangent found no code to compare these sentences with.</p>
          ) : (
            <>
              <ol className="findings">
                {mergeFindings(shown).map((f, i) => (
                  <FindingLine key={i} f={f} n={i + 1} />
                ))}
              </ol>
              {rest > 0 && (
                <button type="button" className="link-button show-rest" onClick={() => setAllFor(filter)}>
                  Show the other {rest === 1 ? 'finding' : `${rest} findings`} in this section
                </button>
              )}
            </>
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

/**
 * D680: the ruling as one plain sentence, first in the finding: who, when, then what they decided, the decision in bold.
 * "Planter PM ruled on 18 Nov 2026: **the app is right**." A finding nobody has answered keeps its status words
 * ("Waiting for a ruling"); one with no person behind it keeps the old form.
 */
export function rulingSentence(f: Pick<Finding, 'ruling' | 'by' | 'on' | 'committed' | 'waiting'>): { lead: string; decision: string; tail: string } {
  const when = f.on ? ` on ${day.format(new Date(`${f.on}T00:00:00Z`))}` : '';
  const draft = f.committed === false ? ' Not committed yet, so still a draft.' : '';
  if (f.by && !f.waiting) {
    if (f.ruling.startsWith('Ruled: ')) return { lead: `${f.by} ruled${when}: `, decision: f.ruling.slice('Ruled: '.length), tail: '.' + draft };
    if (f.ruling === 'Confirmed') return { lead: `${f.by} `, decision: 'confirmed it', tail: `${when}.${draft}` };
    if (f.ruling === 'Written into the FSD') return { lead: `${f.by} `, decision: 'wrote it into the FSD', tail: `${when}.${draft}` };
  }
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

/**
 * D693: how to give a waiting ruling, since this page is read only (D674): the two answers the PM says to Claude, each with
 * what follows, the FSD's side first as in the box above it (DESIGN.md rule 8). The words are those `/stangent:rule`
 * reads (D371). Null when the finding has no question number.
 */
export function howToRule(f: Pick<Finding, 'kind' | 'standing' | 'waiting' | 'question'>): { say: string; then: string }[] | null {
  if (!f.waiting || f.question == null) return null;
  const n = f.question;
  if (f.standing === 'not-found') return [
    { say: `${n} drop`, then: 'to take it off the list' },
    { say: `${n} and your answer`, then: 'if it still stands' },
  ];
  if (f.standing === 'unconfirmed' || f.kind === 'agreed' || f.kind === 'not-a-match') return [
    { say: `${n} yes`, then: 'if the app does what the FSD says' },
    { say: `${n} no`, then: "if it doesn't" },
  ];
  if (f.kind === 'not-in-fsd') return [
    { say: `${n} keep it, and what it should do`, then: 'to add it to the FSD' },
    { say: `${n} remove it`, then: "if the app shouldn't do it" },
  ];
  return [
    { say: `${n} the FSD is right`, then: 'to change the app' },
    { say: `${n} the app is right`, then: 'to change the FSD' },
  ];
}

function HowToRule({ f, doc }: { f: Finding; doc: string }) {
  const answers = howToRule(f);
  if (!answers) return null;
  return (
    <span className="how-to-rule">
      To rule, run <code>/stangent:rule {doc}</code> in Claude Code and say{' '}
      {answers.map((a, i) => (
        <span key={i}>
          {i > 0 && ', or '}“{a.say}” {a.then}
        </span>
      ))}
      .
    </span>
  );
}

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

/** D681: the kind in plain words, beside its tag in the box's header. */
const kindSays: Record<Finding['kind'], string> = {
  differs: 'The FSD and the app say different things.',
  'not-in-app': "The FSD says it; the app doesn't do it.",
  'not-in-fsd': "The app does it; the FSD doesn't say it.",
  'not-a-match': 'Ruled not a real match.',
  agreed: 'The FSD and the app agree.',
};

/** D681: what a side says when it has nothing of its own. */
const fsdNone = 'Says nothing about this.';
const appNone = (f: Finding) => (f.kind === 'agreed' ? 'Does what the FSD says.' : 'No note from the review.');

/** D681: one finding, one closed box: its kind as the box's header, the FSD and the app side by side, the ruling at the bottom. */
function FindingLine({ f, n }: { f: Finding; n: number }) {
  const doc = useContext(DocId);
  const appEmpty = f.app.length === 0 && f.controls.length === 0;
  // D681: numbered in the margin, under the row's chevron, so the findings read as a list (owner: "1 2 3 4").
  return (
    <li className="finding-item">
      <span className="finding-n" aria-hidden="true">{n}</span>
      <div className="finding">
        <div className="finding-head">
          <span className={`tag tag-${f.kind}`}>{kindWords[f.kind]}</span>
          <span className="finding-kind-says">{kindSays[f.kind]}</span>
        </div>
        <div className="compare">
          <div className="side side-fsd">
            <span className="side-label">The FSD says</span>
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
        </div>
        <div className={f.waiting ? 'ruling-strip waiting' : 'ruling-strip'}>
          <RulingLine f={f} />
          <HowToRule f={f} doc={doc} />
          {f.words && <span className="ruling-words"><span className="finding-label">The new words: </span>“<Inline text={f.words} />”</span>}
        </div>
      </div>
    </li>
  );
}
