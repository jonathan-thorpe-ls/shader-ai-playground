import { defineConfig } from "vitest/config";

// Tauri expects a fixed port in development and the build in dist/.
export default defineConfig({
  clearScreen: false,
  // The catalogue of graph nodes is read from Link/Specs, beside the code (Phase 4).
  server: { port: 1420, strictPort: true, host: "127.0.0.1", fs: { allow: [".", "../../Specs"] } },
  build: { target: "es2022", outDir: "dist", emptyOutDir: true },
  test: { include: ["tests/**/*.test.ts"] },
});
