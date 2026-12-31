import {
  type BrowserFailure,
  browserFailureOf,
  createFailureTeller,
  maximumFailuresToldPerPage,
  sendFailureToGateway,
} from "./browserFailures";
import { noticeMissingDeskFiles } from "./missingDeskFiles";

function errorAt(place: string, error: Error = new TypeError("the order of ada cannot be read")) {
  error.stack = `${error.name}: ${error.message}\n    at read (${place})\n    at https://desk.test/assets/index-Aa1.js:1:2`;
  return error;
}

const inTheDesk = "https://desk.test/assets/ChainWorkspace-B1x_9.js:12:3456";

function scriptFails(error: unknown) {
  window.dispatchEvent(Object.assign(new Event("error"), { error }));
}

describe("a failure in the browser", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("says its error and where in our scripts, never its message", () => {
    const failure = browserFailureOf("screen", errorAt(inTheDesk));

    expect(failure).toEqual({ kind: "screen", error: "TypeError", place: "ChainWorkspace-B1x_9.js:12:3456" });
    expect(JSON.stringify(failure)).not.toContain("ada");
  });

  it("is unknown when what was thrown is not an error or has a name of its own", () => {
    expect(browserFailureOf("screen", "refused")).toEqual({ kind: "screen", error: "Unknown", place: null });
    expect(browserFailureOf("screen", Object.assign(new Error(""), { name: "order 12", stack: undefined }))).toEqual({
      kind: "screen",
      error: "Unknown",
      place: null,
    });
  });

  it("tells a screen that stopped from a file that is gone", () => {
    noticeMissingDeskFiles();
    const send = vi.fn<(failure: BrowserFailure) => void>();
    const gone = new TypeError("gone");
    window.dispatchEvent(Object.assign(new Event("vite:preloadError"), { payload: gone }));
    const { tellInterruption } = createFailureTeller(send);

    tellInterruption(gone);
    tellInterruption(errorAt(inTheDesk));

    expect(send.mock.calls.map(([{ kind }]) => kind)).toEqual(["file", "screen"]);
  });

  it("is told for our scripts only, whether thrown or left in a promise, until the watch ends", () => {
    const send = vi.fn<(failure: BrowserFailure) => void>();
    const stop = createFailureTeller(send).watchScripts();

    scriptFails(errorAt(inTheDesk));
    window.dispatchEvent(
      Object.assign(new Event("unhandledrejection"), { reason: errorAt(inTheDesk, new RangeError("late")) }),
    );
    scriptFails(null);
    scriptFails(Object.assign(new Error("of an extension"), { stack: "at chrome-extension://abc/content.js:1:2" }));
    stop();
    const elsewhere = vi.fn();
    window.addEventListener("error", elsewhere, { once: true });
    scriptFails(errorAt("https://desk.test/assets/late.js:1:1"));

    expect(elsewhere).toHaveBeenCalledTimes(1);
    expect(send.mock.calls.map(([failure]) => failure)).toEqual([
      { kind: "script", error: "TypeError", place: "ChainWorkspace-B1x_9.js:12:3456" },
      { kind: "script", error: "RangeError", place: "ChainWorkspace-B1x_9.js:12:3456" },
    ]);
  });

  it("is told once, and a page that keeps failing stops telling", () => {
    const send = vi.fn<(failure: BrowserFailure) => void>();
    const { tellInterruption } = createFailureTeller(send);

    tellInterruption(errorAt(inTheDesk));
    tellInterruption(errorAt(inTheDesk));
    expect(send).toHaveBeenCalledTimes(1);

    for (let line = 0; line < 2 * maximumFailuresToldPerPage; line += 1) {
      tellInterruption(errorAt(`https://desk.test/assets/index.js:${line}:1`));
    }
    expect(send).toHaveBeenCalledTimes(maximumFailuresToldPerPage);
  });

  it("goes to the gateway against forgery, and a gateway that does not answer breaks nothing", async () => {
    const request = vi.fn(async () => Promise.reject(new TypeError("offline")));
    vi.stubGlobal("fetch", request);
    const failure: BrowserFailure = { kind: "screen", error: "TypeError", place: null };

    sendFailureToGateway(failure);

    expect(request).toHaveBeenCalledExactlyOnceWith("/bff/browser-failures", {
      method: "POST",
      keepalive: true,
      credentials: "same-origin",
      headers: { "X-CSRF": "1", "Content-Type": "application/json" },
      body: JSON.stringify(failure),
    });
  });
});
