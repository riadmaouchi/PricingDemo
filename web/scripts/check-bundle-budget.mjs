import { readFileSync } from "node:fs";
import { join } from "node:path";
import { gzipSync } from "node:zlib";

const [distDirectory = "dist", budgetFile = "bundle-budget.json"] = process.argv.slice(2);
const budget = JSON.parse(readFileSync(budgetFile, "utf8"));
const manifest = JSON.parse(readFileSync(join(distDirectory, ".vite", "manifest.json"), "utf8"));

const gzippedKilobytes = (file) => gzipSync(readFileSync(join(distDirectory, file))).length / 1024;

function startupFilesOf(entryKey) {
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

const failures = [];
const reports = [];
const everyStartupFile = new Set();
for (const [page, entryBudget] of Object.entries(budget.startupJavaScriptGzipKilobytes)) {
  const entryKey = Object.keys(manifest).find((key) => manifest[key].isEntry && key === page);
  if (!entryKey) {
    failures.push(`no entry ${page} in the build`);
    continue;
  }
  const startup = startupFilesOf(entryKey);
  for (const file of startup) {
    everyStartupFile.add(file);
  }
  const kilobytes = [...startup].reduce((total, file) => total + gzippedKilobytes(file), 0);
  reports.push(`${page} startup JavaScript ${kilobytes.toFixed(1)} KB gzip (budget ${entryBudget})`);
  if (kilobytes > entryBudget) {
    failures.push(
      `${page} startup JavaScript ${kilobytes.toFixed(1)} KB gzip exceeds ${entryBudget} KB (${[...startup].join(", ")})`,
    );
  }
}
const largestLazyChunk = Object.values(manifest)
  .filter((chunk) => chunk.file.endsWith(".js") && !everyStartupFile.has(chunk.file))
  .map((chunk) => ({ file: chunk.file, kilobytes: gzippedKilobytes(chunk.file) }))
  .sort((left, right) => right.kilobytes - left.kilobytes)[0];
if (largestLazyChunk && largestLazyChunk.kilobytes > budget.largestLazyChunkGzipKilobytes) {
  failures.push(
    `lazy chunk ${largestLazyChunk.file} ${largestLazyChunk.kilobytes.toFixed(1)} KB gzip exceeds ${budget.largestLazyChunkGzipKilobytes} KB`,
  );
}
if (failures.length > 0) {
  process.stderr.write(`${failures.join("\n")}\n`);
  process.exit(1);
}
process.stdout.write(
  `${reports.join("\n")}\nlargest lazy chunk ${largestLazyChunk?.file} ${largestLazyChunk?.kilobytes.toFixed(1)} KB (budget ${budget.largestLazyChunkGzipKilobytes})\n`,
);
