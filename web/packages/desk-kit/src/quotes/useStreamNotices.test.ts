import { act, renderHook } from "@testing-library/react";
import i18next from "i18next";
import { createElement } from "react";
import { toast } from "sonner";
import type { QuoteStreamMessage } from "./quoteStreams";
import { quoteStream } from "./quoteStreams.testkit";
import { QuoteStreamWatcherContext } from "./quoteStreamWatcher";
import { useStreamNotices } from "./useStreamNotices";

describe("stream notices hook", () => {
  it("announces the price and the trade, and counts them in the title while the page is hidden", () => {
    const info = vi.spyOn(toast, "info");
    const success = vi.spyOn(toast, "success");
    const hidden = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    document.title = "Pricing";
    const { rerender } = renderHook(({ stream }: { stream: QuoteStreamMessage | null }) => useStreamNotices(stream), {
      initialProps: { stream: quoteStream({ Bid: null, Ask: null }) as QuoteStreamMessage | null },
    });

    rerender({ stream: quoteStream() });
    rerender({ stream: quoteStream({ Status: "Accepted" }) });

    expect(info).toHaveBeenCalledWith(i18next.t("quotes.notices.priced"));
    expect(success).toHaveBeenCalledWith(i18next.t("quotes.notices.traded"));
    expect(document.title).toBe("(2) Pricing");
    hidden.mockReturnValue("visible");
    act(() => document.dispatchEvent(new Event("visibilitychange")));
    expect(document.title).toBe("Pricing");
    hidden.mockRestore();
    info.mockRestore();
    success.mockRestore();
  });

  it("raises a browser notification for the price and the trade while the page is hidden and the client allowed it", () => {
    const shown: string[] = [];
    const alerts = {
      permission: () => "granted" as const,
      requestPermission: async () => "granted" as const,
      show: (_title: string, body: string) => {
        shown.push(body);
      },
    };
    const hidden = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    const { rerender } = renderHook(
      ({ stream }: { stream: QuoteStreamMessage | null }) => useStreamNotices(stream, alerts),
      { initialProps: { stream: quoteStream({ Bid: null, Ask: null }) as QuoteStreamMessage | null } },
    );

    rerender({ stream: quoteStream() });
    rerender({ stream: quoteStream({ Status: "Accepted" }) });

    expect(shown).toEqual([i18next.t("quotes.notices.priced"), i18next.t("quotes.notices.traded")]);
    hidden.mockReturnValue("visible");
    rerender({ stream: quoteStream({ RequestId: "other", Bid: null, Ask: null }) });
    rerender({ stream: quoteStream({ RequestId: "other" }) });
    expect(shown).toHaveLength(2);
    hidden.mockRestore();
  });

  it("hands every change of the stream to the watcher of the page, once, and nothing when no page watches", () => {
    const watcher = vi.fn();
    const first = quoteStream({ Bid: null, Ask: null });
    const second = quoteStream();
    const { rerender } = renderHook(
      ({ stream }: { stream: QuoteStreamMessage | null }) => useStreamNotices(stream, unsupportedAlerts),
      {
        initialProps: { stream: first as QuoteStreamMessage | null },
        wrapper: ({ children }) => createElement(QuoteStreamWatcherContext.Provider, { value: watcher }, children),
      },
    );

    rerender({ stream: second });
    rerender({ stream: second });

    expect(watcher.mock.calls).toEqual([
      [null, first],
      [first, second],
    ]);
    expect(() => renderHook(() => useStreamNotices(quoteStream(), unsupportedAlerts)).rerender()).not.toThrow();
  });
});

const unsupportedAlerts = {
  permission: () => "unsupported" as const,
  requestPermission: async () => "unsupported" as const,
  show: () => {},
};
