import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { desktopUpdatesOf } from "../src/desktopUpdates.ts";

const signatures = new Map([
  ["Pricing-Desk.app.tar.gz", "mac signature\n"],
  ["Pricing-Desk_0.6.0_x64-setup.exe", "windows signature"],
]);
const updatesOf = (signed: ReadonlyMap<string, string>) => desktopUpdatesOf("v0.6.0", new Date("2026-12-28T10:00:00Z"), "owner/desk", signed);

describe("updates announced to the installed desktop cockpits", () => {
  it("gives both processors of macOS the same archive, and Windows its installer, from the release of that tag", () => {
    const mac = { signature: "mac signature", url: "https://github.com/owner/desk/releases/download/v0.6.0/Pricing-Desk.app.tar.gz" };

    assert.deepEqual(updatesOf(signatures), {
      version: "0.6.0",
      pub_date: "2026-12-28T10:00:00.000Z",
      platforms: {
        "darwin-aarch64": mac,
        "darwin-x86_64": mac,
        "windows-x86_64": {
          signature: "windows signature",
          url: "https://github.com/owner/desk/releases/download/v0.6.0/Pricing-Desk_0.6.0_x64-setup.exe",
        },
      },
    });
  });

  it("announces nothing when a system has no signed installer, or more than one", () => {
    assert.throws(() => updatesOf(new Map([["Pricing-Desk.app.tar.gz", "mac signature"]])), /one signed -setup\.exe, found 0/);
    assert.throws(() => updatesOf(new Map([...signatures, ["Other.app.tar.gz", "other"]])), /one signed \.app\.tar\.gz, found 2/);
  });
});
