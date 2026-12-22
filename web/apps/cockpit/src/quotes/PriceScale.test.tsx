import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { PriceScale } from "./PriceScale";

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

  const pricedRequest = quoteStream({
    TheoreticalValue: 100,
    TickSize: "5",
    ScreenBid: "90",
    ScreenAsk: "115",
    Bid: "95",
    Ask: "105",
  });
  const handleOf = (mark: "myBid" | "myAsk") =>
    screen.getByRole("slider", { name: i18next.t(`blotter.priceScale.${mark}`) });

  it("shows no handle when the request cannot be priced by hand", () => {
    render(<PriceScale stream={pricedRequest} />);

    expect(screen.queryByRole("slider")).toBeNull();
  });

  it("moves my bid one tick with an arrow and five with shift, shows the target at once and never lets it cross my ask", async () => {
    const onPriceManually = vi.fn(() => new Promise<void>(() => {}));
    render(<PriceScale stream={pricedRequest} onPriceManually={onPriceManually} />);
    const bid = handleOf("myBid");

    expect(bid).toHaveAttribute("aria-valuenow", "95");
    expect(bid).toHaveAttribute("aria-valuemax", "100");
    fireEvent.keyDown(bid, { key: "ArrowRight" });

    expect(onPriceManually).toHaveBeenLastCalledWith("100.00", "105.00");
    await waitFor(() => expect(handleOf("myBid")).toHaveAttribute("aria-valuenow", "100"));
    expect(handleOf("myBid")).toHaveAttribute("data-pending", "true");
    fireEvent.keyDown(handleOf("myBid"), { key: "ArrowRight" });
    expect(onPriceManually).toHaveBeenCalledTimes(1);
    fireEvent.keyDown(handleOf("myBid"), { key: "ArrowLeft", shiftKey: true });
    expect(onPriceManually).toHaveBeenLastCalledWith("75.00", "105.00");
    fireEvent.keyDown(handleOf("myBid"), { key: "Tab" });
    expect(onPriceManually).toHaveBeenCalledTimes(2);
  });

  it("puts my ask back and tells why when the desk refuses the price", async () => {
    const onFailure = vi.fn();
    const onPriceManually = vi.fn(() => Promise.reject(new Error("HubException: manualAskBelowFair")));
    render(<PriceScale stream={pricedRequest} onPriceManually={onPriceManually} onFailure={onFailure} />);

    fireEvent.keyDown(handleOf("myAsk"), { key: "ArrowLeft" });

    await waitFor(() => expect(onFailure).toHaveBeenCalledWith("manualAskBelowFair"));
    expect(handleOf("myAsk")).toHaveAttribute("aria-valuenow", "105");
    expect(handleOf("myAsk")).toHaveAttribute("data-pending", "false");
  });

  it("drags my ask along the axis and sends the tick it is released on", () => {
    const onPriceManually = vi.fn(() => Promise.resolve());
    render(<PriceScale stream={pricedRequest} onPriceManually={onPriceManually} />);
    const ask = handleOf("myAsk");
    vi.spyOn(ask.parentElement as HTMLElement, "getBoundingClientRect").mockReturnValue({
      left: 100,
      width: 700,
    } as DOMRect);

    fireEvent.pointerDown(ask, { clientX: 500, pointerId: 1 });
    fireEvent.pointerMove(ask, { clientX: 800, pointerId: 1 });
    expect(handleOf("myAsk")).toHaveAttribute("aria-valuenow", "120");
    expect(onPriceManually).not.toHaveBeenCalled();
    fireEvent.pointerUp(ask, { clientX: 800, pointerId: 1 });

    expect(onPriceManually).toHaveBeenCalledWith("95.00", "120.00");
  });

  it("sends nothing when a handle is released where it was taken", () => {
    const onPriceManually = vi.fn(() => Promise.resolve());
    render(<PriceScale stream={pricedRequest} onPriceManually={onPriceManually} />);
    const bid = handleOf("myBid");

    fireEvent.pointerDown(bid, { clientX: 200, pointerId: 1 });
    fireEvent.pointerUp(bid, { clientX: 200, pointerId: 1 });

    expect(onPriceManually).not.toHaveBeenCalled();
  });
});
