import { useCallback, useEffect, useState, type ReactNode } from 'react';
import type { Changes, Docs, TruthMapData } from './types';
import { getJson, postJson } from './api';
import { Sidebar } from './Sidebar';
import { TruthMap, type Filter } from './TruthMap';
import { Home } from './Home';
import { SavePage } from './Save';
import { FsdPage } from './FsdPage';
import { TestsPage } from './TestsPage';

export type Load<T> = { state: 'loading' } | { state: 'error'; message: string } | { state: 'ready'; value: T };

type Page = 'home' | 'fsd' | 'truth-map' | 'save' | 'tests';
const titles: Record<Page, string> = { home: 'Home', fsd: 'FSD', 'truth-map': 'Truth map', save: 'Save answers', tests: 'Test coverage' };

/** Which page an address shows: `/` is Home (D705), `/save` saves, `/tests` the test map (D708), anything else the truth map. */
export function pageFor(path: string): Page {
  if (path === '/' || path === '/home') return 'home';
  if (path === '/save') return 'save';
  if (path === '/fsd') return 'fsd';
  if (path === '/tests') return 'tests';
  return 'truth-map';
}

/** The built pages: Home, the truth map and Save (D674, D705). `?doc=` picks an FSD when the repo has several. */
export function App() {
  const page = pageFor(location.pathname);
  const params = new URLSearchParams(location.search);
  const wanted = params.get('doc');
  const [docs, setDocs] = useState<Load<Docs>>({ state: 'loading' });

  useEffect(() => {
    if (page === 'truth-map' && location.pathname !== '/truth-map') history.replaceState(null, '', '/truth-map' + location.search);
    document.title = `${titles[page]} – Stangent`;
    getJson<Docs>('/api/docs').then(
      (value) => setDocs({ state: 'ready', value }),
      (e: Error) => setDocs({ state: 'error', message: e.message }),
    );
  }, [page]);

  const doc = docs.state === 'ready' ? (docs.value.docs.find((d) => d.id === wanted) ?? docs.value.docs[0]) : undefined;
  const project = docs.state === 'ready' ? docs.value.project : '';
  return (
    <div className="shell">
      <Sidebar project={project} current={page === 'save' ? 'Truth map' : page === 'tests' ? 'Tests' : titles[page]} />
      <main className="main">
        {page !== 'home' && page !== 'tests' && docs.state === 'ready' && docs.value.docs.length > 1 && doc && (
          <label className="doc-picker">
            <span>FSD</span>
            <select value={doc.id} onChange={(e) => (location.search = `?doc=${encodeURIComponent(e.target.value)}`)}>
              {docs.value.docs.map((d) => (
                <option key={d.id} value={d.id}>{d.title}</option>
              ))}
            </select>
          </label>
        )}
        {docs.state === 'error' ? (
          <Message title={titles[page]} text={`The dashboard couldn't read this project: ${docs.message}`} alert />
        ) : docs.state === 'loading' ? (
          <Message title={titles[page]} text="Reading the project…" />
        ) : page === 'home' ? (
          <Home docs={docs.value} />
        ) : page === 'tests' ? (
          <TestsPage project={project} />
        ) : page === 'fsd' && doc ? (
          <FsdPage doc={doc.id} />
        ) : docs.value.docs.length === 0 || !doc ? (
          <Message
            title={titles[page]}
            text={<>No FSD in this project has a truth map yet. It's written by <code>stangent fsd rulings-check</code> after the FSD is reviewed.</>}
          />
        ) : (
          <DocPage page={page} doc={doc.id} filter={params.get('filter')} open={params.get('open')} />
        )}
      </main>
    </div>
  );
}

/** The data one FSD's pages read, loaded again after every write. */
export function useDoc(doc: string) {
  const [map, setMap] = useState<Load<TruthMapData>>({ state: 'loading' });
  const [changes, setChanges] = useState<Changes | null>(null);
  const reload = useCallback(async () => {
    const [m, c] = await Promise.allSettled([
      getJson<TruthMapData>(`/api/truth-map/${encodeURIComponent(doc)}`),
      getJson<Changes>(`/api/changes/${encodeURIComponent(doc)}`),
    ]);
    setMap(m.status === 'fulfilled' ? { state: 'ready', value: m.value } : { state: 'error', message: (m.reason as Error).message });
    if (c.status === 'fulfilled') setChanges(c.value);
  }, [doc]);
  useEffect(() => { reload(); }, [reload]);
  return { map, changes, reload };
}

const filters: Filter[] = ['all', 'ruling', 'words', 'differs'];

function DocPage({ page, doc, filter, open }: { page: Page; doc: string; filter: string | null; open: string | null }) {
  const { map, changes, reload } = useDoc(doc);
  if (map.state === 'loading') return <Message title={titles[page]} text="Reading the truth map…" />;
  if (map.state === 'error') return <Message title={titles[page]} text={`The truth map couldn't be read: ${map.message}`} alert />;
  if (page === 'save') return <SavePage doc={doc} map={map.value} changes={changes} reload={reload} />;
  const answer = async (questions: number[], answer: string | null, words?: string) => {
    await postJson(`/api/rule/${encodeURIComponent(doc)}`, { questions, answer, words, mapId: map.value.mapId });
    await reload();
  };
  return (
    <TruthMap
      data={map.value}
      onAnswer={answer}
      unsaved={changes?.unsavedAnswers ?? 0}
      otherChanges={(changes?.files.length ?? 0) > 0}
      initialFilter={filters.includes(filter as Filter) ? (filter as Filter) : 'all'}
      initialOpen={open ?? undefined}
    />
  );
}

export function Message({ title, text, alert = false }: { title: string; text: ReactNode; alert?: boolean }) {
  return (
    <div className="page">
      <header className="page-header">
        <h1>{title}</h1>
        <p className="subtitle" role={alert ? 'alert' : 'status'}>{text}</p>
      </header>
    </div>
  );
}
