import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { deskParentOrderOf } from "../quotes/deskParentOrderMessages.testkit";
import { hedgeOrderOf } from "../quotes/hedgeOrderMessages.testkit";
import type { HandoverNote } from "./handover";
import { ReviewView } from "./ReviewView";

const position = {
  optionId: "call",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-04",
  strike: 60_000,
  right: "Call",
  netQuantity: -120,
  averageOpenPrice: 1,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: null,
};

const desk = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  Exposure: [],
  NetVegaPerVolatilityPoint: "0",
  MaximumNetDollarDeltaPerUnderlying: "100",
  MaximumNetVegaPerVolatilityPoint: "100",
  Hedges: [],
  LiftedHalts: [],
  WorstStressLoss: "0",
  MaximumStressLoss: "100",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "100",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100",
};

const noteOf = (id: string, text: string, lines: HandoverNote["lines"] = []): HandoverNote => ({
  id,
  writtenBy: "alice",
  writtenAt: "2026-12-02T18:00:00Z",
  text,
  lines,
});

const strangle = (["Call", "Put"] as const).map((Right, index) => ({
  OptionId: Right,
  Right,
  Strike: String(60_000 - index * 10_000),
  Ratio: 1,
  Direction: "Buy" as const,
  ExpiryDate: "2026-12-25",
}));

type Situation = {
  notes?: HandoverNote[];
  notesStatus?: number;
  positions?: unknown[] | null;
  keeps?: boolean[];
  isQuiet?: boolean;
};

function show({
  notes = [],
  notesStatus = 200,
  positions = [position],
  keeps = [true],
  isQuiet = false,
}: Situation = {}) {
  const situation = { notes, positions };
  const sent: { id: string; text: string; lines: unknown[] }[] = [];
  vi.stubGlobal("fetch", async (path: string, request?: RequestInit) => {
    if (path === "/bff/handover-notes" && request?.method === "POST") {
      const draft = JSON.parse(String(request.body));
      sent.push(draft);
      if (keeps[sent.length - 1] === false) {
        return new Response(null, { status: 503 });
      }
      const note = { ...noteOf(draft.id, draft.text, draft.lines), writtenBy: "bob" };
      situation.notes = [note, ...situation.notes];
      return Response.json(note);
    }
    if (path === "/bff/handover-notes") {
      return Response.json(situation.notes, { status: notesStatus });
    }
    if (path.startsWith("/api/positions/") && situation.positions) {
      return Response.json(path.includes("result") ? [] : situation.positions);
    }
    return path.startsWith("/api/request-history") ? Response.json([]) : new Response(null, { status: 502 });
  });
  const client = {
    describeDesk: async () => desk,
    describeHedgeResult: async () => ({ Result: "0", UnderlyingsNotMeasured: [], Underlyings: [] }),
    describeDeskParentOrders: async () =>
      isQuiet ? [] : [deskParentOrderOf({ Side: "Sell" }), deskParentOrderOf({ OrderId: "over", State: "Expired" })],
    describeHedgeOrders: async () =>
      isQuiet
        ? []
        : [
            hedgeOrderOf({ Side: "Buy" }),
            hedgeOrderOf({ OrderId: "resting", Strategy: "Resting" }),
            hedgeOrderOf({ OrderId: "over", State: "Completed" }),
          ],
    watchBlotter: (onViews: (views: unknown[]) => void) => {
      onViews(
        isQuiet
          ? []
          : [
              quoteStream({ RequestId: "open", ClientName: "Acme Fund" }),
              quoteStream({ RequestId: "package", ClientName: "Beta", StrategyName: "Strangle", Legs: strangle }),
              quoteStream({ RequestId: "settled", Status: "Accepted" }),
            ],
      );
      return () => {};
    },
  } as unknown as QuoteRequestClient;
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queries}>
      <QuoteRequestClientContext.Provider value={client}>
        <ReviewView />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return { sent, situation, refresh: () => act(() => queries.invalidateQueries()) };
}

const text = (key: string, values = {}) => i18next.t(`handover.${key}`, values);
const openHandover = () => fireEvent.click(screen.getByRole("radio", { name: text("title") }));
const write = (words: string) => fireEvent.change(screen.getByLabelText(text("text")), { target: { value: words } });
const leave = () => screen.getByRole("button", { name: text("leave") });
const plain = (element: Element) => (element.textContent ?? "").replace(/\s+/g, " ").trim();
const proposed = () => screen.getAllByRole("checkbox").map((box) => plain(box.closest("label") as Element));

describe("handover of the desk", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("joins the sensitive positions, the open requests and the orders at work, never what is over", async () => {
    show();
    openHandover();
    await waitFor(() => expect(proposed()).toHaveLength(6));

    const lines = proposed();
    expect(lines[0]).toBe("Position BTC 04 déc. 26 60 000 C -120 contrats, échéance proche");
    expect(lines[1]).toMatch(/^Demande BTC .* C Acme Fund, /);
    expect(lines[2]).toMatch(/^Demande BTC .* Strangle Beta, /);
    expect(lines[3]).toMatch(/^Ordre client BTC 25 déc. 26 60 000 C Acme Fund vend, 5 faits sur 20, jusqu'au /);
    expect(lines[4]).toMatch(/^Couverture BTC TWAP le desk achète, 0,5000 faits sur 2,0000, jusqu'au /);
    expect(lines[5]).toContain(`BTC ${i18next.t("riskStrip.restHedge")}`);
  });

  it("leaves the note with the lines kept, then shows it first and starts a new one", async () => {
    const { sent } = show({ notes: [noteOf("before", "Quiet night")] });
    openHandover();
    await waitFor(() => expect(proposed()).toHaveLength(6));
    const [first, second] = screen.getAllByRole("checkbox") as [HTMLElement, HTMLElement];
    fireEvent.click(first);
    fireEvent.click(second);
    fireEvent.click(second);
    write("  Watch the BTC gamma  ");
    fireEvent.click(leave());

    expect(await screen.findByText(text("kept"))).toBeInTheDocument();
    expect(sent).toHaveLength(1);
    expect(sent[0]).toMatchObject({ text: "Watch the BTC gamma" });
    expect(sent[0]?.lines).toHaveLength(5);
    expect(screen.getByLabelText(text("text"))).toHaveValue("");
    await waitFor(() => expect(screen.getAllByRole("article")).toHaveLength(2));
    expect(plain(screen.getAllByRole("article")[0] as Element)).toMatch(/^Note de bob, .*Watch the BTC gamma/);

    write("Another");
    expect(screen.queryByText(text("kept"))).toBeNull();
    fireEvent.click(leave());
    await waitFor(() => expect(sent).toHaveLength(2));
    expect(sent[1]?.id).not.toBe(sent[0]?.id);
  });

  it("keeps the text of a note that could not be kept, and sends the same note again", async () => {
    const { sent } = show({ keeps: [false, true], positions: [] });
    openHandover();
    write("Watch");
    fireEvent.click(leave());

    expect(await screen.findByText(text("notKept"))).toBeInTheDocument();
    expect(screen.getByLabelText(text("text"))).toHaveValue("Watch");
    fireEvent.click(leave());
    expect(await screen.findByText(text("kept"))).toBeInTheDocument();
    expect(sent[1]?.id).toBe(sent[0]?.id);
  });

  it("has nothing to leave on a quiet desk until the trader writes", async () => {
    show({ positions: [], isQuiet: true });
    openHandover();

    expect(await screen.findByText(text("nothingToJoin"))).toBeInTheDocument();
    expect(await screen.findByText(text("none"))).toBeInTheDocument();
    expect(leave()).toBeDisabled();
    write("Quiet");
    expect(leave()).toBeEnabled();
  });

  it("says when the positions or the notes do not answer, and still lets the trader write", async () => {
    show({ positions: null, notesStatus: 503 });
    openHandover();

    expect(await screen.findByText(text("incomplete"))).toBeInTheDocument();
    expect(await screen.findByText(text("unavailable"))).toBeInTheDocument();
    write("Watch");
    expect(leave()).toBeEnabled();
  });

  it("puts the latest note at the top of what the next trader reads", async () => {
    const line = { kind: "Position", subject: "BTC 60 000 C", detail: "-120" } as const;
    const { situation, refresh } = show({ notes: [noteOf("last", "", [line]), noteOf("before", "Old")] });

    const note = await screen.findByRole("article");
    expect(plain(note)).toMatch(/Position BTC 60 000 C -120$/);
    expect(within(note).getByRole("listitem")).toBeInTheDocument();

    situation.notes = [noteOf("newer", "Two\nlines")];
    await refresh();
    await waitFor(() => expect(plain(screen.getByRole("article"))).toMatch(/Two lines$/));
    expect(screen.queryByRole("listitem", { name: /BTC/ })).toBeNull();

    fireEvent.click(screen.getByRole("radio", { name: i18next.t("takingOver.title") }));
    expect(screen.getByRole("article")).toBeInTheDocument();
  });

  it("follows the language and the desk while the trader writes", async () => {
    const { situation, refresh } = show({ notes: [noteOf("last", "Quiet")] });
    openHandover();
    await waitFor(() => expect(proposed()).toHaveLength(6));
    write("Watch");

    await act(() => i18next.changeLanguage("en"));
    expect(proposed()[0]).toBe("Position BTC Dec 04, 26 60,000 C -120 contracts, near expiry");

    situation.positions = [];
    situation.notes = [];
    await refresh();
    await waitFor(() => expect(proposed()).toHaveLength(5));
    expect(screen.queryByRole("article")).toBeNull();
    expect(screen.getByLabelText(text("text"))).toHaveValue("Watch");
  });
});
