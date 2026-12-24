import { existsSync, readFileSync } from "node:fs";
import { missingNativePackages } from "./nativePackages.mjs";

const { packages } = JSON.parse(readFileSync("package-lock.json", "utf8"));
const libcOfLinux = () => (process.report.getReport().header.glibcVersionRuntime ? "glibc" : "musl");
const machine = {
  os: process.platform,
  cpu: process.arch,
  libc: process.platform === "linux" ? libcOfLinux() : null,
};
const missing = missingNativePackages(packages, machine, (path) => existsSync(path));

if (missing.length > 0) {
  process.stderr.write(`npm left out native packages of this machine without an error: ${missing.join(", ")}\n`);
  process.exit(1);
}
process.stdout.write(`every native package of ${machine.os} ${machine.cpu} is installed\n`);
