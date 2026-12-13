import { cleanup, render, screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { HomeView, latestAnswers, openItems } from './Home';
import type { Changes, Finding, Row, TruthMapData } from './types';

afterEach(cleanup);

const finding = (over: Partial<Finding>): Finding => ({
  kind: 'agreed', standing: 'confirmed', waiting: false, needsWords: false, fsd: 'A sentence.', app: [], controls: [], ruling: 'Confirmed',
  words: null, by: null, on: null, committed: null, ...over,
});
const row = (over: Partial<Row>): Row => ({
  key: 'S-1', number: '1.1', title: 'A section', whole: false, sectionStatus: 'settled', why: '', needsRuling: false, needsWords: false,
  differsOrMissing: false, findings: [finding({})], ...over,
});

// Shaped like Kavita's: one ruling waiting in 7.2, words owed in 7.1, two answers by Planter PM.
const map: TruthMapData = {
  doc: 'kavita-fsd', title: 'Kavita FSD', project: 'Kavita', commit: 'f4abc65', sections: 23, settled: 11, codeChanged: false, mapId: 'ab12cd34',
  waiting: [{ key: 'S-0019', number: '7.2', title: 'Reading list details', what: 'The FSD and the app disagree.' }],
  chapters: [{
    number: '7', title: 'Reading lists', extra: false,
    rows: [
      row({ key: 'S-0018', number: '7.1', title: 'Reading lists screen', sectionStatus: 'words-needed', needsWords: true,
        findings: [finding({ kind: 'not-in-fsd', needsWords: true, ruling: 'Kept: words still to write' })] }),
      row({ key: 'S-0019', number: '7.2', title: 'Reading list details', sectionStatus: 'ruling-needed', needsRuling: true,
        findings: [
          finding({ kind: 'differs', standing: 'blank', waiting: true, ruling: 'Waiting for a ruling' }),
          finding({ kind: 'differs', standing: 'ruled', ruling: 'Ruled: the app is right', by: 'Planter PM', on: '2026-11-18', committed: true }),
        ] }),
      row({ key: 'S-0020', number: '7.3', title: 'Adding to a list', findings: [finding({ by: 'Pat', on: '2026-12-01', committed: true })] }),
    ],
  }],
};
const changes = (over: Partial<Changes> = {}): Changes => ({
  doc: 'kavita-fsd', mapId: 'ab12cd34', unsavedAnswers: 0, files: [], branch: 'main', user: 'Pat', draft: null, aiScripts: true,
  words: { own: 0, toPlace: [], toDraft: 0, sections: [] }, ...over,
});

describe('Home (D705)', () => {
  it('lists what waits on the PM, each opening where it is', () => {
    const items = openItems(map, changes({ unsavedAnswers: 2, files: ['specs/fsd/kavita-fsd/rulings.yaml'] }));
    expect(items.map((i) => [i.tag, i.text, i.href])).toEqual([
      ['ruling-needed', '7.2 Reading list details: The FSD and the app disagree.', '/truth-map?doc=kavita-fsd&filter=ruling&open=S-0019'],
      ['words-needed', "7.1 Reading lists screen: a kept finding still needs the PM's words of what it should do.", '/truth-map?doc=kavita-fsd&filter=words&open=S-0018'],
      ['unsaved', '2 answers are written but not saved yet.', '/save?doc=kavita-fsd'],
    ]);
  });

  it('lists the latest answers, newest first', () => {
    expect(latestAnswers(map).map((a) => [a.f.by, a.where])).toEqual([['Pat', '7.3 Adding to a list'], ['Planter PM', '7.2 Reading list details']]);
  });

  it('says where things stand in one line, then the open items with Open', () => {
    render(<HomeView project="Kavita" states={[{ id: 'kavita-fsd', title: 'Kavita FSD', map, changes: changes(), error: null }]} />);
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Home');
    expect(screen.getByText(/Kavita's FSD: 11 of 23 sections are settled\./)).toBeTruthy();
    const open = screen.getByRole('link', { name: /Open: 7.2 Reading list details/ });
    expect(open.getAttribute('href')).toBe('/truth-map?doc=kavita-fsd&filter=ruling&open=S-0019');
    const latest = screen.getByRole('heading', { name: 'Latest answers' }).parentElement!;
    expect(within(latest).getByText('the app is right')).toBeTruthy();
  });

  it('says plainly when nothing waits', () => {
    const calm = { ...map, waiting: [], chapters: [{ ...map.chapters[0], rows: [map.chapters[0].rows[2]] }] };
    render(<HomeView project="Kavita" states={[{ id: 'kavita-fsd', title: 'Kavita FSD', map: calm, changes: changes(), error: null }]} />);
    expect(screen.getByText(/Nothing waits on you\./)).toBeTruthy();
    expect(screen.queryByRole('heading', { name: 'Waiting on you' })).toBeNull();
  });
});
