import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  base: './',
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    sourcemap: false,
    // The only runtime is the evergreen Chromium inside WebView2, so ship modern syntax untranspiled.
    target: 'chrome120',
    cssTarget: 'chrome120',
  },
  server: {
    port: 5179,
    strictPort: true,
  },
});
