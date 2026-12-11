import { useEffect, useState, type ReactNode } from 'react';
import type { Docs, TruthMapData } from './types';
import { Sidebar } from './Sidebar';
import { TruthMap } from './TruthMap';

type Load<T> = { state: 'loading' } | { state: 'error'; message: string } | { state: 'ready'; value: T };

async function getJson<T>(url: string): Promise<T> {
  const res = await fetch(url);
  const body = await res.json().catch(() => null);
  if (!res.ok) throw new Error(body?.error?.message ?? `The server answered ${res.status}.`);
  return body as T;
}

/** The one page built so far. Any address shows the truth map; ?doc= picks an FSD when the repo has several. */
export function App() {
  const [docs, setDocs] = useState<Load<Docs>>({ state: 'loading' });
  const [map, setMap] = useState<Load<TruthMapData> | null>(null);
  const wanted = new URLSearchParams(location.search).get('doc');

  useEffect(() => {
    if (location.pathname !== '/truth-map') history.replaceState(null, '', '/truth-map' + location.search);
    document.title = 'Truth map – Stangent';
    getJson<Docs>('/api/docs').then(
      (value) => setDocs({ state: 'ready', value }),
      (e: Error) => setDocs({ state: 'error', message: e.message }),
    );
  }, []);

  const doc = docs.state === 'ready' ? (docs.value.docs.find((d) => d.id === wanted) ?? docs.value.docs[0]) : undefined;
  useEffect(() => {
    if (!doc) return;
    setMap({ state: 'loading' });
    getJson<TruthMapData>(`/api/truth-map/${encodeURIComponent(doc.id)}`).then(
      (value) => setMap({ state: 'ready', value }),
      (e: Error) => setMap({ state: 'error', message: e.message }),
    );
  }, [doc?.id]);

  const project = docs.state === 'ready' ? docs.value.project : '';
  return (
    <div className="shell">
      <Sidebar project={project} current="Truth map" />
      <main className="main">
        {docs.state === 'ready' && docs.value.docs.length > 1 && doc && (
          <label className="doc-picker">
            <span>FSD</span>
            <select value={doc.id} onChange={(e) => (location.search = `?doc=${encodeURIComponent(e.target.value)}`)}>
              {docs.value.docs.map((d) => (
                <option key={d.id} value={d.id}>{d.title}</option>
              ))}
            </select>
          </label>
        )}
        <Body docs={docs} map={map} />
      </main>
    </div>
  );
}

function Body({ docs, map }: { docs: Load<Docs>; map: Load<TruthMapData> | null }) {
  if (docs.state === 'error') return <Message title="Truth map" text={`The dashboard couldn't read this project: ${docs.message}`} alert />;
  if (docs.state === 'ready' && docs.value.docs.length === 0)
    return (
      <Message
        title="Truth map"
        text={<>No FSD in this project has a truth map yet. It's written by <code>stangent fsd rulings-check</code> after the FSD is reviewed.</>}
      />
    );
  if (!map || map.state === 'loading' || docs.state === 'loading') return <Message title="Truth map" text="Reading the truth map…" />;
  if (map.state === 'error') return <Message title="Truth map" text={`The truth map couldn't be read: ${map.message}`} alert />;
  return <TruthMap data={map.value} />;
}

function Message({ title, text, alert = false }: { title: string; text: ReactNode; alert?: boolean }) {
  return (
    <div className="page">
      <header className="page-header">
        <h1>{title}</h1>
        <p className="subtitle" role={alert ? 'alert' : 'status'}>{text}</p>
      </header>
    </div>
  );
}
