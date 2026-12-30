import { screenSettled } from "@pricing/desk-kit/shell/screenSettled.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { Router } from "wouter";
import { memoryLocation } from "wouter/memory-location";
import { DeskShell, deskViewStorageKey } from "./DeskShell";
import { chordLeader, viewShortcutKeys } from "./deskShortcuts";
import { holdKey, isKeyHeld } from "./keysInUse";
import { loadTheLazyViewsOfTheShell, longestFirstLoadInMilliseconds } from "./lazyShellViews.testkit";
import { allDeskViews } from "./TopBar";

const trader = { subject: "ada", displayName: "Ada", deskRoles: ["trader"] };

async function shell(path: string, isPanelWindow: boolean) {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (address: string) => Response.json(String(address).startsWith("/bff/user") ? trader : [])),
  );
  const location = memoryLocation({ path, record: true });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <Router hook={location.hook}>
        <DeskShell
          availableViewsOf={() => allDeskViews}
          firstViewOf={() => "quoteRequests"}
          fullWidthViewOf={(view) => <p>{`view ${view}`}</p>}
          riskStripOf={() => <p>risk strip</p>}
          isPanelWindow={isPanelWindow}
        />
      </Router>
    </QueryClientProvider>,
  );
  await screenSettled();
  return location;
}

function pressTheShortcutOf(view: keyof typeof viewShortcutKeys) {
  fireEvent.keyDown(document, { key: chordLeader });
  fireEvent.keyDown(document, { key: viewShortcutKeys[view] });
}

const navigation = () => screen.queryByRole("navigation", { name: i18next.t("topBar.navigation") });
const opener = (view: "positions") =>
  screen.queryByRole("button", { name: i18next.t("panelWindow.open", { view: i18next.t(`deskViews.${view}`) }) });

vi.mock("./KeepOnTopButton", () => ({ KeepOnTopButton: () => <p>keep on top</p> }));

describe("desk shell", () => {
  beforeAll(loadTheLazyViewsOfTheShell, longestFirstLoadInMilliseconds);
  beforeEach(() => window.localStorage.clear());
  afterEach(() => vi.unstubAllGlobals());

  it("navigates between the views and offers the one on screen in another window", async () => {
    await shell("/positions", false);

    expect(await screen.findByText("view positions")).toBeInTheDocument();
    expect(navigation()).toBeInTheDocument();
    await waitFor(() => expect(opener("positions")).toBeInTheDocument());
    expect(screen.queryByText("keep on top")).toBeNull();

    fireEvent.click(screen.getByRole("radio", { name: i18next.t("deskViews.sheets") }));

    expect(await screen.findByText("view sheets")).toBeInTheDocument();
    expect(window.localStorage.getItem(deskViewStorageKey)).toBe("sheets");

    pressTheShortcutOf("markets");

    expect(await screen.findByText("view markets")).toBeInTheDocument();
  });

  it("keeps the letter that opens a view from the keys of a request, and leaves a key the sheet holds alone", async () => {
    await shell("/positions", false);
    const heard: string[] = [];
    const listen = (event: KeyboardEvent) => {
      if (!isKeyHeld(event)) {
        heard.push(event.key);
      }
    };
    document.addEventListener("keydown", listen);

    fireEvent.keyDown(document, { key: "x" });
    pressTheShortcutOf("markets");
    expect(await screen.findByText("view markets")).toBeInTheDocument();
    expect(heard).toEqual(["x", chordLeader]);

    window.addEventListener("keydown", holdKey, true);
    pressTheShortcutOf("positions");
    window.removeEventListener("keydown", holdKey, true);
    document.removeEventListener("keydown", listen);
    expect(screen.getByText("view markets")).toBeInTheDocument();
  });

  it("shows one view in a panel window, without navigation nor another window to open", async () => {
    await shell("/positions", true);

    expect(await screen.findByText("view positions")).toBeInTheDocument();
    expect(screen.getByText("risk strip")).toBeInTheDocument();
    expect(navigation()).toBeNull();
    expect(opener("positions")).toBeNull();
    expect(screen.getByText("keep on top")).toBeInTheDocument();
  });

  it("never lets a panel window change the view the desk opens on, nor leave its view by a shortcut", async () => {
    window.localStorage.setItem(deskViewStorageKey, "sheets");
    const location = await shell("/positions", true);
    await screen.findByText("view positions");

    for (const view of allDeskViews) {
      pressTheShortcutOf(view);
    }

    expect(new Set(location.history)).toEqual(new Set(["/positions"]));
    expect(window.localStorage.getItem(deskViewStorageKey)).toBe("sheets");
  });
});
