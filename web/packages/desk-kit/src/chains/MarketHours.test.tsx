import { render, screen } from "@testing-library/react";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import { screenSettled } from "../shell/screenSettled.testkit";
import { MarketHours } from "./MarketHours";

const onChristmas = Date.parse("2026-12-25T15:00:00Z");
const inSession = Date.parse("2026-12-28T15:00:00Z");
const opening = formattersFor("fr").appointment.format(Date.parse("2026-12-28T14:30:00Z"));

await import("./ClosedMarket");

async function view(underlyingSymbol: string, now: number) {
  render(
    <MarketHours underlyingSymbol={underlyingSymbol} now={now} className="notice">
      <span>age of the spot</span>
    </MarketHours>,
  );
  await screenSettled();
}

describe("the hours of a market", () => {
  it("says when a closed market opens instead of the age of its last price", async () => {
    await view("SPX", onChristmas);

    const notice = screen.getByText(i18next.t("board.closed", { opening }));
    expect(notice).toHaveClass("notice");
    expect(screen.queryByText("age of the spot")).not.toBeInTheDocument();
  });

  it.each([
    ["an open index", "SPX", inSession],
    ["a market that never closes", "BTC", onChristmas],
  ])("leaves the age of the last price of %s", async (_market, underlyingSymbol, now) => {
    await view(underlyingSymbol, now);

    expect(screen.getByText("age of the spot")).toBeVisible();
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });
});
