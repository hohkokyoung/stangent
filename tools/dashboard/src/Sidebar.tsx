import { useState } from 'react';
import { ChevronDown } from './icons';

// DESIGN.md's sidebar: the same pages in the same order on every page; Settings at the bottom. Home and the truth map are
// built (D674, D705), and Tests (D708), so every other page is a plain line that says so, never a link to nothing.
// D707: no Questions, Words to write or app map pages; their jobs are the truth map's filters and section page.
// D712: no Contents page; a section's tests and releases go on its section page, screens are found by search.
const pages = ['Home', 'FSD', 'Truth map', 'Tests', 'Releases'];
const built: Record<string, string> = { Home: '/', FSD: '/fsd', 'Truth map': '/truth-map', Tests: '/tests' };

export function Sidebar({ project, current }: { project: string; current: string }) {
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
          <span className="project-label">Project</span>
          <span className="project-name">{project}</span>
        </div>
        <nav aria-label="Dashboard" className="nav">
          {pages.map((p) => <NavItem key={p} name={p} current={current} />)}
        </nav>
        <div className="nav nav-bottom">
          <NavItem name="Settings" current={current} />
        </div>
      </div>
    </aside>
  );
}

function NavItem({ name, current }: { name: string; current: string }) {
  const href = built[name];
  if (!href)
    return (
      <span className="nav-item nav-off">
        {name}
        <span className="nav-note">Not built</span>
      </span>
    );
  return (
    <a className="nav-item" href={href} aria-current={name === current ? 'page' : undefined}>
      {name}
    </a>
  );
}
