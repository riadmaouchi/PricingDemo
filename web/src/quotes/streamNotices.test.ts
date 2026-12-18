import { quoteStream } from "./quoteStreams.testkit";
import { streamNoticeOf } from "./streamNotices";

const waiting = quoteStream({ Status: "Streaming", Bid: null, Ask: null });
const priced = quoteStream({ Status: "Streaming" });

describe("stream notices", () => {
  it("tells the client when its price arrives, and again after the desk pulled and resumed it", () => {
    expect(streamNoticeOf(waiting, priced)).toBe("priced");
    expect(streamNoticeOf(quoteStream({ Status: "Pulled" }), priced)).toBe("priced");
    expect(streamNoticeOf(priced, priced)).toBeNull();
  });

  it("tells how the request ended, once", () => {
    expect(streamNoticeOf(priced, quoteStream({ Status: "Accepted" }))).toBe("traded");
    expect(streamNoticeOf(priced, quoteStream({ Status: "Expired" }))).toBe("expired");
    expect(streamNoticeOf(priced, quoteStream({ Status: "Cancelled" }))).toBe("cancelled");
    expect(streamNoticeOf(waiting, quoteStream({ Status: "Rejected" }))).toBe("rejected");
    expect(streamNoticeOf(quoteStream({ Status: "Accepted" }), quoteStream({ Status: "Accepted" }))).toBeNull();
  });

  it("says nothing for a first view, nor across two requests", () => {
    expect(streamNoticeOf(null, priced)).toBeNull();
    expect(streamNoticeOf(priced, null)).toBeNull();
    expect(streamNoticeOf(waiting, quoteStream({ RequestId: "another", Status: "Streaming" }))).toBeNull();
  });
});
