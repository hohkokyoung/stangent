import { useEffect, useState } from 'react';
import type { Project } from './types';
import { getJson, postJson } from './api';
import { Select } from './Select';
import { ChevronDown } from './icons';

// DESIGN.md's sidebar (D718, D719, D733): the one main page, Truth map, with the count of what waits on the PM; FSD, the
// whole document to read and print; Settings at the bottom. No Home (D718), Tests page (D734: a part of the app opens from a
// Tests tab), Contents (D712) or Releases (D719).
export type Page = 'Truth map' | 'FSD' | 'Settings';
const hrefs: Record<Page, string> = { 'Truth map': '/truth-map', FSD: '/fsd', Settings: '/settings' };

/** D795: the project's name; with several opened on this machine, the drop-down that goes to another. Each has its own address, so what
 * is answered here and not saved stays with this one. */
function ProjectName({ project }: { project: string }) {
  const [all, setAll] = useState<Project[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => { getJson<{ projects: Project[] }>('/api/projects').then((v) => setAll(v?.projects ?? []), () => setAll([])); }, []);
  const here = all.find((p) => p.current);
  const open = async (path: string) => {
    setBusy(true);
    setError(null);
    try {
      location.assign((await postJson<{ url: string }>('/api/projects/open', { path })).url);
    } catch (e) {
      setError((e as Error).message);
      setBusy(false);
    }
  };
  if (!here || all.length < 2) return <span className="project-name">{project}</span>;
  return (
    <>
      <Select says="Project" value={here.path} disabled={busy} onPick={open} choices={all.map((p) => ({ value: p.path, label: p.name }))} />
      {error && <span className="answer-error" role="alert">{error}</span>}
    </>
  );
}

export function Sidebar({ project, current, need = 0 }: { project: string; current: Page; need?: number }) {
  // Below tablet width the list folds under a "Pages" button, so the page's content comes first on a phone.
  const [open, setOpen] = useState(false);
  return (
    <aside className="sidebar">
      <div className="sidebar-top">
        <span className="wordmark">stangent</span>
        <button type="button" className="pages-toggle" aria-expanded={open} aria-controls="sidebar-pages" onClick={() => setOpen(!open)}>
          Pages
          <ChevronDown className={open ? 'chevron-down open' : 'chevron-down'} />
        </button>
      </div>
      <div id="sidebar-pages" className={open ? 'sidebar-pages open' : 'sidebar-pages'}>
        <div className="project">
          <span className="visually-hidden">Project</span>
          <ProjectName project={project} />
        </div>
        <nav aria-label="Dashboard" className="nav">
          <a className="nav-item" href={hrefs['Truth map']} aria-current={current === 'Truth map' ? 'page' : undefined}>
            Truth map
            {need > 0 && <span className="nav-count" aria-label={`, ${need} ${need === 1 ? 'thing needs' : 'things need'} you`}>{need}</span>}
          </a>
          <a className="nav-item" href={hrefs.FSD} aria-current={current === 'FSD' ? 'page' : undefined}>FSD</a>
        </nav>
        <div className="nav nav-bottom">
          <a className="nav-item" href={hrefs.Settings} aria-current={current === 'Settings' ? 'page' : undefined}>Settings</a>
        </div>
      </div>
    </aside>
  );
}
