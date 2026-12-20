import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import { PriceScale } from "./PriceScale";
import { quoteStream } from "./quoteStreams.testkit";

describe("price scale of the workbench", () => {
  it("lists the screen, my prices and the desk fair from the lowest, each in ticks of the fair, and marks them on one axis", () => {
    render(
      <PriceScale
        stream={quoteStream({
          TheoreticalValue: 100,
          TickSize: "5",
          ScreenBid: "90",
          ScreenAsk: "115",
          Bid: "95",
          Ask: "105",
        })}
      />,
    );
    const formatters = formattersFor("fr");

    const scale = screen.getByRole("figure", { name: i18next.t("blotter.priceScale.title") });
    expect(
      within(scale)
        .getAllByRole("listitem")
        .map((item) => item.textContent?.replace(/\s/g, " ")),
    ).toEqual(
      (
        [
          ["screenBid", 90, -2],
          ["myBid", 95, -1],
          ["fair", 100, 0],
          ["myAsk", 105, 1],
          ["screenAsk", 115, 3],
        ] as const
      ).map(([mark, price, ticks]) =>
        `${i18next.t(`blotter.priceScale.${mark}`)} ${formatters.price.format(price)} ${i18next.t("blotter.priceScale.ticks", { ticks: formatters.ticks.format(ticks) })}`.replace(
          /\s/g,
          " ",
        ),
      ),
    );
    expect(scale.querySelectorAll(".price-scale-mark")).toHaveLength(5);
  });

  it("draws nothing with the fair alone", () => {
    render(
      <PriceScale
        stream={quoteStream({
          TheoreticalValue: 100,
          TickSize: "5",
          ScreenBid: null,
          ScreenAsk: null,
          Bid: null,
          Ask: null,
        })}
      />,
    );

    expect(screen.queryByRole("figure")).toBeNull();
  });
});
