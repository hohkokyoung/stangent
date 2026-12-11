import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
// IBM Plex, bundled with the pages: the dashboard runs on this machine and loads nothing from the web (D665).
import '@fontsource/ibm-plex-sans/400.css';
import '@fontsource/ibm-plex-sans/500.css';
import '@fontsource/ibm-plex-sans/600.css';
import '@fontsource/ibm-plex-sans/700.css';
import '@fontsource/ibm-plex-mono/400.css';
import './styles.css';
import { App } from './App';
import { followTheme } from './theme';

followTheme();
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
