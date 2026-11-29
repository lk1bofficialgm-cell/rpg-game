import { defineConfig } from 'vite';

// Relative paths so the built game works from any folder or host.
export default defineConfig({
  base: './',
  build: { chunkSizeWarningLimit: 2000 },
});
