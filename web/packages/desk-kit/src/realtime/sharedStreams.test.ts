import { describe, expect, it } from "vitest";
import { SharedStreams, streamKeyOf } from "./sharedStreams";

describe("streams shared by the tabs", () => {
  const board = streamKeyOf("/hubs/option-chains", "WatchBoard", ["BTC", "2026-12-25"]);
  const spot = streamKeyOf("/hubs/option-chains", "WatchSpot", ["BTC"]);

  it("opens a stream for its first watcher only and closes it with its last", () => {
    const streams = new SharedStreams<string>();

    expect(streams.watch(board, "tab-1", "s1")).toEqual({ opensTheStream: true });
    expect(streams.watch(board, "tab-2", "s7")).toEqual({ opensTheStream: false });
    expect(streams.watchersOf(board).map((watcher) => watcher.tab)).toEqual(["tab-1", "tab-2"]);

    expect(streams.stopWatching("tab-1", "s1")).toEqual({ closesTheStream: undefined });
    expect(streams.stopWatching("tab-2", "s7")).toEqual({ closesTheStream: board });
    expect(streams.watchersOf(board)).toEqual([]);
    expect(streams.stopWatching("tab-2", "s7")).toEqual({ closesTheStream: undefined });
  });

  it("tells a stream apart by its hub, method and arguments", () => {
    expect(streamKeyOf("/hubs/option-chains", "WatchBoard", ["BTC", "2026-12-25"])).toBe(board);
    expect(streamKeyOf("/hubs/option-chains", "WatchBoard", ["ETH", "2026-12-25"])).not.toBe(board);
    expect(streamKeyOf("/hubs/quote-requests", "WatchBoard", ["BTC", "2026-12-25"])).not.toBe(board);
  });

  it("forgets everything a closed tab watched and closes the streams nobody else watches", () => {
    const streams = new SharedStreams<string>();
    streams.watch(board, "tab-1", "s1");
    streams.watch(spot, "tab-1", "s2");
    streams.watch(spot, "tab-2", "s1");

    expect(streams.leaveEverything("tab-1")).toEqual([board]);
    expect(streams.watchersOf(spot)).toEqual([{ tab: "tab-2", subscription: "s1" }]);
  });

  it("hands every watcher of a stream that ended to be told, once", () => {
    const streams = new SharedStreams<string>();
    streams.watch(board, "tab-1", "s1");
    streams.watch(board, "tab-2", "s4");

    expect(streams.end(board).map((watcher) => watcher.subscription)).toEqual(["s1", "s4"]);
    expect(streams.end(board)).toEqual([]);
    expect(streams.keyOf("tab-1", "s1")).toBeUndefined();
  });
});
