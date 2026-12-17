import { readFileSync } from "node:fs";
import { join } from "node:path";
import { deskCodeIn, entryOf, reachableFilesOf } from "./bundleManifest.mjs";

const [distDirectory = "dist", clientPage = "client.html"] = process.argv.slice(2);
const manifest = JSON.parse(readFileSync(join(distDirectory, ".vite", "manifest.json"), "utf8"));
const entry = entryOf(manifest, clientPage);
if (!entry) {
  process.stderr.write(`no entry ${clientPage} in the build\n`);
  process.exit(1);
}
const files = reachableFilesOf(manifest, entry);
const leaks = deskCodeIn(files, (file) => readFileSync(join(distDirectory, file), "utf8"));
if (leaks.length > 0) {
  process.stderr.write(`the client site reaches desk-only code:\n${leaks.join("\n")}\n`);
  process.exit(1);
}
process.stdout.write(`client site: ${files.length} chunks reachable, no desk-only code\n`);
