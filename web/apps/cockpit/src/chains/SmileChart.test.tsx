import type { SmilePoint } from "@pricing/desk-kit/chains/marketPosition";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { render, screen } from "@testing-library/react";
import i18next from "i18next";
import type uPlot from "uplot";

type ChartDouble = {
  options: uPlot.Options;
  target: HTMLElement;
  data: uPlot.AlignedData[];
  sizes: { width: number; height: number }[];
  destroyed: boolean;
};

const charts = vi.hoisted(() => ({ created: [] as ChartDouble[] }));

vi.mock("uplot", () => ({
  default: class {
    private readonly double: ChartDouble;

    constructor(options: uPlot.Options, data: uPlot.AlignedData, target: HTMLElement) {
      this.double = { options, target, data: [data], sizes: [], destroyed: false };
      charts.created.push(this.double);
    }

    setData(data: uPlot.AlignedData) {
      this.double.data.push(data);
    }

    setSize(size: { width: number; height: number }) {
      this.double.sizes.push(size);
    }

    destroy() {
      this.double.destroyed = true;
    }
  },
}));

const resizeObservers = vi.hoisted(() => ({
  created: [] as { callback: () => void; observed: Element[]; disconnected: boolean }[],
}));

class ResizeObserverThatRecords {
  private readonly record: { callback: () => void; observed: Element[]; disconnected: boolean };

  constructor(callback: () => void) {
    this.record = { callback, observed: [], disconnected: false };
    resizeObservers.created.push(this.record);
  }

  observe(element: Element) {
    this.record.observed.push(element);
  }

  unobserve() {}

  disconnect() {
    this.record.disconnected = true;
  }
}

const { default: SmileChart } = await import("./SmileChart");

const formatters = formattersFor("fr");
const quotedStrike: SmilePoint = { strike: 60_000, model: 0.5, bid: 0.48, mid: 0.5, ask: 0.52, mark: 0.51 };
const unquotedStrike: SmilePoint = {
  strike: 70_000,
  model: Number.NaN,
  bid: Number.NaN,
  mid: Number.NaN,
  ask: Number.NaN,
  mark: Number.NaN,
};

function latestChart(): ChartDouble {
  const chart = charts.created.at(-1);
  if (!chart) {
    throw new Error("no chart was drawn");
  }
  return chart;
}

function series(index: number): uPlot.Series {
  const found = latestChart().options.series[index];
  if (!found) {
    throw new Error(`no series ${index}`);
  }
  return found;
}

function axis(index: number): uPlot.Axis {
  const found = latestChart().options.axes?.[index];
  if (!found) {
    throw new Error(`no axis ${index}`);
  }
  return found;
}

const plot = {} as uPlot;
const shownValue = (seriesIndex: number, value: number | null) =>
  (
    series(seriesIndex).value as (self: uPlot, rawValue: number | null, seriesIdx: number, idx: number | null) => string
  )(plot, value, seriesIndex, 0);
const tickLabels = (axisIndex: number, ticks: number[]) =>
  (
    axis(axisIndex).values as (
      self: uPlot,
      splits: number[],
      axisIdx: number,
      foundSpace: number,
      foundIncr: number,
    ) => string[]
  )(plot, ticks, axisIndex, 0, 0);

describe("smile chart", () => {
  beforeEach(() => {
    charts.created.length = 0;
    resizeObservers.created.length = 0;
    window.ResizeObserver = ResizeObserverThatRecords as unknown as typeof ResizeObserver;
    document.documentElement.removeAttribute("style");
  });

  it("names the figure and tells the trader when no strike is quoted", () => {
    const { rerender } = render(<SmileChart points={[]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    expect(screen.getByRole("figure", { name: i18next.t("smile.title") })).toBeInTheDocument();
    expect(screen.getByText(i18next.t("smile.title"))).toHaveClass("panel-title");
    expect(screen.getByText(i18next.t("smile.noMarket"))).toHaveClass("panel-hint");

    rerender(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    expect(screen.queryByText(i18next.t("smile.noMarket"))).not.toBeInTheDocument();
  });

  it("draws once into its container, marked with the theme it was painted with", () => {
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="day" />);

    expect(charts.created).toHaveLength(1);
    expect(latestChart().target).toBe(screen.getByTestId("smile-chart"));
    expect(screen.getByTestId("smile-chart").dataset.paintedWithTheme).toBe("day");
    expect(latestChart().data[0]).toEqual([[], [], [], [], [], []]);
  });

  it("plots each strike's bid, mid, ask and mark, gaps for what is missing, and the model or the flat volatility", () => {
    render(
      <SmileChart points={[quotedStrike, unquotedStrike]} modelVolatility={0.45} spotPrice={60_000} theme="night" />,
    );

    expect(latestChart().data.at(-1)).toEqual([
      [60_000, 70_000],
      [0.48, null],
      [0.5, null],
      [0.52, null],
      [0.51, null],
      [0.5, 0.45],
    ]);
  });

  it("leaves the model line empty where neither the strike nor the chain has a volatility", () => {
    render(<SmileChart points={[unquotedStrike]} modelVolatility={Number.NaN} spotPrice={60_000} theme="night" />);

    expect(latestChart().data.at(-1)?.[5]).toEqual([null]);
  });

  it("sizes the chart to its container, 170 pixels high, without dragging nor a time axis", () => {
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    const options = latestChart().options;
    expect(options.width).toBe(600);
    expect(options.height).toBe(170);
    expect(options.cursor?.drag).toEqual({ x: false, y: false });
    expect(options.scales?.x?.time).toBe(false);
    expect(options.legend?.show).toBe(true);
    expect(options.legend?.markers?.width).toBe(0);
  });

  it("colours each legend marker like its line, and leaves a line without colour transparent", () => {
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    const fill = latestChart().options.legend?.markers?.fill as (self: uPlot, seriesIdx: number) => string;
    const withLines = { series: [{}, { stroke: "#0a0" }] } as unknown as uPlot;

    expect(fill(withLines, 1)).toBe("#0a0");
    expect(fill(withLines, 0)).toBe("transparent");
    expect(fill(withLines, 7)).toBe("transparent");
  });

  it("labels strikes and volatilities in the trader's language on both axes", () => {
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    expect(tickLabels(0, [60_000, 65_000.5])).toEqual([
      formatters.strike.format(60_000),
      formatters.strike.format(65_000.5),
    ]);
    expect(tickLabels(1, [0.25, 0.5])).toEqual([formatters.volatility.format(0.25), formatters.volatility.format(0.5)]);
    expect(axis(1).size).toBe(60);
    expect(axis(0).grid).toEqual({ stroke: "currentColor", width: 1 });
    expect(axis(1).grid).toEqual({ stroke: "currentColor", width: 1 });
  });

  it("names every line and shows its value under the cursor, or a dash where there is none", () => {
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    expect(latestChart().options.series.map((line) => line.label)).toEqual([
      i18next.t("smile.strike"),
      i18next.t("measures.BidImpliedVolatility"),
      i18next.t("measures.MidImpliedVolatility"),
      i18next.t("measures.AskImpliedVolatility"),
      i18next.t("measures.MarkImpliedVolatility"),
      i18next.t("board.modelVolatility"),
    ]);
    expect(shownValue(0, 60_000)).toBe(formatters.strike.format(60_000));
    expect(shownValue(0, null)).toBe("—");
    for (const line of [1, 2, 3, 4, 5]) {
      expect(shownValue(line, 0.5)).toBe(formatters.volatility.format(0.5));
      expect(shownValue(line, null)).toBe("—");
    }
  });

  it("dashes the bid and ask, thickens the mid and the model, and dots the venue marks", () => {
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    expect([1, 2, 3, 4, 5].map((line) => [series(line).width, series(line).dash])).toEqual([
      [1, [4, 4]],
      [2, undefined],
      [1, [4, 4]],
      [1, undefined],
      [2, undefined],
    ]);
    expect(series(4).points).toEqual({ show: true, size: 3 });
  });

  it("paints with the colours of the current theme", () => {
    for (const [name, colour] of [
      ["--text-muted", "#101010"],
      ["--border", "#202020"],
      ["--positive", "#303030"],
      ["--text", "#404040"],
      ["--negative", "#505050"],
      ["--model-curve", "#606060"],
    ] as const) {
      document.documentElement.style.setProperty(name, ` ${colour} `);
    }
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />);

    expect(axis(0).stroke).toBe("#101010");
    expect(axis(1).stroke).toBe("#101010");
    expect(axis(0).grid?.stroke).toBe("#202020");
    expect([1, 2, 3, 4, 5].map((line) => series(line).stroke)).toEqual([
      "#303030",
      "#404040",
      "#505050",
      "#101010",
      "#606060",
    ]);
  });

  it("moves the line of the spot without making the chart again", () => {
    const { rerender } = render(
      <SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />,
    );
    const updates = latestChart().data.length;
    rerender(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={61_000} theme="night" />);

    const valToPos = vi.fn(() => 0);
    const context = {
      save() {},
      setLineDash() {},
      beginPath() {},
      moveTo() {},
      lineTo() {},
      stroke() {},
      restore() {},
    };
    const hooks = latestChart().options.hooks?.draw;
    const draw = (Array.isArray(hooks) ? hooks[0] : hooks) as (self: uPlot) => void;
    draw({ ctx: context, bbox: { left: 0, top: 0, width: 1, height: 1 }, valToPos } as unknown as uPlot);

    expect(charts.created).toHaveLength(1);
    expect(latestChart().data.length).toBeGreaterThan(updates);
    expect(valToPos).toHaveBeenCalledWith(61_000, "x", true);
  });

  it("draws the spot as a dashed vertical line across the plot", () => {
    document.documentElement.style.setProperty("--model-curve", "#606060");
    render(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={61_000} theme="night" />);

    const calls: unknown[][] = [];
    const context = new Proxy({} as Record<string, unknown>, {
      get:
        (_, property) =>
        (...args: unknown[]) =>
          calls.push([property, ...args]),
      set: (_, property, value) => {
        calls.push(["set", property, value]);
        return true;
      },
    });
    const drawn = {
      valToPos: (value: number, scale: string, canvasPixels: boolean) =>
        value === 61_000 && scale === "x" && canvasPixels ? 123 : -1,
      ctx: context,
      bbox: { top: 10, height: 100, left: 0, width: 0 },
    } as unknown as uPlot;
    const hooks = latestChart().options.hooks?.draw;
    const draw = (Array.isArray(hooks) ? hooks[0] : hooks) as (self: uPlot) => void;

    draw(drawn);

    expect(calls).toEqual([
      ["save"],
      ["set", "strokeStyle", "#606060"],
      ["setLineDash", [2, 4]],
      ["beginPath"],
      ["moveTo", 123, 10],
      ["lineTo", 123, 110],
      ["stroke"],
      ["restore"],
    ]);
  });

  it("marks the strikes in focus with a plain line, those of the latest drawing", () => {
    document.documentElement.style.setProperty("--brand", "#707070");
    const chartWith = (chosenStrikes: number[]) => (
      <SmileChart
        points={[quotedStrike]}
        modelVolatility={0.5}
        spotPrice={61_000}
        theme="night"
        chosenStrikes={chosenStrikes}
      />
    );
    const { rerender } = render(chartWith([1]));
    rerender(chartWith([60_000, 70_000]));

    const lines: number[] = [];
    const context = {
      strokeStyle: "",
      save: () => {},
      restore: () => {},
      beginPath: () => {},
      stroke: () => {},
      moveTo: (x: number) => lines.push(x),
      lineTo: (x: number) => lines.push(x),
    };
    const drawn = { valToPos: (value: number) => value / 1_000, ctx: context, bbox: { top: 10, height: 100 } };
    const hooks = latestChart().options.hooks?.draw;
    const draw = (Array.isArray(hooks) ? hooks[1] : hooks) as (self: uPlot) => void;
    draw(drawn as unknown as uPlot);

    expect(lines).toEqual([60, 60, 70, 70]);
    expect(context.strokeStyle).toBe("#707070");
  });

  it("follows the width of its container and lets the chart go when it leaves the desk", () => {
    const { unmount } = render(
      <SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />,
    );
    const observer = resizeObservers.created.at(-1);
    const container = screen.getByTestId("smile-chart");
    Object.defineProperty(container, "clientWidth", { configurable: true, value: 420 });

    observer?.callback();

    expect(observer?.observed).toEqual([container]);
    expect(latestChart().sizes).toEqual([{ width: 420, height: 170 }]);

    const chart = latestChart();
    unmount();

    expect(observer?.disconnected).toBe(true);
    expect(chart.destroyed).toBe(true);
  });

  it("paints the chart again when the theme changes, letting the previous one go", () => {
    const { rerender } = render(
      <SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />,
    );
    const first = latestChart();

    rerender(<SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="day" />);

    expect(first.destroyed).toBe(true);
    expect(charts.created).toHaveLength(2);
    expect(screen.getByTestId("smile-chart").dataset.paintedWithTheme).toBe("day");
    expect(resizeObservers.created[0]?.disconnected).toBe(true);
  });

  it("gives the new data to the chart on every render without drawing it again", () => {
    const { rerender } = render(
      <SmileChart points={[quotedStrike]} modelVolatility={0.5} spotPrice={60_000} theme="night" />,
    );

    rerender(
      <SmileChart points={[{ ...quotedStrike, mid: 0.55 }]} modelVolatility={0.5} spotPrice={60_000} theme="night" />,
    );

    expect(charts.created).toHaveLength(1);
    expect(latestChart().data.at(-1)?.[2]).toEqual([0.55]);
  });
});
