import { defineConfig } from 'vite';

// Relative paths so the built game works from any folder or host.
export default defineConfig({
  base: './',
  // es2022: the engine picks WebGPU or WebGL with a top-level await before the game starts
  build: { chunkSizeWarningLimit: 2000, target: 'es2022' },
});
