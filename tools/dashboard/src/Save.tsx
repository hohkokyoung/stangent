import { useCallback, useEffect, useState } from 'react';
import type { Changes, Finding, LinkedTicket, Review, Saved, TruthMapData } from './types';
import { ApiError, postJson } from './api';
import { listItems } from './MainPage';
import { Status } from './Status';
import { Inline, PostRuling, rulingSentence, rulingsToPost, type TicketActions } from './TruthMap';
import { dayOf, noGitName } from './words';

/** The answers not saved yet, with the section each is in. */
export function unsavedAnswers(map: TruthMapData): { f: Finding; where: string }[] {
  return map.chapters.flatMap((c) =>
    c.rows.flatMap((r) => r.findings.filter((f) => f.committed === false).map((f) => ({
      f,
      where: r.whole ? [c.number, c.title].filter(Boolean).join(' ') : [r.number, r.title].filter(Boolean).join(' '),
    }))));
}

/** Whose ruling a sentence comes from, in words: "From Planter PM's ruling on 18 Nov 2026" or "From your answer, not saved yet". */
export function fromWords(f: { by: string | null; on: string | null; drafted?: boolean }): string {
  const ruling = f.by ? `${f.by}'s ruling${f.on ? ` on ${dayOf(f.on)}` : ''}` : 'your answer, not saved yet';
  return f.drafted ? `Drafted by AI from ${ruling}` : `From ${ruling}`;
}

const changeWords: Record<keyof Review['changes'], string> = {
  added: 'New section', removed: 'Removed', renamed: 'Renamed', moved: 'Moved', changed: 'Words changed',
};

/** A spending limit the PM typed: a dollar figure above 0, else null. */
export function limitOf(text: string): number | null {
  const t = text.trim().replace(/^\$/, '');
  if (!/^\d+(\.\d+)?$/.test(t)) return null;
  const n = Number(t);
  return n > 0 && n <= 100 ? n : null;
}

/**
 * Save answers (D705, D781): the answers not saved yet, exactly what the commit approves (D380; the PM's own words go in with Save,
 * D760), then Save: one commit under the PM's git name, never pushed. Under it, what isn't needed to save: sentences with no section
 * yet, picked on the truth map, and "the app is right" drafted by AI under a limit the PM types.
 */
export function SavePage({ doc, map, changes, reload, tickets = [] }: {
  doc: string; map: TruthMapData; changes: Changes | null; reload: () => Promise<void>; tickets?: LinkedTicket[];
}) {
  const url = (what: string) => `/api/${what}/${encodeURIComponent(doc)}`;
  const [review, setReview] = useState<Review | null>(null);
  const [error, setError] = useState<{ message: string; details: string[] } | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [saved, setSaved] = useState<Saved | null>(null);
  const draft = changes?.draft ?? null;
  const drafting = draft?.state === 'running';

  const run = useCallback(async (what: string, step: () => Promise<unknown>) => {
    setBusy(what);
    setError(null);
    try {
      await step();
    } catch (e) {
      setError({ message: (e as Error).message, details: e instanceof ApiError ? e.details : [] });
    } finally {
      setBusy(null);
    }
  }, []);

  const check = useCallback(() => run('check', async () => setReview(await postJson<Review>(url('review')))), [run, doc]);

  // What saving approves, read again whenever the words or answers change; never while the AI drafts (it writes the chapters).
  const changeKey = `${map.mapId}|${changes?.files.join(',')}|${draft?.state}`;
  useEffect(() => { if (!drafting && !saved) check(); }, [changeKey]);

  // While the AI drafts, look every few seconds; the page is read again when it ends.
  useEffect(() => {
    if (!drafting) return;
    const t = setInterval(() => { reload(); }, 3000);
    return () => clearInterval(t);
  }, [drafting, reload]);

  if (saved?.saved)
    return (
      <div className="page">
        <header className="page-header">
          <h1>Save answers</h1>
          <p className="subtitle" role="status">
            Saved as {saved.by} on branch <code>{saved.branch}</code> (commit <code>{saved.commit}</code>). Nothing was pushed: share it the way your
            team shares code.
          </p>
        </header>
        <PostAfterSave doc={doc} map={map} tickets={tickets} reload={reload} />
        <p><a className="inline-link" href={`/truth-map?doc=${encodeURIComponent(doc)}`}>Open the truth map</a></p>
      </div>
    );

  const answers = unsavedAnswers(map);
  const words = changes?.words;
  const nothingToSave = answers.length === 0 && (changes?.files.length ?? 0) === 0 && !review?.sentences.length;
  const canSave = !!review?.ok && !!changes?.user && !nothingToSave && !busy && !drafting;
  return (
    <div className="page">
      <header className="page-header">
        <h1>Save answers</h1>
        <p className="subtitle">
          {changes?.user
            ? <>Saving makes one commit as {changes.user} on branch <code>{changes.branch}</code>, on this computer. Nothing is pushed.</>
            : <>{noGitName.says} Run <code>{noGitName.command}</code>, then reload.</>}
        </p>
      </header>

      {error && (
        <div className="save-error" role="alert">
          <strong>{error.message}</strong>
          {error.details.length > 0 && <ul>{error.details.map((d, i) => <li key={i}>{d}</li>)}</ul>}
        </div>
      )}

      <section className="sections" aria-labelledby="answers-heading">
        <h2 id="answers-heading">Your answers</h2>
        {answers.length === 0 ? (
          <p className="empty">No answers wait to be saved.</p>
        ) : (
          <div className="list">
            {answers.map((a, i) => {
              const s = rulingSentence({ ...a.f, committed: null });
              return (
                <div key={i} className="home-row">
                  <span className="row-main">
                    <span className="home-text">{a.where}</span>
                    <span className="row-why">{s.lead}<strong>{s.decision}</strong>{s.tail}{a.f.words ? <> “<Inline text={a.f.words} />”</> : null}
                      {a.f.takeOut && ' Its sentence goes out of the FSD.'}{a.f.oldWords === 'owed' && ' The FSD keeps the old words for now.'}</span>
                  </span>
                </div>
              );
            })}
          </div>
        )}
        {answers.length > 0 && <p className="note">To change one, open it on the <a href={`/truth-map?doc=${encodeURIComponent(doc)}`}>truth map</a> and change or undo it there.</p>}
      </section>

      <section className="sections" aria-labelledby="approve-heading">
        <h2 id="approve-heading">What saving approves</h2>
        {!!words?.own && <p className="note">{ownSays(words.own, words.ownFrom?.filter((o) => o.adds).length ?? 0)}</p>}
        {drafting ? (
          <p className="empty">Shown once the AI has finished drafting.</p>
        ) : !review ? (
          <div className="save-actions">
            <p className="empty" role="status">{busy === 'check' ? 'Checking the FSD…' : 'Not checked yet.'}</p>
            {busy !== 'check' && <button type="button" className="button button-secondary" onClick={check}>Check again</button>}
          </div>
        ) : (
          <ReviewList review={review} />
        )}
      </section>

      <div className="save-actions">
        <button type="button" className="button button-primary" disabled={!canSave}
          onClick={() => run('save', async () => { const s = await postJson<Saved>(url('save'), { mapId: map.mapId }); setSaved(s); await reload(); if (!s.saved) setError({ message: s.summary, details: [] }); })}>
          {busy === 'save' ? 'Saving…' : 'Save'}
        </button>
        <span className="note">
          {nothingToSave ? 'Nothing to save.' : review && !review.ok ? 'Put right what the check found first.' : 'Saving approves the answers and the words above.'}
        </span>
      </div>

      {words && (words.toPlace.length > 0 || words.toDraft > 0 || draft) && (
        <section className="sections" aria-labelledby="later-heading">
          <h2 id="later-heading">Not needed to save</h2>
          <div className="list">
            {words.toPlace.length > 0 && <NoSectionYet doc={doc} map={map} words={words} />}
            {(words.toDraft > 0 || draft) && (
              <DraftStep count={words.toDraft} draft={draft} guide={words.draftGuide ?? null} aiScripts={changes!.aiScripts} disabled={!!busy || drafting}
                start={(limit) => run('draft', async () => { await postJson(url('draft'), { maxCost: limit }); await reload(); })} />
            )}
          </div>
        </section>
      )}
    </div>
  );
}

/** What the save writes: sentences changed, and (D764) new ones added to the section they were answered on. */
export function ownSays(own: number, adds: number): string {
  const said = (n: number, one: string, many: string) => (n === 0 ? '' : n === 1 ? `1 ruling ${one}` : `${n} rulings ${many}`);
  return `${[said(own - adds, 'changes a sentence', 'change a sentence each'), said(adds, 'adds a sentence', 'add a sentence each')].filter(Boolean).join(' and ')} when you save.`;
}

/** D781: sentences with no section yet are on the truth map, where the section is picked; here only that Save leaves them out. */
function NoSectionYet({ doc, map, words }: { doc: string; map: TruthMapData; words: Changes['words'] }) {
  const items = listItems(map, null);
  const one = words.toPlace.length === 1;
  return (
    <div className="save-step">
      <p>{one ? '1 sentence you wrote has' : `${words.toPlace.length} sentences you wrote have`} no section yet, so Save leaves {one ? 'it' : 'them'} out:</p>
      <ul className="from-list">
        {words.toPlace.map((p, n) => {
          const at = p.question == null ? undefined : items.find((i) => i.rows.some((r) => r.findings.some((f) => f.question === p.question)));
          return (
            <li key={p.question ?? n}>
              “<Inline text={p.words ?? p.title} />”{' '}
              {at && <a href={`/truth-map?doc=${encodeURIComponent(doc)}&section=${encodeURIComponent(at.key)}&tab=rulings`}>Pick its section, under “{at.label}”</a>}
            </li>
          );
        })}
      </ul>
    </div>
  );
}

const dollars = (n: number) => `$${Number.isInteger(n) ? n : n.toFixed(2)}`;

/** D781: what limit to set, what that goes by, and what a limit does; the PM still picks it (rule 9). */
export function guideSays(guide: NonNullable<Changes['words']['draftGuide']>, count: number): string {
  const { lastRun: last } = guide;
  return `${dollars(guide.suggestedUsd)} should be enough for ${count === 1 ? 'it' : `all ${count}`}${last
    ? `: last time, ${last.sentences === 1 ? '1 sentence' : `${last.sentences} sentences`} cost ${dollars(last.costUsd)}.`
    : `, at about ${dollars(guide.eachUsd)} a sentence. That is what similar AI steps cost: none has drafted for this FSD yet.`} You pay only for what it uses. Don't go much lower: it stops at the limit, maybe before anything is written, and you still pay for what it used.`;
}

function DraftStep({ count, draft, guide, aiScripts, disabled, start }: {
  count: number;
  draft: Changes['draft'];
  guide: Changes['words']['draftGuide'] | null;
  aiScripts: boolean;
  disabled: boolean;
  start: (limit: number) => void;
}) {
  const [text, setText] = useState('');
  const limit = limitOf(text);
  return (
    <div className="save-step">
      {count > 0 && (
        <p>
          {count === 1 ? '1 ruling says' : `${count} rulings say`} the app is right, and the FSD still has the old words. Write the new sentence
          yourself on the truth map, or have an AI draft {count === 1 ? 'it' : 'them'}; Stangent checks each draft against the code. The AI costs money,
          so it runs only under a limit you set.
        </p>
      )}
      {draft?.state === 'running' && <p role="status">The AI is drafting (limit ${draft.capUsd}). This can take a few minutes; the page updates by itself.</p>}
      {draft && draft.state !== 'running' && (
        <p role="status">
          {draft.state === 'done' ? 'The AI finished.' : 'The AI step stopped.'} {draft.summary ?? ''}
          {draft.state === 'failed' && draft.error ? <span className="note"> {draft.error}</span> : null}
        </p>
      )}
      {count > 0 && draft?.state !== 'running' && (aiScripts ? (
        <>
        <div className="place">
          <label htmlFor="draft-limit">Spending limit in dollars</label>
          <input id="draft-limit" inputMode="decimal" value={text} onChange={(e) => setText(e.target.value)} placeholder="for example 1" />
          <button type="button" className="button button-secondary" disabled={disabled || limit === null} onClick={() => limit !== null && start(limit)}>
            Draft the sentences
          </button>
          {guide && limit !== guide.suggestedUsd && <button type="button" className="link-button" onClick={() => setText(String(guide.suggestedUsd))}>Use {dollars(guide.suggestedUsd)}</button>}
        </div>
        {guide && <p className="note">{guideSays(guide, count)}</p>}
        </>
      ) : (
        <p className="note">This copy of Stangent can't find its AI scripts, so the page can't draft them. A developer can run the drafting step from a terminal.</p>
      ))}
    </div>
  );
}

/** D760: the PM's words that can't go in as they are, each with why; the rest is saved. */
function NotGoingIn({ list }: { list: NonNullable<Review['notGoingIn']> }) {
  if (list.length === 0) return null;
  return (
    <div className="save-step">
      <p>{list.length === 1 ? 'One ruling\'s words stay out of the FSD for now:' : `The words of ${list.length} rulings stay out of the FSD for now:`}</p>
      <ul className="from-list">{list.map((n, i) => <li key={i}>“{n.quote}”: <Inline text={n.why} />.</li>)}</ul>
    </div>
  );
}

function ReviewList({ review }: { review: Review }) {
  if (!review.ok)
    return (
      <div className="save-error" role="alert">
        <strong>The FSD's chapters can't be saved as they are.</strong>
        <ul>{review.refused.map((r, i) => <li key={i}>{r.message}</li>)}</ul>
      </div>
    );
  const changed = (Object.keys(changeWords) as (keyof Review['changes'])[]).flatMap((k) => (review.changes[k] ?? []).map((c) => ({ k, c })));
  if (review.sentences.length === 0 && changed.length === 0)
    return <><p className="empty">The FSD's words stay as they are; only the answers are saved.</p><NotGoingIn list={review.notGoingIn ?? []} /></>;
  return (
    <div className="list">
      {changed.map(({ k, c }, i) => (
        <div key={`c${i}`} className="home-row">
          <span className="row-main">
            <span className="home-text">{c.heading ?? c.now ?? c.was ?? c.id}</span>
            {k === 'renamed' && <span className="row-why">Was “{c.was}”.</span>}
          </span>
          <Status word={changeWords[k]} />
        </div>
      ))}
      {review.sentences.map((s, i) => (
        <div key={`s${i}`} className="sentence">
          <div className="sentence-head">
            {s.under && <span className="sentence-under">{s.under}</span>}
            {s.from?.map((f, j) => <span key={j} className="from">{fromWords(f)}</span>)}
          </div>
          <div className="compare">
            <div className="side">
              <span className="side-label">Before</span>
              {s.before.length === 0 ? <span className="side-text none">Nothing: new words.</span> : s.before.map((t, j) => <span key={j} className="side-text">{t}</span>)}
            </div>
            <div className="side">
              <span className="side-label">After</span>
              {s.after.length === 0 ? <span className="side-text none">Removed.</span> : s.after.map((t, j) => <span key={j} className="side-text">{t}</span>)}
            </div>
          </div>
        </div>
      ))}
      <NotGoingIn list={review.notGoingIn ?? []} />
    </div>
  );
}

/** D722: after Save, one "Post to KEY" per ticket whose question the saved rulings answer; nothing is posted by itself. */
function PostAfterSave({ doc, map, tickets, reload }: { doc: string; map: TruthMapData; tickets: LinkedTicket[]; reload: () => Promise<void> }) {
  const findings = map.chapters.flatMap((c) => c.rows.flatMap((r) => r.findings));
  const posts = rulingsToPost(findings, tickets);
  if (posts.length === 0) return null;
  const actions: TicketActions = {
    pull: async () => {},
    post: async (key, entry) => { await postJson(`/api/ticket-post/${encodeURIComponent(doc)}`, { key, entry }); await reload(); },
  };
  return (
    <section className="save-step list" aria-labelledby="post-heading">
      <h2 id="post-heading">Tell the tickets that asked</h2>
      <p>{posts.length === 1 ? 'A ticket asked for a ruling you just saved.' : `${posts.length} tickets asked for rulings you just saved.`} Post each when you're ready; nothing is posted by itself.</p>
      {posts.map(({ t, f }) => (
        <div key={`${t.key}-${f.entry}`} className="post-line">
          <span>{t.key}{t.title ? `: ${t.title}` : ''}</span>
          <PostRuling t={t} entry={f.entry!} actions={actions} />
        </div>
      ))}
    </section>
  );
}
