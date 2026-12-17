import { readFileSync } from "node:fs";
import { join } from "node:path";
import { gzipSync } from "node:zlib";
import { budgetFailures, entryOf, startupFilesOf } from "./bundleManifest.mjs";

const [distDirectory = "dist", budgetFile = "bundle-budget.json"] = process.argv.slice(2);
const budget = JSON.parse(readFileSync(budgetFile, "utf8"));
const manifest = JSON.parse(readFileSync(join(distDirectory, ".vite", "manifest.json"), "utf8"));
const gzippedKilobytes = (file) => gzipSync(readFileSync(join(distDirectory, file))).length / 1024;

const startupKilobytes = {};
const everyStartupFile = new Set();
for (const page of Object.keys(budget.startupJavaScriptGzipKilobytes)) {
  const entry = entryOf(manifest, page);
  if (entry) {
    const startup = startupFilesOf(manifest, entry);
    for (const file of startup) {
      everyStartupFile.add(file);
    }
    startupKilobytes[page] = [...startup].reduce((total, file) => total + gzippedKilobytes(file), 0);
  }
}
const largestLazyChunk = Object.values(manifest)
  .filter((chunk) => chunk.file.endsWith(".js") && !everyStartupFile.has(chunk.file))
  .map((chunk) => ({ file: chunk.file, kilobytes: gzippedKilobytes(chunk.file) }))
  .sort((left, right) => right.kilobytes - left.kilobytes)[0];
const failures = budgetFailures(
  startupKilobytes,
  budget.startupJavaScriptGzipKilobytes,
  largestLazyChunk,
  budget.largestLazyChunkGzipKilobytes,
);
if (failures.length > 0) {
  process.stderr.write(`${failures.join("\n")}\n`);
  process.exit(1);
}
for (const [page, kilobytes] of Object.entries(startupKilobytes)) {
  process.stdout.write(
    `${page} startup JavaScript ${kilobytes.toFixed(1)} KB gzip (budget ${budget.startupJavaScriptGzipKilobytes[page]})\n`,
  );
}
process.stdout.write(
  `largest lazy chunk ${largestLazyChunk?.file} ${largestLazyChunk?.kilobytes.toFixed(1)} KB (budget ${budget.largestLazyChunkGzipKilobytes})\n`,
);
