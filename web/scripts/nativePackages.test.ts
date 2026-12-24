import { missingNativePackages } from "./nativePackages.mjs";

const packages = {
  "node_modules/react": {},
  "node_modules/fsevents": { optional: true, os: ["darwin"] },
  "node_modules/@emnapi/core": { optional: true },
  "node_modules/@rolldown/binding-linux-x64-gnu": { optional: true, os: ["linux"], cpu: ["x64"], libc: ["glibc"] },
  "node_modules/@rolldown/binding-linux-x64-musl": { optional: true, os: ["linux"], cpu: ["x64"], libc: ["musl"] },
  "node_modules/@rolldown/binding-darwin-arm64": { optional: true, os: ["darwin"], cpu: ["arm64"] },
};
const nothingInstalled = () => false;

describe("native packages npm may leave out without an error", () => {
  it("names those of the machine that are missing, and only those", () => {
    expect(missingNativePackages(packages, { os: "linux", cpu: "x64", libc: "glibc" }, nothingInstalled)).toEqual([
      "node_modules/@rolldown/binding-linux-x64-gnu",
    ]);
    expect(missingNativePackages(packages, { os: "linux", cpu: "x64", libc: "musl" }, nothingInstalled)).toEqual([
      "node_modules/@rolldown/binding-linux-x64-musl",
    ]);
    expect(missingNativePackages(packages, { os: "darwin", cpu: "arm64", libc: null }, nothingInstalled)).toEqual([
      "node_modules/fsevents",
      "node_modules/@rolldown/binding-darwin-arm64",
    ]);
  });

  it("finds nothing once they are installed, and respects a system a package refuses", () => {
    expect(missingNativePackages(packages, { os: "linux", cpu: "x64", libc: "glibc" }, () => true)).toEqual([]);
    const refusesWindows = { "node_modules/unix-only": { optional: true, os: ["!win32"] } };
    expect(missingNativePackages(refusesWindows, { os: "win32", cpu: "x64", libc: null }, nothingInstalled)).toEqual(
      [],
    );
    expect(missingNativePackages(refusesWindows, { os: "linux", cpu: "x64", libc: "musl" }, nothingInstalled)).toEqual([
      "node_modules/unix-only",
    ]);
  });
});
