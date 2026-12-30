import { fileURLToPath } from "node:url";
import babel from "@rolldown/plugin-babel";
import tailwindcss from "@tailwindcss/vite";
import react, { reactCompilerPreset } from "@vitejs/plugin-react";
import { playwright } from "@vitest/browser-playwright";
import { defineConfig } from "vitest/config";
import { simulatedDeskHub } from "./browser/simulatedDeskHub";

const deskKit = fileURLToPath(new URL("./packages/desk-kit/src", import.meta.url));

export default defineConfig({
  plugins: [react(), babel({ presets: [reactCompilerPreset()] }), tailwindcss(), simulatedDeskHub],
  resolve: { alias: { "@pricing/desk-kit": deskKit, "@": deskKit } },
  optimizeDeps: {
    entries: ["browser/**/*.{ts,tsx}", "packages/desk-kit/src/realtime/hubWorker.ts"],
    include: [
      "react/compiler-runtime",
      "react/jsx-dev-runtime",
      "react-dom/client",
      "react-error-boundary",
      "web-vitals",
    ],
  },
  test: {
    globals: true,
    include: ["browser/**/*.test.{ts,tsx}"],
    setupFiles: ["./browser/setup.ts"],
    browser: {
      enabled: true,
      headless: true,
      screenshotFailures: false,
      provider: playwright(),
      viewport: { width: 1280, height: 720 },
      instances: [{ browser: "chromium" }, { browser: "webkit" }],
    },
  },
});
