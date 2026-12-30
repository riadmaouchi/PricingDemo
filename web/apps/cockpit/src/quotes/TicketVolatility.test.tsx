import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { pricedInVolatility } from "./quoteUnits.testkit";
import { TicketVolatility } from "./TicketVolatility";
import type { KeyCommand } from "./useKeyCommand";

addCockpitViewMessages();

const hub = vi.hoisted(() => ({ describe: vi.fn(), change: vi.fn() }));

vi.mock("@pricing/desk-kit/chains/optionChainHub", async (original) => ({
  ...(await original<object>()),
  optionChainConnection: { connected: async () => ({}) },
  invokeOnOptionChainHub: async (_: unknown, method: string, ...rest: unknown[]) =>
    method === "ChangeDeskVolatilityMarks" ? hub.change(...rest) : hub.describe(...rest),
}));

const now = Date.UTC(2026, 11, 1);
const stream = pricedInVolatility({ ExpiryDate: "2026-12-25", Strike: "60000", TickSize: "5" });
const marks = { ExpiryDate: "2026-12-25", AtTheMoneyShift: 1, SkewShift: 0, Version: 4, Revisions: [] };
const text = (key: string) => i18next.t(`station.volatility.${key}`);
const shown = () => (document.querySelector(".ticket-volatility")?.textContent ?? "").replace(/\s/g, " ");
const press = (name: string, times = 1) => {
  for (let time = 0; time < times; time++) {
    fireEvent.click(screen.getByRole("button", { name }));
  }
};

function ticket(shiftVolatility = vi.fn(async () => {}), request: QuoteStreamMessage = stream) {
  const onFailure = vi.fn();
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const shownWith = (keyCommand: KeyCommand | null) => (
    <QueryClientProvider client={queryClient}>
      <QuoteRequestClientContext.Provider value={{ shiftVolatility } as unknown as QuoteRequestClient}>
        <TicketVolatility
          stream={request}
          streams={[request, request]}
          now={now}
          onFailure={onFailure}
          keyCommand={keyCommand}
        />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>
  );
  const { rerender } = render(shownWith(null));
  let sequence = 0;
  const key = (action: KeyCommand["action"]) => act(async () => rerender(shownWith({ action, sequence: ++sequence })));
  return { shiftVolatility, onFailure, key };
}

async function deskScope() {
  fireEvent.click(screen.getByRole("radio", { name: text("scopes.desk") }));
  await screen.findByRole("button", { name: text("levelUp") });
}

const applyToTheDesk = () => screen.getByRole("button", { name: text("applyToTheDesk") });

describe("volatility beside the price of a request", () => {
  beforeEach(() => {
    hub.describe.mockReset().mockResolvedValue(marks);
    hub.change.mockReset().mockResolvedValue({ IsAccepted: true, Rejection: null, Marks: { ...marks, Version: 5 } });
  });

  it("shows the new price before anything is sent, then changes this request only", async () => {
    const { shiftVolatility } = ticket();
    const apply = screen.getByRole("button", { name: text("applyToTheRequest") });
    expect(apply).toBeDisabled();

    press(text("levelUp"), 2);
    expect(shown()).toContain("Nouveau prix ≈ 3 445,00 / 3 475,00");
    expect(shown()).toMatch(/vol 50,0 % → 51,0 %/);
    expect(shiftVolatility).not.toHaveBeenCalled();

    await act(async () => fireEvent.click(apply));
    expect(shiftVolatility).toHaveBeenCalledExactlyOnceWith(stream.RequestId, 1);
    expect(hub.change).not.toHaveBeenCalled();
  });

  it("tells why the volatility of the request could not change", async () => {
    const { onFailure } = ticket(vi.fn(async () => Promise.reject(new Error("closed"))));
    press(text("levelDown"));
    await act(async () => press(text("applyToTheRequest")));

    expect(onFailure).toHaveBeenCalledExactlyOnceWith("closed");
  });

  it("does not offer a change the desk refuses now", () => {
    ticket(undefined, { ...stream, Actions: [] });
    press(text("levelUp"));

    expect(screen.getByRole("button", { name: text("applyToTheRequest") })).toBeDisabled();
  });

  it("changes the level and the slope of the whole expiry, and says how many requests follow", async () => {
    const { shiftVolatility } = ticket();
    await deskScope();
    expect(shown()).toContain("2 demandes ouvertes touchées");
    expect(applyToTheDesk()).toBeDisabled();

    press(text("levelUp"), 2);
    press(text("slopeDown"));
    expect(shown()).toContain("Nouveau prix ≈ 3 445,00 / 3 475,00");
    await act(async () => fireEvent.click(applyToTheDesk()));

    expect(hub.change).toHaveBeenCalledExactlyOnceWith("BTC", "2026-12-25", 2, -0.5, 4, null);
    expect(shiftVolatility).not.toHaveBeenCalled();
    expect(applyToTheDesk()).toBeDisabled();
  });

  it("follows the keys on the scope shown: the desk is changed by Enter only, and never beyond its bound", async () => {
    const { key, shiftVolatility } = ticket();
    await key("volatilityUp");
    await deskScope();
    await key("applyVolatility");
    expect(hub.change).not.toHaveBeenCalled();
    await key("volatilityDown");
    await key("skewUp");
    await key("applyVolatility");

    expect(hub.change).toHaveBeenCalledExactlyOnceWith("BTC", "2026-12-25", 0.9, 0, 4, null);
    expect(shiftVolatility).not.toHaveBeenCalled();
  });

  it("asks for a reason beyond two points and refuses more than ten at once", async () => {
    ticket();
    await deskScope();
    press(text("levelUp"), 4);
    expect(screen.queryByRole("textbox")).toBeNull();
    press(text("levelUp"));
    expect(applyToTheDesk()).toBeDisabled();

    fireEvent.change(screen.getByRole("textbox"), { target: { value: " event " } });
    await act(async () => fireEvent.click(applyToTheDesk()));
    expect(hub.change).toHaveBeenCalledExactlyOnceWith("BTC", "2026-12-25", 3.5, 0, 4, "event");

    press(text("levelUp"), 21);
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "event" } });
    expect(applyToTheDesk()).toBeDisabled();
    expect(screen.getByText(i18next.t("parameters.marks.rejections.ChangeTooLarge"))).toBeInTheDocument();
  });

  it.each([
    ["VersionConflict", "parameters.conflict"],
    ["ChangeTooLarge", "parameters.marks.rejections.ChangeTooLarge"],
    ["Unexpected", "parameters.failed"],
  ])("tells a change refused for %s and keeps what was chosen", async (Rejection, message) => {
    hub.change.mockResolvedValue({ IsAccepted: false, Rejection, Marks: { ...marks, Version: 9 } });
    const { onFailure } = ticket();
    await deskScope();
    press(text("levelUp"));
    await act(async () => fireEvent.click(applyToTheDesk()));

    expect(onFailure).toHaveBeenCalledExactlyOnceWith(i18next.t(message));
    expect(applyToTheDesk()).toBeEnabled();
    await act(async () => fireEvent.click(applyToTheDesk()));
    expect(hub.change).toHaveBeenLastCalledWith("BTC", "2026-12-25", 1.5, 0, 9, null);
  });

  it("says when the volatility of the desk does not answer, and tells a lost connection", async () => {
    hub.describe.mockRejectedValueOnce(new Error("down"));
    ticket();
    fireEvent.click(screen.getByRole("radio", { name: text("scopes.desk") }));

    expect(await screen.findByText(text("marksUnavailable"))).toBeInTheDocument();
  });
});
