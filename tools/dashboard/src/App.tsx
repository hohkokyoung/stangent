import { useEffect, useState } from 'react';
import type { Docs } from './types';
import { getJson } from './api';
import { Sidebar, type Page } from './Sidebar';
import { listItems, MainPage, Message, needsYou, useMainData } from './MainPage';
import { SavePage } from './Save';
import { SettingsPage } from './Settings';
import { FsdPage } from './FsdPage';

export type Load<T> = { state: 'loading' } | { state: 'error'; message: string } | { state: 'ready'; value: T };

type Route = 'main' | 'save' | 'settings' | 'fsd';

/** Which page an address shows (D718, D719, D733): `/save` saves, `/settings` is Settings, `/fsd` the whole FSD to read and
 * print, anything else the main page. The old addresses (`/`, `/home`, `/tests`) land on the main page. */
export function routeFor(path: string): Route {
  if (path === '/save') return 'save';
  if (path === '/settings') return 'settings';
  if (path === '/fsd') return 'fsd';
  return 'main';
}

/** Where a click on a link goes inside the dashboard, or null when the browser should follow it itself: another site, a
 * new tab (a modifier key, a target), a download, the API, or a jump within the same page (`#s2`). */
export function inAppPath(a: HTMLAnchorElement, click: { button: number; metaKey: boolean; ctrlKey: boolean; shiftKey: boolean; altKey: boolean }, here: Location | URL): string | null {
  if (click.button !== 0 || click.metaKey || click.ctrlKey || click.shiftKey || click.altKey) return null;
  if (a.target || a.hasAttribute('download')) return null;
  const url = new URL(a.getAttribute('href') ?? '', here.href);
  if (url.origin !== here.origin || url.pathname.startsWith('/api/')) return null;
  if (url.hash && url.pathname === here.pathname && url.search === here.search) return null;
  return url.pathname + url.search + url.hash;
}

/** D747: the dashboard's own links change the page without reloading it, so the sidebar and the data already read stay
 * where they are; Back and Forward work as before. */
function useAddress(): { address: string; visit: number } {
  const [address, setAddress] = useState(location.pathname + location.search);
  // Each followed link is a new visit, so its page opens fresh as it would after a reload; Back and Forward are not, so the
  // main page keeps its filter and search and moves between sections itself.
  const [visit, setVisit] = useState(0);
  useEffect(() => {
    const back = () => setAddress(location.pathname + location.search);
    const click = (e: MouseEvent) => {
      const a = e.defaultPrevented ? null : (e.target as Element | null)?.closest?.('a');
      const path = a ? inAppPath(a, e, location) : null;
      if (!path) return;
      e.preventDefault();
      if (path === location.pathname + location.search + location.hash) return;
      history.pushState(null, '', path);
      scrollTo(0, 0);
      setVisit((v) => v + 1);
      back();
    };
    addEventListener('popstate', back);
    document.addEventListener('click', click);
    return () => { removeEventListener('popstate', back); document.removeEventListener('click', click); };
  }, []);
  return { address, visit };
}

/** The dashboard: one main page, Save, Settings (D719). `?doc=` picks an FSD when the repo has several. */
export function App() {
  const { address: here, visit } = useAddress();
  const address = new URL(here, location.origin);
  const route = routeFor(address.pathname);
  const wanted = address.searchParams.get('doc');
  const [docs, setDocs] = useState<Load<Docs>>({ state: 'loading' });

  useEffect(() => {
    document.title = `${route === 'save' ? 'Save answers' : route === 'settings' ? 'Settings' : route === 'fsd' ? 'FSD' : 'Truth map'} – Stangent`;
  }, [route]);
  useEffect(() => {
    getJson<Docs>('/api/docs').then(
      (value) => setDocs({ state: 'ready', value }),
      (e: Error) => setDocs({ state: 'error', message: e.message }),
    );
  }, []);

  const doc = docs.state === 'ready' ? (docs.value.docs.find((d) => d.id === wanted) ?? docs.value.docs[0]) : undefined;
  const project = docs.state === 'ready' ? docs.value.project : '';
  const current = pageOf(route);
  if (docs.state === 'ready' && doc) return <DocShell docs={docs.value} doc={doc.id} route={route} visit={visit} />;
  return (
    <div className="shell">
      <Sidebar project={project} current={current} />
      <main className="main">
        {route === 'settings' ? (
          <SettingsPage />
        ) : docs.state === 'error' ? (
          <Message title="Truth map" text={`The dashboard couldn't read this project: ${docs.message}`} alert />
        ) : docs.state === 'loading' ? (
          <Message title="Truth map" text="Reading the project…" />
        ) : (
          <Message title="Truth map"
            text={<>No FSD in this project has a truth map yet. It's written by <code>stangent fsd rulings-check</code> after the FSD is reviewed.</>} />
        )}
      </main>
    </div>
  );
}

const pageOf = (route: Route): Page => (route === 'settings' ? 'Settings' : route === 'fsd' ? 'FSD' : 'Truth map');

/** One FSD's pages: the sidebar's count (D727 (1): the places that need the PM) is read once here, for every page. */
function DocShell({ docs, doc, route, visit }: { docs: Docs; doc: string; route: Route; visit: number }) {
  const data = useMainData(doc);
  const need = data.map ? listItems(data.map, data.tests).filter(needsYou).length : 0;
  return (
    <div className={route === 'main' ? 'shell shell-split' : 'shell'}>
      <Sidebar project={docs.project} current={pageOf(route)} need={need} />
      <main className={route === 'main' ? 'main main-split' : 'main'}>
        {docs.docs.length > 1 && route !== 'settings' && (
          <label className="doc-picker">
            <span>FSD</span>
            <select value={doc} onChange={(e) => (location.search = `?doc=${encodeURIComponent(e.target.value)}`)}>
              {docs.docs.map((d) => <option key={d.id} value={d.id}>{d.title}</option>)}
            </select>
          </label>
        )}
        {route === 'settings' ? (
          <SettingsPage />
        ) : route === 'fsd' ? (
          <FsdPage key={visit} doc={doc} />
        ) : route === 'save' ? (
          data.error ? <Message title="Save answers" text={`The truth map couldn't be read: ${data.error}`} alert />
            : !data.map ? <Message title="Save answers" text="Reading the truth map…" />
              : <SavePage key={visit} doc={doc} map={data.map} changes={data.changes} reload={data.reload} tickets={data.tickets} />
        ) : (
          <MainPage key={visit} doc={doc} data={data} />
        )}
      </main>
    </div>
  );
}
