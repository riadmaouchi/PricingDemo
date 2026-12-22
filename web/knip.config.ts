import type { KnipConfig } from "knip";

const cssImports = (text: string) => [...text.matchAll(/(?<=@)import[^;]+/g)].join("\n");

const config: KnipConfig = {
  entry: [
    "scripts/*.mjs",
    "e2e/**/*.ts",
    "bench/**/*.ts",
    "load/deskTraders.ts",
    "load/*.test.ts",
    "playwright.bench.config.ts",
    "playwright.stories.config.ts",
    "playwright.screens.config.ts",
    "stories-visual/**/*.ts",
    "site-screens/**/*.ts",
  ],
  project: [
    "src/**/*.{ts,tsx,css}",
    "scripts/**/*.mjs",
    "e2e/**/*.ts",
    "stories-visual/**/*.ts",
    "site-screens/**/*.ts",
    "bench/**/*.ts",
    "load/**/*.ts",
  ],
  ignoreDependencies: [/^k6(\/|$)/],
  ignoreExportsUsedInFile: true,
  ignoreIssues: { "src/components/ui/**": ["exports", "types"] },
  compilers: { css: cssImports },
};

export default config;
