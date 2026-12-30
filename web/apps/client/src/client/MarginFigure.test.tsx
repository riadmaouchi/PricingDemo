import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { MarginFigure } from "./MarginFigure";
import type { OwnTokenAccountReading } from "./OwnTokenAccount";

const { units } = formattersFor("fr");
const marginOf = (margin: Partial<OwnTokenAccountReading["margin"]>) => ({
  margin: {
    isMeasured: true,
    required: 0,
    collateralValue: 2_000,
    tokensMissing: 0,
    callDueAt: null,
    ...margin,
  },
});

function show(answer: () => Response) {
  vi.stubGlobal(
    "fetch",
    vi.fn(async () => answer()),
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <dl>
        <MarginFigure />
      </dl>
    </QueryClientProvider>,
  );
}

const told = () => screen.getAllByRole("definition").map((definition) => definition.textContent);

describe("margin beside the value of a client's portfolio", () => {
  afterEach(() => vi.unstubAllGlobals());

  it.each([
    ["none", marginOf({}), "0"],
    ["covered", marginOf({ required: 1_500 }), units.format(1_500)],
    ["missing", marginOf({ required: 2_500, tokensMissing: 500 }), units.format(2_500)],
  ] as const)("tells the collateral required and that it is %s", async (state, account, required) => {
    show(() => Response.json(account));

    await waitFor(() =>
      expect(told()).toEqual([required, i18next.t(`ownTokens.margins.${state}`, { missing: units.format(500) })]),
    );
  });

  it("never shows a margin that was not measured or could not be read", async () => {
    show(() => Response.json(marginOf({ isMeasured: false, required: null })));
    expect(told()).toEqual(["—", i18next.t("ownTokens.margins.unknown")]);
    await act(async () => {});
    expect(told()).toEqual(["—", i18next.t("ownTokens.margins.unknown")]);
  });
});
