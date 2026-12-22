import { afterEach, describe, expect, it, vi } from "vitest";
import type { Metric } from "web-vitals";
import {
  loadWebVitalListeners,
  maximumMeasurementsPerReport,
  reportWebVitals,
  sendToGateway,
  type WebVitalMeasurement,
} from "./webVitals";

function metric(name: Metric["name"], value: number, rating: Metric["rating"] = "good") {
  return { name, value, rating } as Metric;
}

function listenersFiring(...metrics: Metric[]) {
  return [(report: (metric: Metric) => void) => metrics.forEach(report)];
}

describe("web vitals of the desk", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    Object.defineProperty(document, "visibilityState", { value: "visible", configurable: true });
  });

  it("are sent in one report when the trader leaves the page, never before", () => {
    const send = vi.fn<(measurements: readonly WebVitalMeasurement[]) => void>();
    reportWebVitals(
      send,
      listenersFiring(metric("LCP", 1_850), metric("CLS", 0.03), metric("INP", 260, "needs-improvement")),
    );

    expect(send).not.toHaveBeenCalled();
    window.dispatchEvent(new Event("pagehide"));

    expect(send).toHaveBeenCalledExactlyOnceWith([
      { name: "LCP", value: 1_850, rating: "good" },
      { name: "CLS", value: 0.03, rating: "good" },
      { name: "INP", value: 260, rating: "needs-improvement" },
    ]);
    window.dispatchEvent(new Event("pagehide"));
    expect(send).toHaveBeenCalledOnce();
  });

  it("are sent when the page is hidden, keep the latest ones only and never report a negative value", () => {
    const send = vi.fn<(measurements: readonly WebVitalMeasurement[]) => void>();
    const many = Array.from({ length: maximumMeasurementsPerReport + 3 }, (_, index) => metric("INP", index));
    const stop = reportWebVitals(send, listenersFiring(metric("TTFB", -4), ...many));

    Object.defineProperty(document, "visibilityState", { value: "visible", configurable: true });
    document.dispatchEvent(new Event("visibilitychange"));
    expect(send).not.toHaveBeenCalled();
    Object.defineProperty(document, "visibilityState", { value: "hidden", configurable: true });
    document.dispatchEvent(new Event("visibilitychange"));

    const report = send.mock.calls[0]?.[0] ?? [];
    expect(report).toHaveLength(maximumMeasurementsPerReport);
    expect(report.at(-1)).toEqual({ name: "INP", value: maximumMeasurementsPerReport + 2, rating: "good" });
    stop();
    expect(send).toHaveBeenCalledOnce();
  });

  it("reaches the gateway with the session and the anti-forgery header, even while the page unloads", () => {
    const fetch = vi.fn(async () => new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetch);

    sendToGateway([{ name: "LCP", value: 1_200, rating: "good" }]);

    expect(fetch).toHaveBeenCalledWith("/bff/web-vitals", {
      method: "POST",
      keepalive: true,
      credentials: "same-origin",
      headers: { "X-CSRF": "1", "Content-Type": "application/json" },
      body: '[{"name":"LCP","value":1200,"rating":"good"}]',
    });
  });

  it("listens to the five core web vitals", async () => {
    const webVitals = await import("web-vitals");

    expect(await loadWebVitalListeners()).toEqual([
      webVitals.onCLS,
      webVitals.onFCP,
      webVitals.onINP,
      webVitals.onLCP,
      webVitals.onTTFB,
    ]);
  });
});
