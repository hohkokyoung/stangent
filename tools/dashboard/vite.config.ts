/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// `npm run dev` serves the pages with hot reload and sends /api and /tokens.css to a running `stangent dashboard`:
// STANGENT_URL=http://127.0.0.1:<port> npm run dev
const api = process.env.STANGENT_URL ?? 'http://127.0.0.1:5199';
// The server takes writes only from its own address (D705), so the proxy speaks as it.
const target = { target: api, headers: { origin: api } };

export default defineConfig({
  plugins: [react()],
  build: { outDir: 'dist', emptyOutDir: true },
  server: { proxy: { '/api': target, '/tokens.css': target } },
  test: { environment: 'jsdom' },
});
