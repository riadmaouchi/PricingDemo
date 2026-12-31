import { createServer as createGateway } from "node:http";
import type { AddressInfo } from "node:net";
import { createServer as createDevelopmentServer } from "vite";
import { afterEach, expect, it, vi } from "vitest";

const sites = ["", "client", "exploration"];

afterEach(() => {
  vi.unstubAllEnvs();
  vi.resetModules();
});

async function configurationOf(site: string) {
  vi.stubEnv("DESK_PAGE", site);
  vi.resetModules();
  const { default: configuration } = await import("../vite.config");
  return configuration;
}

it("gives each site served from this folder a cache of its own, since vite locks it", async () => {
  const caches: (string | undefined)[] = [];
  for (const site of sites) {
    caches.push((await configurationOf(site)).cacheDir);
  }

  expect(new Set(caches).size).toBe(sites.length);
});

it("lets a browser on the client site reach the gateway to sign in and out, and serves its page elsewhere", async () => {
  const gateway = createGateway((request, response) =>
    response.setHeader("Content-Type", "text/plain").end(`gateway ${request.url}`),
  ).listen(0);
  vi.stubEnv("GATEWAY_URL", `http://localhost:${(gateway.address() as AddressInfo).port}`);
  const { plugins, server } = await configurationOf("client");
  const site = await createDevelopmentServer({
    configFile: false,
    logLevel: "silent",
    plugins,
    optimizeDeps: { noDiscovery: true },
    server: { proxy: server?.proxy, port: 0, ws: false },
  });
  await site.listen();
  const opened = async (address: string) => {
    const answer = await fetch(new URL(address, site.resolvedUrls?.local[0]), { headers: { Accept: "text/html" } });
    return answer.text();
  };

  try {
    expect(await opened("/bff/login?returnUrl=%2F")).toBe("gateway /bff/login?returnUrl=%2F");
    expect(await opened("/signout-callback-oidc")).toBe("gateway /signout-callback-oidc");
    expect(await opened("/portfolio")).toContain("<!doctype html>");
  } finally {
    await site.close();
    gateway.close();
  }
});
