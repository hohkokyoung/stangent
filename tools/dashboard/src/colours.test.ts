// D672: the dashboard uses design/tokens.css's colours through var(--…) and writes none of its own. This fails on a
// colour written anywhere in the dashboard's files: hex, rgb(), hsl(), oklch() and the like, or a CSS colour name.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

const root = join(import.meta.dirname, '..');

function files(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) return files(path);
    return /\.(tsx?|css|html)$/.test(name) && !/\.test\.tsx?$/.test(name) ? [path] : [];
  });
}

const functions = /\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color|color-mix)\(/i;
const hex = /#[0-9a-f]{3,8}\b/i;
// CSS colour names as values (after a colon, in a fill/stroke attribute, or in a style string); not words in prose.
const names =
  /(?::|=\s*["'{]|,)\s*["']?(?:white|black|red|green|blue|gray|grey|silver|navy|teal|orange|purple|yellow|maroon|olive|lime|aqua|fuchsia|pink|brown|gold|ivory|beige|tan|coral|salmon|crimson|indigo|violet|cyan|magenta|whitesmoke|gainsboro|lightgray|lightgrey|darkgray|darkgrey|dimgray|dimgrey|slategray|slategrey)\b/i;

function offences(text: string): string[] {
  // Comments may name a colour (as tokens.css's notes do); code may not.
  const code = text.replace(/\/\*[\s\S]*?\*\//g, '').replace(/<!--[\s\S]*?-->/g, '').replace(/^\s*\/\/.*$/gm, '');
  return code.split('\n').filter((line) => functions.test(line) || hex.test(line) || names.test(line));
}

describe('no colour outside design/tokens.css (D672)', () => {
  const checked = [join(root, 'index.html'), ...files(join(root, 'src'))];

  it('checks the dashboard files', () => {
    expect(checked.length).toBeGreaterThan(5);
  });

  for (const path of checked)
    it(relative(root, path), () => {
      expect(offences(readFileSync(path, 'utf8'))).toEqual([]);
    });

  it('catches a written colour', () => {
    expect(offences('.a { color: #0c54a0; }')).toHaveLength(1);
    expect(offences('.a { background: rgb(1, 2, 3); }')).toHaveLength(1);
    expect(offences('<path stroke="white" />')).toHaveLength(1);
    expect(offences('.a { color: var(--accent); background: transparent; fill: currentColor; }')).toEqual([]);
  });

  it('links /tokens.css before any other style', () => {
    const html = readFileSync(join(root, 'index.html'), 'utf8');
    const first = html.match(/<link[^>]+rel="stylesheet"[^>]*>/);
    expect(first?.[0]).toContain('href="/tokens.css"');
  });
});
