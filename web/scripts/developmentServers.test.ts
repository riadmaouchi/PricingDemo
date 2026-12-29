import { afterEach, expect, it, vi } from "vitest";

const sites = ["", "client", "exploration"];

afterEach(() => {
  vi.unstubAllEnvs();
  vi.resetModules();
});

async function cacheOf(site: string): Promise<string | undefined> {
  vi.stubEnv("DESK_PAGE", site);
  vi.resetModules();
  const { default: configuration } = await import("../vite.config");
  return configuration.cacheDir;
}

it("gives each site served from this folder a cache of its own, since vite locks it", async () => {
  const caches: (string | undefined)[] = [];
  for (const site of sites) {
    caches.push(await cacheOf(site));
  }

  expect(new Set(caches).size).toBe(sites.length);
});
