import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { againWhenADownloadIsRefused, isRefusedDownload, pausesBeforePullingAgainInSeconds } from "../src/refusedDownloads.ts";

const badGateway =
  'pull image "mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:6a14": failed to copy: httpReadSeeker: failed open: unexpected status from GET request to https://mcr.microsoft.com/v2/dotnet/sdk/blobs/sha256:96c8: 502 Bad Gateway [traceparent:8cf9]';

async function groupRunWith(failures: unknown[]): Promise<{ outcome: unknown; runs: number; pauses: number[] }> {
  const pauses: number[] = [];
  let runs = 0;
  const outcome = await againWhenADownloadIsRefused(
    async () => {
      const failure = failures[runs++];
      if (failure) {
        throw failure;
      }
      return "passed";
    },
    async (seconds) => pauses.push(seconds),
  ).catch((failure: unknown) => failure);
  return { outcome, runs, pauses };
}

describe("downloads refused by a registry", () => {
  it("runs the group again once the registry answers", async () => {
    assert.deepEqual(await groupRunWith([new Error(badGateway)]), { outcome: "passed", runs: 2, pauses: [30] });
  });

  it("gives up after the last pause, with the answer of the registry", async () => {
    const refused = new Error(badGateway);

    assert.deepEqual(await groupRunWith([refused, refused, refused, refused]), { outcome: refused, runs: 3, pauses: [...pausesBeforePullingAgainInSeconds] });
  });

  it("never runs a failing test again, even one that talks about a bad gateway", async () => {
    const failedTest = new Error(`Gateway.Tests failed (exit code 2):\npull image "x": 502 Bad Gateway`);

    assert.deepEqual(await groupRunWith([failedTest]), { outcome: failedTest, runs: 1, pauses: [] });
  });

  for (const [refused, message] of [
    [true, 'pull image "node:24": 429 Too Many Requests'],
    [true, 'pull image "node:24": unexpected EOF'],
    [true, 'pull image "node:24": 503 Service Unavailable'],
    [false, 'pull image "node:25": manifest unknown'],
    [false, "The mutation score is 71.2, below 80."],
    [false, "GET https://sonarcloud.io: 502 Bad Gateway"],
  ] as const) {
    it(`${refused ? "counts" : "does not count"} as a refused download: ${message}`, () => {
      assert.equal(isRefusedDownload(message), refused);
    });
  }
});
