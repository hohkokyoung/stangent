import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { FsdView, versionLine } from './FsdPage';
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
