// D672: data-theme on <html> from the person's choice, else the system's scheme. index.html sets it before the first
// paint; this keeps it in step when the system changes and nobody has chosen.
export const themeKey = 'stangent.theme';

const inCookie = () => new RegExp(`(?:^|; )${themeKey.replace('.', '\\.')}=(light|dark|system)`).exec(document.cookie)?.[1];

/** D795: in a cookie too, as each project answers on its own port and only a cookie is shared between them. */
export function keepTheme(t: 'system' | 'light' | 'dark'): void {
  try {
    document.cookie = `${themeKey}=${t}; path=/; max-age=31536000; samesite=strict`;
    if (t === 'system') localStorage.removeItem(themeKey);
    else localStorage.setItem(themeKey, t);
  } catch { /* a browser that keeps nothing still shows the choice until the page closes */ }
}

export function chosenTheme(): 'light' | 'dark' | null {
  const c = inCookie();
  if (c) return c === 'system' ? null : (c as 'light' | 'dark');
  try {
    const v = localStorage.getItem(themeKey);
    return v === 'light' || v === 'dark' ? v : null;
  } catch {
    return null;
  }
}

/** Sets data-theme from the choice now (Settings calls it when the PM picks one). */
export function applyTheme(): void {
  const dark = chosenTheme() === 'dark' || (chosenTheme() === null && matchMedia('(prefers-color-scheme: dark)').matches);
  document.documentElement.setAttribute('data-theme', dark ? 'dark' : 'light');
}

export function followTheme(): void {
  applyTheme();
  matchMedia('(prefers-color-scheme: dark)').addEventListener('change', applyTheme);
}
