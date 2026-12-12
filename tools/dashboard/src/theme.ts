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

export function followTheme(): void {
  const media = matchMedia('(prefers-color-scheme: dark)');
  const apply = () => {
    const dark = chosenTheme() === 'dark' || (chosenTheme() === null && media.matches);
    document.documentElement.setAttribute('data-theme', dark ? 'dark' : 'light');
  };
  apply();
  media.addEventListener('change', apply);
}
