import { readdirSync } from "node:fs";
import { join } from "node:path";

export const deskRoot = process.cwd();
export const deskKitRoot = join(deskRoot, "packages", "desk-kit", "src");
export const deskSourceRoots = [
  "packages/desk-kit/src",
  "apps/client/src",
  "apps/cockpit/src",
  "apps/exploration/src",
].map((sources) => join(deskRoot, sources));

export function deskStyleSheetsUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return entry.name === "ui" ? [] : deskStyleSheetsUnder(path);
    }
    return entry.name.endsWith(".css") ? [path] : [];
  });
}

export function deskStyleSheets(): string[] {
  return deskSourceRoots.flatMap(deskStyleSheetsUnder);
}
