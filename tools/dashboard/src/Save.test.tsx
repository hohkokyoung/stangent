import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fromWords, limitOf, SavePage } from './Save';
import type { Changes, Finding, Review, TruthMapData } from './types';

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

const finding = (over: Partial<Finding>): Finding => ({
  kind: 'differs', standing: 'ruled', waiting: false, needsWords: false, fsd: 'More than 25 items.', app: [], controls: [],
  ruling: 'Ruled: the app is right', words: null, by: null, on: null, committed: false, question: 28, ...over,
});
const map: TruthMapData = {
  doc: 'kavita-fsd', title: 'Kavita FSD', project: 'Kavita', commit: 'f4abc65', sections: 23, settled: 11, mapId: 'ab12cd34', waiting: [],
  chapters: [{ number: '7', title: 'Reading lists', extra: false, rows: [{
    key: 'S-0019', number: '7.2', title: 'Reading list details', whole: false, sectionStatus: 'settled', why: '', needsRuling: false,
    needsWords: false, differsOrMissing: true, findings: [finding({})],
  }] }],
};
const changes = (over: Partial<Changes> = {}): Changes => ({
  doc: 'kavita-fsd', mapId: 'ab12cd34', unsavedAnswers: 1, files: ['specs/fsd/kavita-fsd/rulings.yaml'], branch: 'main', user: 'Pat',
  draft: null, aiScripts: true, words: { own: 0, toPlace: [], toDraft: 0, sections: [] }, ...over,
});
const review: Review = {
  ok: true, status: 'ready', refused: [], warnings: [],
  changes: { added: [], removed: [], renamed: [], moved: [], changed: [{ id: 'S-0019', heading: '7.2 Reading list details' }] },
  sentences: [{ file: 'x.md', under: '7.2 Reading list details', before: ['A list holds more than 25 items.'], after: ['A list holds more than 10 items.'],
    from: [{ by: null, on: null, drafted: false }] }],
};

/** A fake server: answers each API by its path, and records the writes. */
function server(answers: Record<string, unknown>) {
  const posts: { url: string; body: unknown }[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') posts.push({ url, body: JSON.parse(String(init.body)) });
    const key = Object.keys(answers).find((k) => url.startsWith(k));
    return new Response(JSON.stringify(key ? answers[key] : { error: { message: 'no such API' } }), { status: key ? 200 : 404 });
  }));
  return posts;
}

describe('Save answers (D705)', () => {
  it('says whose ruling each new sentence comes from', () => {
    expect(fromWords({ by: 'Planter PM', on: '2026-11-18' })).toBe("From Planter PM's ruling on 18 Nov 2026");
    expect(fromWords({ by: null, on: null })).toBe('From your answer, not saved yet');
    expect(fromWords({ by: 'Pat', on: '2026-12-01', drafted: true })).toBe("Drafted by AI from Pat's ruling on 1 Dec 2026");
  });

  it('names the older saved rulings that go in beside the new answer, before writing them', () => {
    server({ '/api/review/': review });
    const words = { own: 2, toPlace: [], toDraft: 0, sections: [], ownFrom: [
      { where: '5 Want to Read', by: 'Planter PM', on: '2026-11-18' }, { where: '7.2 Reading list details', by: null, on: null }] };
    render(<SavePage doc="kavita-fsd" map={map} changes={changes({ words })} reload={async () => {}} />);
    expect(screen.getByText("From Planter PM's ruling on 18 Nov 2026", { exact: false })).toBeTruthy();
    expect(screen.getAllByText(/From your answer, not saved yet/).length).toBeGreaterThan(0);
  });

  it('reads a spending limit only as a dollar figure above 0', () => {
    expect([limitOf('1'), limitOf('$0.5'), limitOf(' 2.25 '), limitOf('0'), limitOf('abc'), limitOf(''), limitOf('500')]).toEqual([1, 0.5, 2.25, null, null, null, null]);
  });

  it('shows the answers and exactly what the commit approves, then saves as the PM, never pushing', async () => {
    const posts = server({ '/api/review/': review, '/api/save/': { saved: true, commit: 'abc1234', by: 'Pat', branch: 'main', answers: 1, summary: 'Saved as Pat.' } });
    render(<SavePage doc="kavita-fsd" map={map} changes={changes()} reload={async () => {}} />);
    expect(screen.getByText(/one commit as Pat on branch/)).toBeTruthy();
    expect(screen.getByText('7.2 Reading list details', { selector: '.home-text' })).toBeTruthy();
    expect(await screen.findByText('A list holds more than 10 items.')).toBeTruthy();
    expect(screen.getByText('A list holds more than 25 items.')).toBeTruthy();
    const save = screen.getByRole('button', { name: 'Save' }) as HTMLButtonElement;
    await waitFor(() => expect(save.disabled).toBe(false));
    fireEvent.click(save);
    expect(await screen.findByText(/Saved as Pat on branch/)).toBeTruthy();
    expect(screen.getByText(/Nothing was pushed/)).toBeTruthy();
    expect(posts.map((p) => p.url)).toEqual(['/api/review/kavita-fsd', '/api/save/kavita-fsd']);
  });

  it("won't save without a git name, and says how to set one", async () => {
    server({ '/api/review/': review });
    render(<SavePage doc="kavita-fsd" map={map} changes={changes({ user: null })} reload={async () => {}} />);
    await screen.findByText('A list holds more than 10 items.');
    expect((screen.getByRole('button', { name: 'Save' }) as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByText(/git config --global user.name/)).toBeTruthy();
  });

  it('says what the check refused and keeps Save off', async () => {
    server({ '/api/review/': { ...review, ok: false, status: 'refused', refused: [{ kind: 'x', message: 'A heading lost its id.' }], sentences: [] } });
    render(<SavePage doc="kavita-fsd" map={map} changes={changes()} reload={async () => {}} />);
    expect((await screen.findByRole('alert')).textContent).toContain('A heading lost its id.');
    expect((screen.getByRole('button', { name: 'Save' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('drafts the paid sentences only after the PM types a limit, and sends that limit', async () => {
    const posts = server({ '/api/review/': review, '/api/draft/': { state: 'running' } });
    render(<SavePage doc="kavita-fsd" map={map} changes={changes({ words: { own: 0, toPlace: [], toDraft: 2, sections: [] } })} reload={async () => {}} />);
    expect(screen.getByText(/2 rulings say the app is right/)).toBeTruthy();
    const draft = screen.getByRole('button', { name: 'Draft the sentences' }) as HTMLButtonElement;
    expect(draft.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText('Spending limit in dollars'), { target: { value: '1.5' } });
    await waitFor(() => expect(draft.disabled).toBe(false));
    fireEvent.click(draft);
    await waitFor(() => expect(posts.find((p) => p.url === '/api/draft/kavita-fsd')?.body).toEqual({ maxCost: 1.5 }));
  });

  it('places words about code no section covers only in the section the PM picks', async () => {
    const posts = server({ '/api/review/': review, '/api/words/': { written: [] } });
    const words = { own: 0, toDraft: 0, toPlace: [{ question: 85, title: 'Export', words: 'Exports annotations as a file.', page: null }],
      sections: [{ id: 'S-0019', number: '7.2', title: 'Reading list details' }] };
    render(<SavePage doc="kavita-fsd" map={map} changes={changes({ words })} reload={async () => {}} />);
    await screen.findByText('A list holds more than 10 items.');   // the first check has finished
    const add = screen.getByRole('button', { name: 'Add to this section' }) as HTMLButtonElement;
    expect(add.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText('Add them at the end of'), { target: { value: 'S-0019' } });
    fireEvent.click(add);
    await waitFor(() => expect(posts.find((p) => p.url === '/api/words/kavita-fsd')?.body).toEqual({ section: 'S-0019', item: 85, mapId: 'ab12cd34' }));
  });
});
