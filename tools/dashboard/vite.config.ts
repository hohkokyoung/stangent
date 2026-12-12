/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// `npm run dev` serves the pages with hot reload and sends /api and /tokens.css to a running `stangent dashboard`:
// STANGENT_URL=http://127.0.0.1:<port> npm run dev
const api = process.env.STANGENT_URL ?? 'http://127.0.0.1:5199';

export default defineConfig({
  plugins: [react()],
  build: { outDir: 'dist', emptyOutDir: true },
  server: { proxy: { '/api': api, '/tokens.css': api } },
  test: { environment: 'jsdom' },
});
