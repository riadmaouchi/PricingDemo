import { describe, expect, it } from "vitest";
import { hubUrlOf } from "./hubBuilders";
import { optionChainHubPath } from "./hubPaths";

describe("hub addresses", () => {
  it("are absolute from a shared worker, which has no document for SignalR to resolve a relative path with", () => {
    expect(
      hubUrlOf(optionChainHubPath, {
        location: { href: "https://pricing.localtest.me:8443/assets/hubWorker-3f2a.js" },
      }),
    ).toBe("https://pricing.localtest.me:8443/hubs/option-chains");
  });

  it("are absolute from a tab, on the host the desk was opened on", () => {
    expect(
      hubUrlOf(optionChainHubPath, { location: { href: "https://client.pricing.localtest.me:8443/portfolio?tab=2" } }),
    ).toBe("https://client.pricing.localtest.me:8443/hubs/option-chains");
  });

  it("stay as they are where there is no location", () => {
    expect(hubUrlOf(optionChainHubPath, {})).toBe(optionChainHubPath);
  });
});
