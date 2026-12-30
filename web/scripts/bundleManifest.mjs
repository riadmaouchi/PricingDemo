export function entryOf(manifest, page) {
  return manifest[page]?.isEntry || manifest[page]?.isDynamicEntry ? page : undefined;
}

export function startupFilesOf(manifest, entryKey) {
  const startup = new Set();
  const visit = (key) => {
    const chunk = manifest[key];
    if (!chunk || startup.has(chunk.file)) {
      return;
    }
    startup.add(chunk.file);
    for (const imported of chunk.imports ?? []) {
      visit(imported);
    }
  };
  visit(entryKey);
  return startup;
}

export function reachableFilesOf(manifest, entryKey) {
  const reachable = new Set();
  const visit = (key) => {
    const chunk = manifest[key];
    if (!chunk || reachable.has(key)) {
      return;
    }
    reachable.add(key);
    for (const imported of [...(chunk.imports ?? []), ...(chunk.dynamicImports ?? [])]) {
      visit(imported);
    }
  };
  visit(entryKey);
  return [...reachable].map((key) => manifest[key].file);
}

export const deskOnlyMarkers = [
  "WatchBlotter",
  "PriceManually",
  "AdjustAutomaticPricing",
  "ShiftVolatility",
  "HaltQuoting",
  "ResumeQuoting",
  "DescribeDesk",
  "ChangeDeskVolatilityMarks",
  "DescribeDeskVolatilityMarks",
  "DescribeHeldDeskMarks",
  "DescribePricingInputs",
  "DescribeOptionRoute",
  "ValueSheetRows",
  "/bff/pricing-sheets",
  "/bff/handover-notes",
  "/api/positions",
];

export function deskCodeIn(files, codeOf) {
  return files
    .filter((file) => file.endsWith(".js"))
    .flatMap((file) => {
      const code = codeOf(file);
      return deskOnlyMarkers.filter((marker) => code.includes(marker)).map((marker) => `${file}: ${marker}`);
    });
}

export function budgetFailures(startupKilobytesByPage, startupBudgetByPage, largestLazyChunk, lazyBudget) {
  const failures = Object.entries(startupBudgetByPage)
    .filter(([page, budget]) => (startupKilobytesByPage[page] ?? Number.POSITIVE_INFINITY) > budget)
    .map(([page, budget]) =>
      page in startupKilobytesByPage
        ? `${page} startup JavaScript ${startupKilobytesByPage[page].toFixed(1)} KB gzip exceeds ${budget} KB`
        : `no entry ${page} in the build`,
    );
  if (largestLazyChunk && largestLazyChunk.kilobytes > lazyBudget) {
    failures.push(
      `lazy chunk ${largestLazyChunk.file} ${largestLazyChunk.kilobytes.toFixed(1)} KB gzip exceeds ${lazyBudget} KB`,
    );
  }
  return failures;
}
