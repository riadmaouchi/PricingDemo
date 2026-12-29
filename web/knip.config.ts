import type { KnipConfig } from "knip";

const cssImports = (text: string) => [...text.matchAll(/(?<=@)import[^;]+/g)].join("\n");

const config: KnipConfig = {
  ignoreBinaries: ["kubectl"],
  workspaces: {
    ".": {
      entry: [
        "scripts/*.mjs",
        "e2e/**/*.ts",
        "bench/**/*.ts",
        "load/deskTraders.ts",
        "load/deskBacktests.ts",
        "load/deskAssistant.ts",
        "load/*.test.ts",
        "playwright.bench.config.ts",
        "playwright.stories.config.ts",
        "playwright.screens.config.ts",
        "stories-visual/**/*.ts",
        "site-screens/**/*.ts",
        "integration/**/*.test.tsx",
        "browser/**/*.test.{ts,tsx}",
        "testSetup*.ts",
      ],
      project: [
        "scripts/**/*.mjs",
        "e2e/**/*.ts",
        "stories-visual/**/*.ts",
        "site-screens/**/*.ts",
        "bench/**/*.ts",
        "load/**/*.ts",
        "integration/**/*.ts{,x}",
        "browser/**/*.ts{,x}",
        "testSetup*.ts",
      ],
      ignoreDependencies: [/^k6(\/|$)/],
    },
    "packages/desk-kit": {
      project: ["src/**/*.{ts,tsx,css}"],
    },
    "apps/client": {
      project: ["src/**/*.{ts,tsx,css}"],
    },
    "apps/cockpit": {
      project: ["src/**/*.{ts,tsx,css}"],
    },
    "apps/exploration": {
      project: ["src/**/*.{ts,tsx,css}"],
    },
  },
  ignoreExportsUsedInFile: true,
  ignoreIssues: { "packages/desk-kit/src/components/ui/**": ["exports", "types"] },
  compilers: { css: cssImports },
};

export default config;
