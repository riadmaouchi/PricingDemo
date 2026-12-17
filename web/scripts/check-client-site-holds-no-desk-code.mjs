import { readFileSync } from "node:fs";
import { join } from "node:path";

const [distDirectory = "dist", clientPage = "client.html"] = process.argv.slice(2);
const manifest = JSON.parse(readFileSync(join(distDirectory, ".vite", "manifest.json"), "utf8"));

const deskOnlyMarkers = [
  "WatchBlotter",
  "PriceManually",
  "AdjustAutomaticPricing",
  "ShiftVolatility",
  "HaltQuoting",
  "ResumeQuoting",
  "DescribeDesk",
  "ChangeDeskVolatilityMarks",
  "DescribeDeskVolatilityMarks",
  "DescribePricingInputs",
  "/api/positions",
  "/api/request-history",
];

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
if (!manifest[clientPage]?.isEntry) {
  process.stderr.write(`no entry ${clientPage} in the build\n`);
  process.exit(1);
}
visit(clientPage);

const leaks = [...reachable]
  .map((key) => manifest[key].file)
  .filter((file) => file.endsWith(".js"))
  .flatMap((file) => {
    const code = readFileSync(join(distDirectory, file), "utf8");
    return deskOnlyMarkers.filter((marker) => code.includes(marker)).map((marker) => `${file}: ${marker}`);
  });
if (leaks.length > 0) {
  process.stderr.write(`the client site reaches desk-only code:\n${leaks.join("\n")}\n`);
  process.exit(1);
}
process.stdout.write(`client site: ${reachable.size} chunks reachable, no desk-only code\n`);
