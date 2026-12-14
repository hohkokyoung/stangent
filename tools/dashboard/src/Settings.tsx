import { useState } from 'react';
import { applyTheme, chosenTheme, themeKey } from './theme';

type Choice = 'system' | 'light' | 'dark';

/** DESIGN.md (D672): the theme switch in Settings: System (the default), Light, Dark, kept in this browser. */
export function SettingsPage() {
  const [theme, setTheme] = useState<Choice>(chosenTheme() ?? 'system');
  const pick = (t: Choice) => {
    try {
      if (t === 'system') localStorage.removeItem(themeKey);
      else localStorage.setItem(themeKey, t);
    } catch { /* a browser that keeps nothing still shows the choice until the page closes */ }
    setTheme(t);
    applyTheme();
  };
  return (
    <div className="page">
      <header className="page-header">
        <h1>Settings</h1>
        <p className="subtitle">Kept in this browser only.</p>
      </header>
      <fieldset className="setting">
        <legend>Theme</legend>
        {([['system', 'Same as this computer'], ['light', 'Light'], ['dark', 'Dark']] as [Choice, string][]).map(([t, label]) => (
          <label key={t} className="setting-choice">
            <input type="radio" name="theme" value={t} checked={theme === t} onChange={() => pick(t)} />
            {label}
          </label>
        ))}
      </fieldset>
    </div>
  );
}
