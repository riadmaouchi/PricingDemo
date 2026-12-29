import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { TokenLedgerView } from "./TokenLedgerView";
import type {
  AccountFreeze,
  AccountMargin,
  IssuanceRequest,
  MarginCall,
  ReserveAudit,
  SettlementOpening,
  TokenAccount,
} from "./tokenLedger";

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
  desk: { accountId: "desk", balance: 900, dollarsAwaitingIssuance: 0, pledged: 0, freeze: null },
  "client-7": { accountId: "client-7", balance: 25, dollarsAwaitingIssuance: 300, pledged: 40, freeze: null },
};
const margins: Record<string, AccountMargin> = {
  desk: { isMeasured: false, required: null, haircut: 0.05, tokensMissing: null },
  "client-7": { isMeasured: true, required: 95, haircut: 0.05, tokensMissing: 60.5 },
};

const request: IssuanceRequest = {
  movementId: "5b0d7c1e-0000-4000-8000-000000000001",
  account: "client-7",
  amount: 300,
  requestedBy: "alice",
  requestedAt: at(-60),
  youMayApprove: true,
};
const freeze: AccountFreeze = {
  accountId: "client-7",
  reason: "suspicious orders",
  frozenBy: "alice",
  frozenAt: at(-30),
  youMayLift: true,
};

type Ledger = {
  requests?: IssuanceRequest[];
  freezes?: AccountFreeze[];
  reserve?: ReserveAudit;
  opening?: SettlementOpening;
  trades?: unknown[];
  calls?: MarginCall[];
};
type Answer = () => Response;

function ledger(
  { reserve = balanced, opening = held, trades = [], calls: open = [], requests = [], freezes = [] }: Ledger = {},
  put?: Answer,
) {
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
      const frozen = freezes.find((candidate) => candidate.accountId === account[1]) ?? null;
      return found
        ? Response.json(account[2] ? found : { ...found, freeze: frozen })
        : new Response(null, { status: 404 });
    }
    if (path.endsWith("/reserve")) {
      return Response.json(reserve);
    }
    if (path.endsWith("/issuance-requests")) {
      return Response.json(requests);
    }
    if (path.endsWith("/account-freezes")) {
      return Response.json(freezes);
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

  it("warns that the desk owes premiums, without counting what clients owe", async () => {
    const soldByAClient = { ...waitingTrade, buyer: "desk", seller: "client-7" };
    ledger({
      trades: [
        waitingTrade,
        { ...soldByAClient, tradeId: "t2", premium: 100.5 },
        { ...soldByAClient, tradeId: "t3", premium: 20 },
      ],
    });

    const warning = (await tradesSection()).getByRole("alert");
    expect(withPlainSpaces(warning.textContent ?? "")).toBe(
      i18next.t("tokens.settlements.deskOwes", { count: 2, tokens: units.format(120.5) }),
    );
  });

  it("holds the warning back while settlements are, and raises it again once they reopen", async () => {
    const opening: SettlementOpening = { ...held, peg: "Lost", isOpen: false };
    const { queries } = ledger({ opening, trades: [{ ...waitingTrade, buyer: "desk", seller: "client-7" }] });
    expect((await tradesSection()).getByRole("alert")).toHaveTextContent(
      i18next.t("tokens.settlements.peg.Lost", { token: "USDC" }),
    );

    Object.assign(opening, held);
    await queries.invalidateQueries();
    const warningOnTheDebt = i18next.t("tokens.settlements.deskOwes", { count: 1, tokens: units.format(431.25) });
    await waitFor(async () =>
      expect(withPlainSpaces((await tradesSection()).getByRole("alert").textContent ?? "")).toBe(warningOnTheDebt),
    );

    opening.peg = "Strained";
    await queries.invalidateQueries();
    await waitFor(async () =>
      expect((await tradesSection()).getByRole("status")).toHaveTextContent(
        i18next.t("tokens.settlements.peg.Strained", { token: "USDC" }),
      ),
    );
    expect(withPlainSpaces((await tradesSection()).getByRole("alert").textContent ?? "")).toBe(warningOnTheDebt);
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

  it("says that an issuance recorded from the form still needs another trader", async () => {
    ledger();
    const form = await record("issuances", "10");

    expect(await form.findByRole("status")).toHaveTextContent(i18next.t("tokens.movement.requested", { amount: "10" }));
  });

  it("approves the issuance somebody else asked for, under its own name, and leaves mine to another trader", async () => {
    const { answer, movements } = ledger({
      requests: [request, { ...request, movementId: "mine", amount: 40, youMayApprove: false }],
    });
    const requests = await region(i18next.t("tokens.issuances.title"));
    const [, theirs, mine] = requests.getAllByRole("row");
    expect(theirs).toHaveTextContent("300");
    expect(theirs).toHaveTextContent("alice");
    expect(within(mine as HTMLElement).getByText(i18next.t("tokens.issuances.awaitsAnother"))).toBeInTheDocument();
    const reads = () => answer.mock.calls.filter(([path]) => path.endsWith("/issuance-requests")).length;

    fireEvent.click(requests.getByRole("button", { name: i18next.t("tokens.issuances.approve") }));

    await waitFor(() => expect(reads()).toBe(2));
    expect(movements()).toEqual([
      { path: `/api/token-ledger/issuances/${request.movementId}`, body: { account: "client-7", amount: 300 } },
    ]);
  });

  it("tells why an issuance could not be approved", async () => {
    ledger({ requests: [request] }, () => Response.json({ title: "ReserveOutOfBalance" }, { status: 409 }));
    const requests = await region(i18next.t("tokens.issuances.title"));
    fireEvent.click(requests.getByRole("button", { name: i18next.t("tokens.issuances.approve") }));

    expect(await requests.findByRole("alert")).toHaveTextContent(
      i18next.t("tokens.movement.refusals.ReserveOutOfBalance"),
    );
  });

  it("freezes an account with a reason", async () => {
    const { movements } = ledger();
    const form = within(await screen.findByRole("form", { name: i18next.t("tokens.freezes.form") }));
    const freezeButton = form.getByRole("button", { name: i18next.t("tokens.freezes.freeze") });
    const reason = form.getByLabelText(i18next.t("tokens.freezes.reason"));
    fireEvent.change(reason, { target: { value: "  " } });
    expect(freezeButton).toBeDisabled();
    fireEvent.change(reason, { target: { value: " suspicious orders " } });
    fireEvent.click(freezeButton);

    await waitFor(() => expect(reason).toHaveValue(""));
    expect(movements()).toEqual([
      { path: "/api/token-ledger/account-freezes/desk", body: { reason: "suspicious orders" } },
    ]);
  });

  it("opens a frozen account from the list and releases it with a reason", async () => {
    const { movements } = ledger({ freezes: [freeze] });
    const frozen = await region(i18next.t("tokens.freezes.title"));
    expect(frozen.getByRole("listitem")).toHaveTextContent("suspicious orders");
    fireEvent.click(frozen.getByRole("button", { name: "client-7" }));

    const release = await screen.findByRole("button", { name: i18next.t("tokens.freezes.lift") });
    expect((await accountSection()).getByRole("alert")).toHaveTextContent(
      i18next.t("tokens.freezes.frozen", { person: "alice", reason: "suspicious orders" }),
    );
    fireEvent.change(screen.getByLabelText(i18next.t("tokens.freezes.reason")), { target: { value: "checked" } });
    fireEvent.click(release);

    await waitFor(() => expect(movements()).toHaveLength(1));
    expect(movements()[0]).toEqual({
      path: "/api/token-ledger/account-freeze-lifts/client-7",
      body: { reason: "checked" },
    });
  });

  it("leaves the release of an account to another trader than the one who froze it", async () => {
    ledger({ freezes: [{ ...freeze, accountId: "desk", youMayLift: false }] });

    expect(await screen.findByText(i18next.t("tokens.freezes.awaitsAnother"))).toBeInTheDocument();
    expect(screen.queryByRole("form", { name: i18next.t("tokens.freezes.form") })).toBeNull();
  });

  it("tells why a freeze was refused", async () => {
    ledger({}, () => Response.json({ title: "AlreadyFrozen" }, { status: 409 }));
    fireEvent.change(await screen.findByLabelText(i18next.t("tokens.freezes.reason")), { target: { value: "again" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("tokens.freezes.freeze") }));

    expect(await screen.findByText(i18next.t("tokens.movement.refusals.AlreadyFrozen"))).toBeInTheDocument();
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
