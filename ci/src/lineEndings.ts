import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";

const binaryExtensions = new Set([".png", ".jpg", ".jpeg", ".gif", ".ico", ".icns", ".webp", ".woff", ".woff2", ".ttf", ".pdf", ".zip", ".tgz", ".gz"]);
const directoriesNeverScanned = new Set([".git", "node_modules", "bin", "obj"]);

export function isBinaryPath(path: string): boolean {
  const extension = path.slice(path.lastIndexOf(".")).toLowerCase();
  return path.includes(".") && binaryExtensions.has(extension);
}

export function carriesCarriageReturn(content: Buffer): boolean {
  return content.includes(0x0d);
}

export function filesWithCarriageReturns(root: string): string[] {
  const found: string[] = [];
  const visit = (directory: string) => {
    for (const entry of readdirSync(directory, { withFileTypes: true })) {
      const path = join(directory, entry.name);
      if (entry.isDirectory() && !directoriesNeverScanned.has(entry.name)) {
        visit(path);
      } else if (entry.isFile() && !isBinaryPath(entry.name) && carriesCarriageReturn(readFileSync(path))) {
        found.push(relative(root, path));
      }
    }
  };
  visit(root);
  return found.sort((left, right) => left.localeCompare(right));
}

export function lineEndingsVerdict(files: readonly string[]): { passed: boolean; report: string } {
  return files.length === 0
    ? { passed: true, report: "every text file ends its lines with LF" }
    : { passed: false, report: `carriage returns found (a Windows checkout without .gitattributes?), convert to LF:\n${files.join("\n")}` };
}
