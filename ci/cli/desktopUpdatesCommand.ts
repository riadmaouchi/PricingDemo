import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { desktopUpdatesOf } from "../src/desktopUpdates.ts";

const [directory, tag, repository] = process.argv.slice(2);
if (!directory || !tag || !repository) {
  throw new Error("usage: node ci/cli/desktopUpdatesCommand.ts <directory of the installers> <tag> <repository>");
}
const signatureExtension = ".sig";
const signatures = new Map(
  readdirSync(directory)
    .filter((name) => name.endsWith(signatureExtension))
    .map((name) => [name.slice(0, -signatureExtension.length), readFileSync(join(directory, name), "utf8")]),
);
if (signatures.size === 0) {
  process.stdout.write("No update key signed these installers: no update is announced\n");
} else {
  writeFileSync(join(directory, "desktop-updates.json"), `${JSON.stringify(desktopUpdatesOf(tag, new Date(), repository, signatures), null, 2)}\n`);
  process.stdout.write(`Update ${tag} announced from ${[...signatures.keys()].join(", ")}\n`);
}
