import { act, renderHook } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import type { QuoteStreamMessage } from "./quoteStreams";
import { quoteStream } from "./quoteStreams.testkit";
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
});
