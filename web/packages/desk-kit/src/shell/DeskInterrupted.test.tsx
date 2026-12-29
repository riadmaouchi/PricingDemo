import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { lazy, Suspense } from "react";
import { InterruptionBoundary } from "./DeskInterrupted";
import { DeskClockContext } from "./deskClock";
import { noticeMissingDeskFiles, pauseBetweenReloadsInMilliseconds } from "./missingDeskFiles";

const opening = 1_798_000_000_000;

function missingFile() {
  const error = new TypeError("Failed to fetch dynamically imported module");
  window.dispatchEvent(Object.assign(new Event("vite:preloadError"), { payload: error }));
  return error;
}

function openPanel(failure: () => Error, now = opening) {
  const reload = vi.fn();
  const Panel = lazy<() => null>(() => Promise.reject(failure()));
  const page = render(
    <DeskClockContext value={{ now: () => now }}>
      <InterruptionBoundary reload={reload}>
        <Suspense fallback={<p>loading</p>}>
          <Panel />
        </Suspense>
      </InterruptionBoundary>
    </DeskClockContext>,
  );
  return { reload, close: page.unmount };
}

describe("a screen that stops", () => {
  beforeAll(noticeMissingDeskFiles);

  beforeEach(() => {
    window.sessionStorage.clear();
    vi.spyOn(console, "error").mockImplementation(() => {});
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response("")),
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it("reloads itself when a file of the delivery it came from is gone, and says so meanwhile", async () => {
    const { reload } = openPanel(missingFile);

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("interrupted.missingFile.title"));
    await waitFor(() => expect(reload).toHaveBeenCalledTimes(1));
    expect(fetch).toHaveBeenCalledWith(window.location.href, { cache: "no-store" });
  });

  it("does not reload again and again when the file is still missing, but does after a while", async () => {
    const first = openPanel(missingFile);
    await waitFor(() => expect(first.reload).toHaveBeenCalledTimes(1));
    first.close();

    const soonAfter = openPanel(missingFile, opening + pauseBetweenReloadsInMilliseconds - 1);
    await screen.findByRole("button", { name: i18next.t("interrupted.reload") });
    await act(async () => {});
    expect(soonAfter.reload).not.toHaveBeenCalled();
    soonAfter.close();

    const later = openPanel(missingFile, opening + pauseBetweenReloadsInMilliseconds);
    await waitFor(() => expect(later.reload).toHaveBeenCalledTimes(1));
  });

  it.each([
    ["does not answer", () => Promise.reject(new TypeError("offline"))],
    ["answers with an error", () => Promise.resolve(new Response("", { status: 503 }))],
  ])("stays on its notice while the desk %s", async (_, answer) => {
    vi.stubGlobal("fetch", vi.fn(answer));

    const { reload } = openPanel(missingFile);

    await screen.findByRole("alert");
    await act(async () => {});
    expect(reload).not.toHaveBeenCalled();
  });

  it("never reloads by itself after an error of its own, and offers to", async () => {
    const { reload } = openPanel(() => new Error("a defect"));

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("interrupted.unexpected.title"));
    await act(async () => {});
    expect(reload).not.toHaveBeenCalled();
    expect(fetch).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: i18next.t("interrupted.reload") }));
    expect(reload).toHaveBeenCalledTimes(1);
  });
});
