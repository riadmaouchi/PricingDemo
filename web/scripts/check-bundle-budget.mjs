import { readFileSync } from "node:fs";
import { join } from "node:path";
import { gzipSync } from "node:zlib";

const [distDirectory = "dist", budgetFile = "bundle-budget.json"] = process.argv.slice(2);
const budget = JSON.parse(readFileSync(budgetFile, "utf8"));
const manifest = JSON.parse(readFileSync(join(distDirectory, ".vite", "manifest.json"), "utf8"));

const gzippedKilobytes = (file) => gzipSync(readFileSync(join(distDirectory, file))).length / 1024;
const entry = Object.values(manifest).find((chunk) => chunk.isEntry);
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
visit(Object.keys(manifest).find((key) => manifest[key] === entry));
const startupKilobytes = [...startup].reduce((total, file) => total + gzippedKilobytes(file), 0);
const largestLazyChunk = Object.values(manifest)
  .filter((chunk) => chunk.file.endsWith(".js") && !startup.has(chunk.file))
  .map((chunk) => ({ file: chunk.file, kilobytes: gzippedKilobytes(chunk.file) }))
  .sort((left, right) => right.kilobytes - left.kilobytes)[0];

const failures = [];
if (startupKilobytes > budget.startupJavaScriptGzipKilobytes) {
  failures.push(
    `startup JavaScript ${startupKilobytes.toFixed(1)} KB gzip exceeds ${budget.startupJavaScriptGzipKilobytes} KB (${[...startup].join(", ")})`,
  );
}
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
  `startup JavaScript ${startupKilobytes.toFixed(1)} KB gzip (budget ${budget.startupJavaScriptGzipKilobytes}), largest lazy chunk ${largestLazyChunk?.file} ${largestLazyChunk?.kilobytes.toFixed(1)} KB (budget ${budget.largestLazyChunkGzipKilobytes})\n`,
);
