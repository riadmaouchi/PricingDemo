import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { DeskAssistant } from "./DeskAssistant";
import type { AssistantActionsRead } from "./proposalDecisions";
import { actionSetting, proposal } from "./proposalDecisions.testkit";

const now = Date.parse("2026-12-03T10:00:00Z");
const actionsPath = "/api/trader-agent/assistant/actions";

function assistantOffering(read: Partial<AssistantActionsRead>, answerToDecisions = () => Response.json({})) {
  const actions = {
    isSwitchedOff: false,
    offeredActions: ["PullPrice"],
    settings: [actionSetting()],
    proposals: [],
    ...read,
  };
  let reads = 0;
  const sent: { path: string; method: string; body: unknown }[] = [];
  vi.stubGlobal("fetch", async (path: string, init?: RequestInit) => {
    if (init?.method !== undefined) {
      sent.push({ path, method: init.method, body: JSON.parse(String(init.body)) });
      return answerToDecisions();
    }
    reads += path === actionsPath ? 1 : 0;
    return Response.json(path === actionsPath ? actions : { isOn: true, tokensSpentToday: 0, dailyTokens: 500_000 });
  });
  const watchBlotter = vi.fn((onViews: (views: ReturnType<typeof quoteStream>[]) => void) => {
    onViews([quoteStream({ RequestId: "request-1", ClientName: "Alice", Strike: "60000" })]);
    return () => undefined;
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <DeskClockContext.Provider value={{ now: () => now }}>
        <QuoteRequestClientContext.Provider value={{ watchBlotter } as unknown as QuoteRequestClient}>
          <DeskAssistant />
        </QuoteRequestClientContext.Provider>
      </DeskClockContext.Provider>
    </QueryClientProvider>,
  );
  return { sent, watchBlotter, reads: () => reads };
}

const proposals = () => screen.findByRole("region", { name: i18next.t("assistant.proposals.title") });
const actionName = (action: "PullPrice" | "WidenSpread" | "ShiftVolatility" | "HaltDesk", value = "") =>
  i18next.t(`assistant.proposals.actions.${action}`, { value });

describe("AssistantProposals", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows nothing while the desk offers no action", async () => {
    assistantOffering({ offeredActions: [], settings: [], proposals: [proposal()] });

    expect(await screen.findByText(/500/)).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: i18next.t("assistant.proposals.title") })).not.toBeInTheDocument();
    expect(screen.getByRole("log")).toHaveTextContent(i18next.t("assistant.empty"));
  });

  it("tells the action, the request it is about, why, and the time left", async () => {
    assistantOffering({ proposals: [proposal()] });

    const card = await within(await proposals()).findByRole("listitem");
    expect(card).toHaveTextContent(actionName("PullPrice"));
    expect(card).toHaveTextContent(/BTC.*60.?000.*Alice/);
    expect(card).toHaveTextContent("The spot of two venues disagrees.");
    expect(card).toHaveTextContent(i18next.t("assistant.proposals.expiresIn", { seconds: 30 }));
    expect(card).toHaveTextContent(
      `${i18next.t("assistant.proposals.approve")}${i18next.t("assistant.proposals.reject")}`,
    );
    expect(screen.getByRole("heading", { name: i18next.t("assistant.proposals.title") })).toBeInTheDocument();
    expect(screen.getAllByRole("list")).toHaveLength(1);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("log")).toHaveTextContent(i18next.t("assistant.emptyWithActions"));
  });

  it.each([
    ["approveNamed", "approval"],
    ["rejectNamed", "rejection"],
  ] as const)("sends the decision of the trader (%s)", async (label, decided) => {
    const { sent, reads } = assistantOffering({ proposals: [proposal()] });

    fireEvent.click(
      await screen.findByRole("button", {
        name: i18next.t(`assistant.proposals.${label}`, { action: actionName("PullPrice") }),
      }),
    );

    await waitFor(() =>
      expect(sent).toEqual([{ path: `${actionsPath}/proposal-1/${decided}`, method: "POST", body: {} }]),
    );
    await waitFor(() => expect(reads()).toBe(2));
  });

  it("says when a decision could not be sent", async () => {
    assistantOffering({ proposals: [proposal()] }, () => new Response(null, { status: 503 }));

    fireEvent.click(
      await screen.findByRole("button", {
        name: i18next.t("assistant.proposals.approveNamed", { action: actionName("PullPrice") }),
      }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("assistant.proposals.failed"));
  });

  it("offers no decision on an expired proposal and tells how the others ended", async () => {
    const { watchBlotter } = assistantOffering({
      proposals: [
        proposal({ id: "a", expiresAt: "2026-12-03T10:00:00Z" }),
        proposal({ id: "b", action: "WidenSpread", value: 3, status: "Done", ranAlone: true }),
        proposal({ id: "c", action: "ShiftVolatility", value: 0.5, status: "OutOfDate" }),
      ],
    });

    const settled = await within(await proposals()).findAllByRole("listitem");
    expect(settled.map((item) => item.textContent)).toEqual([
      `${actionName("WidenSpread", "3")} · ${i18next.t("assistant.proposals.statuses.Done")} · ${i18next.t("assistant.proposals.ranAlone")}`,
      `${actionName("ShiftVolatility", i18next.language.startsWith("fr") ? "+0,5" : "+0.5")} · ${i18next.t("assistant.proposals.statuses.OutOfDate")}`,
    ]);
    expect(watchBlotter).toHaveBeenCalledTimes(1);
  });

  it("tells the expiry and both shifts of proposed marks, which concern no request", async () => {
    const marks = { underlyingSymbol: "BTC", expiryDate: "2026-12-25", atTheMoneyShift: 1.5, skewShift: -0.5 };
    assistantOffering({ proposals: [proposal({ action: "ChangeDeskMarks", requestId: null, marks })] });

    const card = await within(await proposals()).findByRole("listitem");
    expect(card).toHaveTextContent(
      /BTC 25 d.c\.? 26 : ATM \+1,5 pt, skew [-−]0,5 pt|BTC Dec 25, 26: ATM \+1\.5 pt, skew [-−]0\.5 pt/,
    );
    expect(card.querySelector(".assistant-proposal-request")).toBeNull();
  });

  it("names a request no longer in the inbox by its id, and none for the whole desk", async () => {
    assistantOffering({
      proposals: [
        proposal({ id: "a", requestId: "0000-gone1234" }),
        proposal({ id: "b", action: "HaltDesk", requestId: null }),
      ],
    });

    const [gone, desk] = await within(await proposals()).findAllByRole("listitem");
    expect(gone).toHaveTextContent(i18next.t("assistant.proposals.requestGone", { id: "gone1234" }));
    expect(desk).toHaveTextContent(actionName("HaltDesk"));
    expect(desk?.querySelector(".assistant-proposal-request")).toBeNull();
  });

  it.each([
    [false, "switchOff"],
    [true, "switchOn"],
  ] as const)("switches the actions (off: %s)", async (isSwitchedOff, label) => {
    const { sent } = assistantOffering({ isSwitchedOff, proposals: [proposal()] });

    fireEvent.click(await screen.findByRole("button", { name: i18next.t(`assistant.proposals.${label}`) }));

    await waitFor(() =>
      expect(sent).toEqual([{ path: `${actionsPath}/switch`, method: "PUT", body: { isSwitchedOff: !isSwitchedOff } }]),
    );
    expect(screen.queryAllByText(i18next.t("assistant.proposals.switchedOff"))).toHaveLength(isSwitchedOff ? 1 : 0);
    expect(within(await proposals()).queryAllByRole("listitem")).toHaveLength(isSwitchedOff ? 0 : 1);
  });
});
