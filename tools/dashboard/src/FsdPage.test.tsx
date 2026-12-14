import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { FsdPage, FsdView, versionLine } from './FsdPage';
import type { Reading } from './types';

afterEach(cleanup);

const reading: Reading = {
  doc: 'kavita-fsd', title: 'Kavita Functional Specification', commit: '8e5b116', date: '2026-12-13', by: 'Trial PM', made: '2026-12-13',
  contents: [{ id: 's1', level: 1, number: '7', title: 'Reading lists' }, { id: 's2', level: 2, number: '7.2', title: 'Reading list details' }],
  front: [],
  sections: [
    { id: 's1', level: 1, number: '7', title: 'Reading lists', blocks: [] },
    { id: 's2', level: 2, number: '7.2', title: 'Reading list details', blocks: [
      { kind: 'sentences', sentences: ["A reading list's screen shows its summary.", 'The filter box appears once a list has more than 10 items.'] },
      { kind: 'list', ordered: false, items: ['Edit', 'Reorder'] },
    ] },
  ],
};

describe('the FSD to read (D706)', () => {
  it('keeps the introduction before the first heading as paragraphs, not requirements', () => {
    render(<FsdView reading={{ ...reading, front: [{ kind: 'sentences', sentences: ['This document describes Kavita.'] }] }} />);
    expect(document.querySelector('.fsd-front p')!.textContent).toBe('This document describes Kavita.');
    expect(document.querySelector('.fsd-front li')).toBeNull();
  });

  it('says which saved version it shows, and when it was made', () => {
    expect(versionLine(reading)).toBe('Last changed on 13 December 2026 by Trial PM (commit 8e5b116). Made on 13 December 2026.');
    expect(versionLine({ ...reading, commit: null })).toBe('Not committed yet. Made on 13 December 2026.');
  });

  it('shows the title, a contents list that links to each section, and each requirement as its own bullet', () => {
    render(<FsdView reading={reading} />);
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Kavita Functional Specification');
    expect(screen.getByRole('link', { name: '7.2Reading list details' }).getAttribute('href')).toBe('#s2');
    const section = document.getElementById('s2')!;
    expect([...section.querySelectorAll('.fsd-reqs li')].map((p) => p.textContent)).toEqual([
      "A reading list's screen shows its summary.", 'The filter box appears once a list has more than 10 items.']);
    expect(section.querySelectorAll('li')).toHaveLength(4);   // the two requirements and the FSD's own list of two
  });

  it('saves as PDF through the browser print window', () => {
    const print = vi.spyOn(window, 'print').mockImplementation(() => {});
    render(<FsdView reading={reading} />);
    fireEvent.click(screen.getByRole('button', { name: 'Save as PDF' }));
    expect(print).toHaveBeenCalledOnce();
  });
});

// D746: what the PDF looks like is the browser's print, so the rules are checked as written; how they print was checked by
// printing Kavita's FSD headless in Chromium and Firefox's engine, light and dark (docs/dashboard.md).
describe('the FSD on paper (D746)', () => {
  const css = (path: string) => readFileSync(join(import.meta.dirname, path), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

  it('keeps the dark colours to screens, so paper is light whatever the theme', () => {
    const tokens = css('../../../design/tokens.css');
    const dark = tokens.indexOf('[data-theme="dark"]');
    expect(dark).toBeGreaterThan(-1);
    expect(tokens.slice(0, dark)).toMatch(/@media screen\s*\{\s*$/);
    expect(css('styles.css')).not.toMatch(/(^|\})\s*\[data-theme='dark'\]/);
  });

  it("leaves no page margin for the browser's title, address, date and page count, and keeps its own margins inside", () => {
    const styles = css('styles.css');
    expect(styles).toMatch(/@page\s*\{\s*margin:\s*0;\s*\}/);
    expect(styles).toMatch(/\.main\s*\{[^}]*padding:\s*18mm 16mm;[^}]*box-decoration-break:\s*clone/);
  });
});

describe('opening the FSD again (D748)', () => {
  afterEach(() => vi.unstubAllGlobals());
  const answer = (r: Reading) => vi.fn(async () => new Response(JSON.stringify(r), { status: 200, headers: { 'Content-Type': 'application/json' } }));

  it('shows the copy read last time at once, and changes only when the words did', async () => {
    const doc = 'kept-fsd';
    vi.stubGlobal('fetch', answer({ ...reading, doc }));
    render(<FsdPage doc={doc} />);
    expect(screen.getByRole('status').textContent).toBe('Reading the FSD…');
    await screen.findByRole('heading', { level: 1, name: 'Kavita Functional Specification' });
    cleanup();

    const saved = { ...reading, doc, title: 'Kavita Functional Specification, saved again' };
    const fetch = answer(saved);
    vi.stubGlobal('fetch', fetch);
    render(<FsdPage doc={doc} />);
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Kavita Functional Specification');   // no "Reading…"
    expect(screen.queryByRole('status')).toBeNull();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Kavita Functional Specification, saved again'));
    expect(fetch).toHaveBeenCalledOnce();   // still asked each time
  });
});
