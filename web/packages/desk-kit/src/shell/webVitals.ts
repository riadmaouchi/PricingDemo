import type { Metric } from "web-vitals";
import { antiForgeryHeaders } from "../gateway/gatewayRequests";

const webVitalsPath = "/bff/web-vitals";
export const maximumMeasurementsPerReport = 20;

export type WebVitalMeasurement = { name: Metric["name"]; value: number; rating: Metric["rating"] };

type Listen = (report: (metric: Metric) => void) => void;

export async function loadWebVitalListeners(): Promise<readonly Listen[]> {
  const { onCLS, onFCP, onINP, onLCP, onTTFB } = await import("web-vitals");
  return [onCLS, onFCP, onINP, onLCP, onTTFB];
}

export function sendToGateway(measurements: readonly WebVitalMeasurement[]): void {
  void fetch(webVitalsPath, {
    method: "POST",
    keepalive: true,
    credentials: "same-origin",
    headers: { ...antiForgeryHeaders, "Content-Type": "application/json" },
    body: JSON.stringify(measurements),
  }).catch(() => {});
}

export function reportWebVitals(
  send: (measurements: readonly WebVitalMeasurement[]) => void,
  listeners: readonly Listen[],
) {
  let pending: WebVitalMeasurement[] = [];
  const flush = () => {
    if (pending.length === 0) {
      return;
    }
    send(pending.slice(-maximumMeasurementsPerReport));
    pending = [];
  };
  for (const listen of listeners) {
    listen((metric) => pending.push({ name: metric.name, value: Math.max(0, metric.value), rating: metric.rating }));
  }
  const flushWhenHidden = () => {
    if (document.visibilityState === "hidden") {
      flush();
    }
  };
  document.addEventListener("visibilitychange", flushWhenHidden);
  window.addEventListener("pagehide", flush);
  return () => {
    document.removeEventListener("visibilitychange", flushWhenHidden);
    window.removeEventListener("pagehide", flush);
    flush();
  };
}
