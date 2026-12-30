import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import uPlot from "uplot";
import "uplot/dist/uPlot.min.css";
import type { SmilePoint } from "@pricing/desk-kit/chains/marketPosition";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { clippedQuotesOf, smileRangeOf } from "./smileScale";
import "./SmileChart.css";

function modelPointOf(model: number, modelVolatility: number): number | null {
  if (Number.isFinite(model)) {
    return model;
  }
  return Number.isFinite(modelVolatility) ? modelVolatility : null;
}

type SmileChartProps = {
  points: SmilePoint[];
  modelVolatility: number;
  spotPrice: number;
  theme: string;
  height?: number;
  chosenStrikes?: readonly number[];
};

const noChosenStrike: readonly number[] = [];

function cssColor(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || "currentColor";
}

export default function SmileChart({
  points,
  modelVolatility,
  spotPrice,
  theme,
  height = 170,
  chosenStrikes = noChosenStrike,
}: Readonly<SmileChartProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const container = useRef<HTMLDivElement>(null);
  const chart = useRef<uPlot | null>(null);
  const range = useRef(smileRangeOf(points, modelVolatility));
  range.current = smileRangeOf(points, modelVolatility);
  const clipped = useRef(clippedQuotesOf(points, range.current));
  clipped.current = clippedQuotesOf(points, range.current);
  const marked = useRef(chosenStrikes);
  marked.current = chosenStrikes;
  const spot = useRef(spotPrice);
  spot.current = spotPrice;
  const data: uPlot.AlignedData = [
    points.map((point) => point.strike),
    points.map((point) => (Number.isFinite(point.bid) ? point.bid : null)),
    points.map((point) => (Number.isFinite(point.mid) ? point.mid : null)),
    points.map((point) => (Number.isFinite(point.ask) ? point.ask : null)),
    points.map((point) => (Number.isFinite(point.mark) ? point.mark : null)),
    points.map((point) => modelPointOf(point.model, modelVolatility)),
  ];

  useEffect(() => {
    if (!container.current) {
      return;
    }
    container.current.dataset.paintedWithTheme = theme;
    const muted = cssColor("--text-muted");
    const grid = cssColor("--border");
    const percent = (value: number) => formatters.volatility.format(value);
    const options: uPlot.Options = {
      width: container.current.clientWidth || 600,
      height,
      legend: {
        show: true,
        markers: { width: 0, fill: (plot, seriesIndex) => String(plot.series[seriesIndex]?.stroke ?? "transparent") },
      },
      cursor: { drag: { x: false, y: false } },
      scales: {
        x: { time: false },
        y: {
          range: (_, dataMin, dataMax) => (range.current ? [range.current.min, range.current.max] : [dataMin, dataMax]),
        },
      },
      axes: [
        {
          stroke: muted,
          grid: { stroke: grid, width: 1 },
          values: (_, ticks) => ticks.map((tick) => formatters.strike.format(tick)),
        },
        { stroke: muted, grid: { stroke: grid, width: 1 }, values: (_, ticks) => ticks.map(percent), size: 60 },
      ],
      series: [
        { label: t("smile.strike"), value: (_, value) => (value == null ? "—" : formatters.strike.format(value)) },
        {
          label: t("measures.BidImpliedVolatility"),
          stroke: cssColor("--positive"),
          width: 1,
          dash: [4, 4],
          value: (_, value) => (value == null ? "—" : percent(value)),
        },
        {
          label: t("measures.MidImpliedVolatility"),
          stroke: cssColor("--text"),
          width: 2,
          value: (_, value) => (value == null ? "—" : percent(value)),
        },
        {
          label: t("measures.AskImpliedVolatility"),
          stroke: cssColor("--negative"),
          width: 1,
          dash: [4, 4],
          value: (_, value) => (value == null ? "—" : percent(value)),
        },
        {
          label: t("measures.MarkImpliedVolatility"),
          stroke: muted,
          width: 1,
          points: { show: true, size: 3 },
          value: (_, value) => (value == null ? "—" : percent(value)),
        },
        {
          label: t("board.modelVolatility"),
          stroke: cssColor("--model-curve"),
          width: 2,
          value: (_, value) => (value == null ? "—" : percent(value)),
        },
      ],
      hooks: {
        draw: [
          (plot) => {
            const x = plot.valToPos(spot.current, "x", true);
            const context = plot.ctx;
            context.save();
            context.strokeStyle = cssColor("--model-curve");
            context.setLineDash([2, 4]);
            context.beginPath();
            context.moveTo(x, plot.bbox.top);
            context.lineTo(x, plot.bbox.top + plot.bbox.height);
            context.stroke();
            context.restore();
          },
          (plot) => {
            const context = plot.ctx;
            context.save();
            context.strokeStyle = cssColor("--brand");
            context.lineWidth = 2 * devicePixelRatio;
            for (const strike of marked.current) {
              const x = plot.valToPos(strike, "x", true);
              context.beginPath();
              context.moveTo(x, plot.bbox.top);
              context.lineTo(x, plot.bbox.top + plot.bbox.height);
              context.stroke();
            }
            context.restore();
          },
          (plot) => {
            const context = plot.ctx;
            const size = 5 * devicePixelRatio;
            context.save();
            context.fillStyle = cssColor("--warning");
            for (const quote of clipped.current) {
              const x = plot.valToPos(quote.strike, "x", true);
              const edge = quote.side === "above" ? plot.bbox.top : plot.bbox.top + plot.bbox.height;
              const tip = quote.side === "above" ? edge : edge - size;
              const base = quote.side === "above" ? edge + size : edge;
              context.beginPath();
              context.moveTo(x, tip);
              context.lineTo(x - size, base);
              context.lineTo(x + size, base);
              context.closePath();
              context.fill();
            }
            context.restore();
          },
        ],
      },
    };
    chart.current = new uPlot(options, [[], [], [], [], [], []], container.current);
    const resize = new ResizeObserver(() => {
      if (container.current && chart.current) {
        chart.current.setSize({ width: container.current.clientWidth, height });
      }
    });
    resize.observe(container.current);
    return () => {
      resize.disconnect();
      chart.current?.destroy();
      chart.current = null;
    };
  }, [t, formatters, theme, height]);

  useEffect(() => {
    chart.current?.setData(data);
  });

  return (
    <figure className="smile-chart" aria-label={t("smile.title")}>
      <figcaption className="panel-title">{t("smile.title")}</figcaption>
      {points.length === 0 ? <p className="panel-hint">{t("smile.noMarket")}</p> : null}
      {clipped.current.length > 0 ? (
        <p className="smile-clipped">{t("smile.clipped", { count: clipped.current.length })}</p>
      ) : null}
      <div ref={container} data-testid="smile-chart" />
    </figure>
  );
}
