import { defineConfig } from "vitest/config";

// Tauri expects a fixed port in development and the build in dist/.
export default defineConfig({
  clearScreen: false,
  server: { port: 1420, strictPort: true, host: "127.0.0.1" },
  build: { target: "es2022", outDir: "dist", emptyOutDir: true },
  test: { include: ["tests/**/*.test.ts"] },
});
