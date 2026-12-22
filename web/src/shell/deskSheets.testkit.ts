import { readdirSync } from "node:fs";
import { join } from "node:path";

export const deskSourceRoot = join(process.cwd(), "src");

export function deskStyleSheetsUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return entry.name === "ui" ? [] : deskStyleSheetsUnder(path);
    }
    return entry.name.endsWith(".css") ? [path] : [];
  });
}
