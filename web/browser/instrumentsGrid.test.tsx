import { render, screen, waitFor } from "@testing-library/react";
import { userEvent } from "vitest/browser";
import type { OptionContractPage, OptionContractRow } from "../apps/cockpit/src/instruments/contractPageCursors";
import InstrumentsGrid from "../apps/cockpit/src/instruments/InstrumentsGrid";

const listed: OptionContractRow[] = Array.from({ length: 500 }, (_, index) => ({
  optionId: `id-${index}`,
  symbol: `BTC-${String(index).padStart(3, "0")}`,
  underlyingSymbol: "BTC",
  right: index % 2 === 0 ? 0 : 1,
  strike: 30_000 + index * 200,
  expiryDate: "2099-12-25",
}));

function referentialAnswering(isUnanswered: (request: number) => boolean = () => false) {
  const askedAfter: (string | null)[] = [];
  vi.stubGlobal("fetch", async (address: string) => {
    const query = new URL(address, location.href).searchParams;
    const after = query.get("afterSymbol");
    askedAfter.push(after);
    if (isUnanswered(askedAfter.length)) {
      return new Response(null, { status: 503 });
    }
    const start = after === null ? 0 : listed.findIndex(({ symbol }) => symbol === after) + 1;
    const contracts = listed.slice(start, start + Number(query.get("pageSize")));
    const isLast = start + contracts.length === listed.length;
    const page: OptionContractPage = {
      contracts,
      nextPageAfterSymbol: isLast ? null : (contracts.at(-1)?.symbol ?? null),
    };
    return Response.json(page);
  });
  return askedAfter;
}

const showReferential = () =>
  render(
    <div style={{ width: 1200, height: 600 }}>
      <InstrumentsGrid underlyingSymbol="BTC" />
    </div>,
  );

function scrollTo(row: number) {
  const viewport = document.querySelector<HTMLElement>(".ag-grid-viewport");
  const height = document.querySelector<HTMLElement>(".ag-row")?.getBoundingClientRect().height;
  if (!viewport || !height) {
    throw new Error("the referential is not drawn");
  }
  viewport.scrollTop = row * height;
}

describe("the referential in a real browser", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("reads the next contracts only when the trader scrolls to them, down to the last one", async () => {
    const askedAfter = referentialAnswering();
    showReferential();
    await screen.findByText("BTC-000");
    expect(document.querySelectorAll(".ag-row").length).toBeLessThan(60);
    expect(askedAfter).toEqual([null]);

    scrollTo(200);
    await screen.findByText("BTC-200");
    expect(askedAfter).toEqual([null, "BTC-199"]);

    scrollTo(400);
    await screen.findByText("BTC-400");
    scrollTo(500);

    await screen.findByText("BTC-499");
    expect(askedAfter).toEqual([null, "BTC-199", "BTC-399"]);
    expect(screen.queryByText("BTC-000")).not.toBeInTheDocument();
  });

  it("shows the contracts read again after the trader retries a referential that did not answer", async () => {
    referentialAnswering((request) => request === 1);
    showReferential();

    await userEvent.click(await screen.findByRole("button", { name: "Try again" }));

    await screen.findByText("BTC-000");
    await waitFor(() => expect(screen.queryByRole("button", { name: "Try again" })).not.toBeInTheDocument());
  });
});
