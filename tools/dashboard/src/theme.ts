// D672: data-theme on <html> from the person's choice, else the system's scheme. index.html sets it before the first
// paint; this keeps it in step when the system changes and nobody has chosen.
export const themeKey = 'stangent.theme';

export function chosenTheme(): 'light' | 'dark' | null {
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
