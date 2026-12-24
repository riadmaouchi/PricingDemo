const modulesTheDeskMayLoadLater = import.meta.glob([
  "../apps/*/src/*/**/*.tsx",
  "../packages/desk-kit/src/**/*.tsx",
  "../packages/desk-kit/src/realtime/hubBuilders.ts",
  "!**/*.{test,testkit,stories}.tsx",
]);

const longestFirstLoadInMilliseconds = 60_000;

export function loadEveryLazyModuleBeforeTheTests(): void {
  beforeAll(async () => {
    const loaded = await Promise.all(Object.values(modulesTheDeskMayLoadLater).map((load) => load()));
    expect(loaded.length).toBeGreaterThan(50);
  }, longestFirstLoadInMilliseconds);
}
