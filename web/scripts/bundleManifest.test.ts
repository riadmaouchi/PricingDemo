import { budgetFailures, deskCodeIn, entryOf, reachableFilesOf, startupFilesOf } from "./bundleManifest.mjs";

const manifest = {
  "index.html": {
    file: "assets/cockpit.js",
    isEntry: true,
    imports: ["_react.js"],
    dynamicImports: ["src/QuoteBlotter.tsx"],
  },
  "client.html": {
    file: "assets/client.js",
    isEntry: true,
    imports: ["_react.js", "_shared.js"],
    dynamicImports: ["src/Markets.tsx"],
  },
  "_react.js": { file: "assets/react.js" },
  "_shared.js": { file: "assets/shared.js", imports: ["_react.js"] },
  "src/Markets.tsx": { file: "assets/markets.js", imports: ["_shared.js"], dynamicImports: ["src/Grid.tsx"] },
  "src/Grid.tsx": { file: "assets/grid.js" },
  "src/QuoteBlotter.tsx": { file: "assets/blotter.js" },
  "style.css": { file: "assets/style.css" },
};

describe("bundle manifest", () => {
  it("finds a page only when the build made it an entry, a page loaded on demand included", () => {
    expect(entryOf(manifest, "client.html")).toBe("client.html");
    expect(
      entryOf(
        { ...manifest, "src/Markets.tsx": { file: "assets/markets.js", isDynamicEntry: true } },
        "src/Markets.tsx",
      ),
    ).toBe("src/Markets.tsx");
    expect(entryOf(manifest, "src/Markets.tsx")).toBeUndefined();
    expect(entryOf(manifest, "_react.js")).toBeUndefined();
    expect(entryOf(manifest, "missing.html")).toBeUndefined();
  });

  it("loads at startup the static imports only, each file once", () => {
    expect([...startupFilesOf(manifest, "client.html")]).toEqual([
      "assets/client.js",
      "assets/react.js",
      "assets/shared.js",
    ]);
    expect([...startupFilesOf(manifest, "unknown")]).toEqual([]);
  });

  it("reaches lazy chunks too, however deep, and never the chunks of another page", () => {
    expect(reachableFilesOf(manifest, "client.html")).toEqual([
      "assets/client.js",
      "assets/react.js",
      "assets/shared.js",
      "assets/markets.js",
      "assets/grid.js",
    ]);
    expect(reachableFilesOf(manifest, "client.html")).not.toContain("assets/blotter.js");
  });

  it("names each desk-only hub method or route found in a script, and reads no style sheet", () => {
    const code: Record<string, string> = {
      "assets/client.js": 'invoke("RequestStream")',
      "assets/blotter.js": 'stream("WatchBlotter"); invoke("HaltQuoting"); fetch("/api/positions")',
    };
    const read: string[] = [];

    const leaks = deskCodeIn(["assets/client.js", "assets/blotter.js", "assets/style.css"], (file: string) => {
      read.push(file);
      return code[file] ?? "";
    });

    expect(leaks).toEqual([
      "assets/blotter.js: WatchBlotter",
      "assets/blotter.js: HaltQuoting",
      "assets/blotter.js: /api/positions",
    ]);
    expect(read).toEqual(["assets/client.js", "assets/blotter.js"]);
  });

  it("fails each page above its startup budget, a missing page and a lazy chunk above its own", () => {
    expect(
      budgetFailures(
        { "index.html": 243, "client.html": 230 },
        { "index.html": 243, "client.html": 230 },
        { file: "grid.js", kilobytes: 360 },
        360,
      ),
    ).toEqual([]);
    expect(
      budgetFailures(
        { "index.html": 243.04 },
        { "index.html": 243, "client.html": 230 },
        { file: "grid.js", kilobytes: 360.5 },
        360,
      ),
    ).toEqual([
      "index.html startup JavaScript 243.0 KB gzip exceeds 243 KB",
      "no entry client.html in the build",
      "lazy chunk grid.js 360.5 KB gzip exceeds 360 KB",
    ]);
    expect(budgetFailures({}, {}, undefined, 360)).toEqual([]);
  });
});
