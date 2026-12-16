import assert from "node:assert/strict";
import { statfsSync } from "node:fs";
import { tmpdir } from "node:os";
import { afterEach, describe, it } from "node:test";
import { freeGigabytesUnder, isWsl } from "../workstationHostCommands.ts";

const ownDiskGigabytes = (path: string) => {
  const disk = statfsSync(path);
  return Math.floor((disk.bavail * disk.bsize) / 1024 ** 3);
};

describe("workstation host commands", () => {
  const distribution = process.env.WSL_DISTRO_NAME;
  afterEach(() => {
    if (distribution === undefined) {
      delete process.env.WSL_DISTRO_NAME;
    } else {
      process.env.WSL_DISTRO_NAME = distribution;
    }
  });

  it("reads the free space of the disk itself outside WSL", { skip: isWsl() }, () => {
    delete process.env.WSL_DISTRO_NAME;

    assert.equal(isWsl(), false);
    assert.equal(freeGigabytesUnder(tmpdir()), ownDiskGigabytes(tmpdir()));
  });

  it("falls back on the disk itself under WSL when Windows does not say how much its drive has free", { skip: isWsl() }, () => {
    process.env.WSL_DISTRO_NAME = "Ubuntu-24.04";

    assert.equal(isWsl(), true);
    assert.equal(freeGigabytesUnder(tmpdir()), ownDiskGigabytes(tmpdir()));
  });
});
