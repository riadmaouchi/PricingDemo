import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { OwnTokenAccount, type OwnTokenAccountReading } from "./OwnTokenAccount";
import { ownTokenAccountPath } from "./useOwnTokenAccount";

const { units, appointment } = formattersFor("fr");
const dueAt = "2026-12-27T04:00:00Z";
const recordedAt = "2026-12-27T03:00:00Z";

const covered: OwnTokenAccountReading = {
  balance: 1_250.5,
  dollarsAwaitingIssuance: 300,
  pledged: 200,
  margin: { isMeasured: true, required: 95, collateralValue: 198, tokensMissing: 0, callDueAt: null },
  settlementsAreOpen: true,
  isFrozen: false,
  movements: [],
  settlements: [],
};
const settlement = {
  underlyingSymbol: "BTC",
  expiryDate: "2027-01-29",
  strike: 62_000,
  right: "Put",
  quantity: 2,
  premium: 431.25,
  tradedAt: recordedAt,
};

function show(answer: () => Response) {
  const read = vi.fn(async (_path: string) => answer());
  vi.stubGlobal("fetch", read);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <OwnTokenAccount />
    </QueryClientProvider>,
  );
  return read;
}

const account = async () => within(await screen.findByRole("region", { name: i18next.t("ownTokens.title") }));
const figure = async (name: "balance" | "pledged" | "marginRequired" | "awaitingIssuance") =>
  (await account()).getByText(i18next.t(`ownTokens.${name}`), { selector: "dt" }).nextElementSibling?.textContent;
const lines = async (title: "settlements" | "movements") => {
  const summary = (await account()).getByText(i18next.t(`ownTokens.${title}`));
  return Array.from(summary.parentElement?.querySelectorAll("li") ?? []).map((line) =>
    Array.from(line.children).map((part) => part.textContent),
  );
};

describe("token account of a client", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows what is available, pledged, required and deposited, without any warning when all is well", async () => {
    const read = show(() => Response.json(covered));

    expect(await figure("balance")).toBe(units.format(1_250.5));
    expect(await figure("pledged")).toBe("200");
    expect(await figure("marginRequired")).toBe("95");
    expect(await figure("awaitingIssuance")).toBe("300");
    const shown = await account();
    expect(shown.queryByRole("alert")).toBeNull();
    expect(shown.queryByRole("status")).toBeNull();
    expect(shown.queryByText(i18next.t("ownTokens.settlements"))).toBeNull();
    expect(shown.queryByText(i18next.t("ownTokens.movements"))).toBeNull();
    expect(read.mock.calls[0]?.[0]).toBe(ownTokenAccountPath);
  });

  it("asks for the missing collateral and says before when", async () => {
    show(() => Response.json({ ...covered, margin: { ...covered.margin, tokensMissing: 60.5, callDueAt: dueAt } }));

    expect((await account()).getByRole("alert")).toHaveTextContent(
      i18next.t("ownTokens.marginCall", {
        missing: units.format(60.5),
        due: appointment.format(Date.parse(dueAt)),
      }),
    );
  });

  it("tells a client that its account is on hold", async () => {
    show(() => Response.json({ ...covered, isFrozen: true }));

    expect((await account()).getByRole("alert")).toHaveTextContent(i18next.t("ownTokens.frozen"));
  });

  it("says when the margin is unknown and when settlements are held back", async () => {
    show(() =>
      Response.json({
        ...covered,
        settlementsAreOpen: false,
        margin: { isMeasured: false, required: null, collateralValue: 190, tokensMissing: null, callDueAt: null },
      }),
    );

    const warnings = (await account()).getAllByRole("status").map((warning) => warning.textContent);
    expect(warnings).toEqual([i18next.t("ownTokens.marginUnknown"), i18next.t("ownTokens.settlementsClosed")]);
    expect(await figure("marginRequired")).toBe(i18next.t("ownTokens.notMeasured"));
  });

  it("tells for each trade whether it is settled and who has to pay", async () => {
    show(() =>
      Response.json({
        ...covered,
        settlements: [
          { ...settlement, tradeId: "t1", isBought: true, settledAt: recordedAt },
          { ...settlement, tradeId: "t2", isBought: true, settledAt: null },
          { ...settlement, tradeId: "t3", isBought: false, right: "Call", settledAt: null },
        ],
      }),
    );

    const shown = await lines("settlements");
    expect(shown.map(([, premium]) => premium)).toEqual(Array(3).fill(units.format(431.25)));
    expect(shown.map(([, , state]) => state)).toEqual([
      i18next.t("ownTokens.settled"),
      i18next.t("ownTokens.awaitingYourPayment"),
      i18next.t("ownTokens.awaitingTheDesk"),
    ]);
    expect(shown[1]?.[0]).toMatch(
      new RegExp(`^${i18next.t("trades.sides.Buy")} 2 BTC .* ${i18next.t("trades.rights.Put")}$`),
    );
    expect(shown[2]?.[0]).toMatch(
      new RegExp(`^${i18next.t("trades.sides.Sell")} .* ${i18next.t("trades.rights.Call")}$`),
    );
  });

  it("names each movement from the side of the client", async () => {
    const movement = { amount: 40, recordedAt };
    show(() =>
      Response.json({
        ...covered,
        movements: [
          { ...movement, movementId: "m1", kind: "Transfer", isReceived: true },
          { ...movement, movementId: "m2", kind: "Transfer", isReceived: false },
          { ...movement, movementId: "m3", kind: "PledgeRelease", isReceived: true },
        ],
      }),
    );

    expect(await lines("movements")).toEqual(
      (["Received", "Sent", "PledgeRelease"] as const).map((kind) => [
        i18next.t(`ownTokens.kinds.${kind}`),
        "40",
        appointment.format(Date.parse(recordedAt)),
      ]),
    );
  });

  it("stays quiet while it reads and says when the account cannot be read", async () => {
    show(() => new Response(null, { status: 503 }));

    expect(screen.queryByText(i18next.t("ownTokens.unavailable"))).toBeNull();
    await waitFor(() => expect(screen.getByText(i18next.t("ownTokens.unavailable"))).toBeInTheDocument());
    expect(screen.queryByRole("region")).toBeNull();
  });
});
