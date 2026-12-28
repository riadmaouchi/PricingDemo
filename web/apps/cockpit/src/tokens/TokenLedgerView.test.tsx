import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { TokenLedgerView } from "./TokenLedgerView";
import type { AccountMargin, MarginCall, ReserveAudit, SettlementOpening, TokenAccount } from "./tokenLedger";

const now = Date.UTC(2026, 11, 27, 3);
const at = (minutes: number) => new Date(now + minutes * 60_000).toISOString();
const formatters = formattersFor("fr");
const withPlainSpaces = (text: string) => text.replace(/\s+/g, " ");
const units = { format: (value: number) => withPlainSpaces(formatters.units.format(value)) };
const percent = { format: (value: number) => withPlainSpaces(formatters.percent.format(value)) };

const balanced: ReserveAudit = {
  isBalanced: true,
  reserveDollars: 1_500,
  tokensInCirculation: 1_200,
  tokensHeldByAccounts: 1_200,
  dollarsAwaitingIssuance: 300,
  tokensGap: 0,
  reserveGap: 0,
};
const held: SettlementOpening = { referenceToken: "USDC", peg: "Held", isOpen: true };
const waitingTrade = {
  tradeId: "t1",
  buyer: "client-7",
  seller: "desk",
  underlyingSymbol: "BTC",
  expiryDate: "2027-01-29",
  strike: 62_000,
  right: "Put",
  quantity: 2,
  premium: 431.25,
  tradedAt: at(-90),
};
const calls: MarginCall[] = [
  { accountId: "client-7", tokensMissing: 60.5, dueAt: at(20), isOverdue: false },
  { accountId: "client-8", tokensMissing: 12, dueAt: at(-120), isOverdue: true },
];
const accounts: Record<string, TokenAccount> = {
  desk: { accountId: "desk", balance: 900, dollarsAwaitingIssuance: 0, pledged: 0 },
  "client-7": { accountId: "client-7", balance: 25, dollarsAwaitingIssuance: 300, pledged: 40 },
};
const margins: Record<string, AccountMargin> = {
  desk: { isMeasured: false, required: null, haircut: 0.05, tokensMissing: null },
  "client-7": { isMeasured: true, required: 95, haircut: 0.05, tokensMissing: 60.5 },
};

type Ledger = { reserve?: ReserveAudit; opening?: SettlementOpening; trades?: unknown[]; calls?: MarginCall[] };
type Answer = () => Response;

function ledger({ reserve = balanced, opening = held, trades = [], calls: open = [] }: Ledger = {}, put?: Answer) {
  const gateway = { isDown: false, isAccountDown: false };
  const answer = vi.fn(async (path: string, init?: RequestInit) => {
    if (init?.method === "PUT") {
      return put?.() ?? Response.json({});
    }
    const account = /accounts\/([^/]+)(\/margin)?$/.exec(path);
    if (gateway.isDown || (account && gateway.isAccountDown)) {
      return new Response(null, { status: 503 });
    }
    if (account?.[1]) {
      const found = (account[2] ? margins : accounts)[account[1]];
      return found ? Response.json(found) : new Response(null, { status: 404 });
    }
    if (path.endsWith("/reserve")) {
      return Response.json(reserve);
    }
    if (path.endsWith("/settlement-opening")) {
      return Response.json(opening);
    }
    return Response.json(path.includes("margin-calls?openOnly=true") ? open : trades);
  });
  vi.stubGlobal("fetch", answer);
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <DeskClockContext value={{ now: () => now }}>
      <QueryClientProvider client={queries}>
        <TokenLedgerView />
      </QueryClientProvider>
    </DeskClockContext>,
  );
  const movements = () =>
    answer.mock.calls
      .filter(([, init]) => init?.method === "PUT")
      .map(([path, init]) => ({ path, body: JSON.parse(String(init?.body)) }));
  return { answer, gateway, movements, queries };
}

const region = async (title: string) => within(await screen.findByRole("region", { name: title }));
const reserveSection = () => region(i18next.t("tokens.reserve.title"));
const tradesSection = () => region(i18next.t("tokens.settlements.title"));
const callsSection = () => region(i18next.t("tokens.marginCalls.title"));
const accountSection = () => region(i18next.t("tokens.account.title"));

async function figureOf(section: Promise<ReturnType<typeof within>>, label: string) {
  const term = await (await section).findByText(label, { selector: "dt" });
  return term.parentElement as HTMLElement;
}

async function record(kind: string, amount: string) {
  const form = within(await screen.findByRole("form", { name: i18next.t("tokens.movement.title") }));
  fireEvent.change(form.getByLabelText(i18next.t("tokens.movement.kind")), { target: { value: kind } });
  fireEvent.change(form.getByLabelText(i18next.t("tokens.movement.amount")), { target: { value: amount } });
  fireEvent.click(form.getByRole("button", { name: i18next.t("tokens.movement.record") }));
  return form;
}

describe("token ledger of the desk", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows a sound reserve, open settlements and nothing to chase", async () => {
    ledger();

    const reserve = await reserveSection();
    expect(reserve.getByRole("status")).toHaveTextContent(i18next.t("tokens.reserve.balanced"));
    const dollars = await figureOf(reserveSection(), i18next.t("tokens.reserve.dollars"));
    expect(dollars).toHaveTextContent(units.format(1_500));
    expect(await figureOf(reserveSection(), i18next.t("tokens.reserve.circulation"))).toHaveTextContent(
      units.format(1_200),
    );
    expect(await figureOf(reserveSection(), i18next.t("tokens.reserve.awaitingIssuance"))).toHaveTextContent("300");
    expect(await figureOf(reserveSection(), i18next.t("tokens.reserve.reserveGap"))).toHaveAttribute(
      "data-wrong",
      "false",
    );
    expect((await tradesSection()).getByRole("status")).toHaveTextContent(
      i18next.t("tokens.settlements.peg.Held", { token: "USDC" }),
    );
    expect((await tradesSection()).getByText(i18next.t("tokens.settlements.none"))).toBeInTheDocument();
    expect((await callsSection()).getByText(i18next.t("tokens.marginCalls.none"))).toBeInTheDocument();
  });

  it("raises an alarm on a gap of the reserve and on a lost peg", async () => {
    ledger({
      reserve: { ...balanced, isBalanced: false, reserveGap: -5, tokensGap: 2 },
      opening: { ...held, peg: "Lost", isOpen: false },
    });

    expect((await reserveSection()).getByRole("alert")).toHaveTextContent(i18next.t("tokens.reserve.outOfBalance"));
    for (const [figure, gap] of [
      ["reserveGap", -5],
      ["tokensGap", 2],
    ] as const) {
      const shown = await figureOf(reserveSection(), i18next.t(`tokens.reserve.${figure}`));
      expect(shown).toHaveAttribute("data-wrong", "true");
      expect(shown).toHaveTextContent(units.format(gap));
    }
    expect((await tradesSection()).getByRole("alert")).toHaveTextContent(
      i18next.t("tokens.settlements.peg.Lost", { token: "USDC" }),
    );
  });

  it("lists the trades nobody paid and the margin calls, and opens the account behind each", async () => {
    ledger({ trades: [waitingTrade], calls });

    const [, trade] = (await tradesSection()).getAllByRole("row");
    expect(trade).toHaveTextContent(units.format(431.25));
    expect(trade).toHaveTextContent("BTC");
    expect(trade?.querySelector("time")).toHaveAttribute("datetime", waitingTrade.tradedAt);
    const [, due, overdue] = (await callsSection()).getAllByRole("row");
    expect(due).toHaveTextContent(units.format(60.5));
    expect(due?.querySelector(".token-ledger-overdue")).toBeNull();
    expect(overdue?.querySelector(".token-ledger-overdue")).not.toBeNull();
    expect(overdue).toHaveTextContent(i18next.t("tokens.marginCalls.overdue", { time: "" }).trim());

    fireEvent.click(within(due as HTMLElement).getByRole("button", { name: "client-7" }));

    const missing = await figureOf(accountSection(), i18next.t("tokens.account.tokensMissing"));
    expect(missing).toHaveTextContent(units.format(60.5));
    expect(missing).toHaveAttribute("data-wrong", "true");
    expect(await figureOf(accountSection(), i18next.t("tokens.account.haircut"))).toHaveTextContent(
      percent.format(0.05),
    );
    expect((await accountSection()).getByLabelText(i18next.t("tokens.account.identifier"))).toHaveValue("client-7");
  });

  it("opens the account of the desk first and says when its margin is not measured", async () => {
    ledger();

    expect(await figureOf(accountSection(), i18next.t("tokens.account.balance"))).toHaveTextContent("900");
    expect(await figureOf(accountSection(), i18next.t("tokens.account.marginRequired"))).toHaveTextContent(
      i18next.t("tokens.account.notMeasured"),
    );
    expect(await figureOf(accountSection(), i18next.t("tokens.account.tokensMissing"))).toHaveAttribute(
      "data-wrong",
      "false",
    );
  });

  it("opens a typed account, new ones included, so that a first deposit can be recorded", async () => {
    const { movements } = ledger();
    const account = await accountSection();
    const identifier = account.getByLabelText(i18next.t("tokens.account.identifier"));
    fireEvent.change(identifier, { target: { value: "  " } });
    expect(account.getByRole("button", { name: i18next.t("tokens.account.open") })).toBeDisabled();
    fireEvent.change(identifier, { target: { value: " client 9 " } });
    fireEvent.click(account.getByRole("button", { name: i18next.t("tokens.account.open") }));

    expect(await screen.findByText(i18next.t("tokens.account.unknown"))).toBeInTheDocument();
    await record("deposits", "1 250,5");

    await screen.findByText(
      i18next.t("tokens.movement.recorded", {
        kind: i18next.t("tokens.movement.kinds.deposits"),
        amount: units.format(1_250.5),
      }),
    );
    expect(movements()[0]?.path).toMatch(/^\/api\/token-ledger\/deposits\/[0-9a-f-]{36}$/);
    expect(movements()[0]?.body).toEqual({ account: "client 9", amount: 1_250.5 });
  });

  it("reads the ledger again after a movement and names the next one differently", async () => {
    const { answer, movements } = ledger();
    const reads = () => answer.mock.calls.filter(([path]) => path.endsWith("/reserve")).length;
    const form = await record("issuances", "10");

    await form.findByRole("status");
    await waitFor(() => expect(reads()).toBe(2));
    expect(form.getByLabelText(i18next.t("tokens.movement.amount"))).toHaveValue("");
    expect(form.getByRole("button", { name: i18next.t("tokens.movement.record") })).toBeDisabled();
    await record("issuances", "10");

    await waitFor(() => expect(movements()).toHaveLength(2));
    expect(movements()[0]?.path).not.toBe(movements()[1]?.path);
  });

  it("keeps the name of a movement the ledger never answered, so that it counts once", async () => {
    const { movements } = ledger({}, () => new Response(null, { status: 503 }));
    const form = await record("pledges", "10");
    expect(await form.findByRole("alert")).toHaveTextContent(i18next.t("tokens.movement.refusals.Unanswered"));
    await record("pledges", "10");

    await waitFor(() => expect(movements()).toHaveLength(2));
    expect(movements()[0]?.path).toBe(movements()[1]?.path);
  });

  it.each([
    ["PledgeNeededForTheMargin", "PledgeNeededForTheMargin"],
    ["SomethingNew", "Refused"],
  ] as const)("tells the refusal %s and names the next movement differently", async (title, shown) => {
    const { movements } = ledger({}, () => Response.json({ title }, { status: 409 }));
    const form = await record("pledge-releases", "10");
    expect(await form.findByRole("alert")).toHaveTextContent(i18next.t(`tokens.movement.refusals.${shown}`));
    await record("pledge-releases", "10");

    await waitFor(() => expect(movements()).toHaveLength(2));
    expect(movements()[0]?.path).not.toBe(movements()[1]?.path);
  });

  it("keeps the last figures on screen when the ledger stops answering, and says so", async () => {
    const { gateway, queries } = ledger();
    await reserveSection();
    gateway.isDown = true;
    await queries.invalidateQueries();

    expect(await screen.findByText(i18next.t("tokens.lastReadShown"))).toBeInTheDocument();
    expect(await reserveSection()).toBeDefined();
  });

  it("says that the ledger or an account cannot be read", async () => {
    const { gateway, queries } = ledger();
    await reserveSection();
    queries.clear();
    gateway.isDown = true;
    const account = await accountSection();
    fireEvent.change(account.getByLabelText(i18next.t("tokens.account.identifier")), { target: { value: "client-7" } });
    fireEvent.click(account.getByRole("button", { name: i18next.t("tokens.account.open") }));

    expect(await screen.findByText(i18next.t("tokens.account.unavailable"))).toBeInTheDocument();
    expect(screen.queryByRole("form", { name: i18next.t("tokens.movement.title") })).toBeNull();
  });
});
