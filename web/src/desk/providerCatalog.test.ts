import { describe, expect, it } from "vitest";
import { calibrationStatusOf, marketDataProviders } from "./providerCatalog";

describe("market data providers shown on the desk", () => {
  it("name every venue and source with its website and the feeds it gives", () => {
    expect(
      marketDataProviders.map(({ id, name, website, sections, feeds }) => [id, name, website, sections, feeds ?? []]),
    ).toEqual([
      ["deribit", "Deribit", "https://www.deribit.com", ["listings", "spot", "volatility"], ["dvol"]],
      ["okx", "OKX", "https://www.okx.com", ["listings", "spot"], []],
      ["bybit", "Bybit", "https://www.bybit.com", ["listings", "spot"], []],
      ["binance", "Binance", "https://www.binance.com", ["listings", "spot", "volatility"], ["realizedVolatility"]],
      ["coinbase", "Coinbase", "https://www.coinbase.com", ["spot"], []],
      ["kraken", "Kraken", "https://www.kraken.com", ["spot"], []],
      ["bitstamp", "Bitstamp", "https://www.bitstamp.net", ["spot"], []],
      ["fred", "FRED · St. Louis Fed", "https://fred.stlouisfed.org/series/DGS3MO", ["rates"], ["treasuryBill"]],
    ]);
  });

  it("call a calibration that calibrated nothing unavailable", () => {
    expect(calibrationStatusOf([{ isCalibrated: false } as never])).toBe("unavailable");
    expect(calibrationStatusOf([])).toBe("unavailable");
  });
});
