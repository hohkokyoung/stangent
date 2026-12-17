// D780: a class a page uses has a style. `.sections` was deleted with the Home page while the Save page still used it, and its
// headings stood on their boxes for days. A name kept only to find an element by is listed here, on purpose.
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const src = import.meta.dirname;
const unstyled = ['area-row', 'area-view', 'gap-line', 'part-lines', 'ruling-item', 'side-app', 'side-fsd'];

/** The classes written out in a page: className="…", and the strings of a className={…} that picks between some. */
function used(code: string): string[] {
  const plain = [...code.matchAll(/className="([^"]+)"/g)].map((m) => m[1]);
  const picked = [...code.matchAll(/className=\{([^{}]+)\}/g)].flatMap((m) => [...m[1].matchAll(/(?:[?:]\s*)'([^']+)'/g)].map((x) => x[1]));
  return [...plain, ...picked].flatMap((c) => c.split(/\s+/)).filter(Boolean);
}

describe('every class a page uses has a style (D780)', () => {
  const css = readFileSync(join(src, 'styles.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');
  const styled = new Set([...css.matchAll(/\.([a-zA-Z][\w-]*)/g)].map((m) => m[1]));
  const pages = readdirSync(src).filter((f) => f.endsWith('.tsx') && !f.includes('.test.'));

  it('finds the classes', () => {
    expect(used(`<p className="note a" /><p className={open ? 'chevron open' : 'chevron'} />`)).toEqual(['note', 'a', 'chevron', 'open', 'chevron']);
  });

  for (const page of pages)
    it(page, () => {
      const missing = used(readFileSync(join(src, page), 'utf8')).filter((c) => !styled.has(c) && !unstyled.includes(c));
      expect([...new Set(missing)]).toEqual([]);
    });

  // D786: the browser's own list looks different in each browser, and can't be styled in all of them.
  it('has no drop-down of the browser\'s own: every one is Select', () => {
    expect(pages.filter((f) => /<select\b/.test(readFileSync(join(src, f), 'utf8')))).toEqual([]);
  });
});
