import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { describe, expect, it } from "vitest";
import {
  allMarkedRead,
  clientNotificationKindOf,
  clientNotificationOf,
  markedRead,
  unreadCountOf,
  withNotification,
} from "./requestNotifications";

const waiting = quoteStream({ Bid: null, Ask: null });
const priced = quoteStream();

describe("notifications of the client's requests", () => {
  it("tells a request sent when a ticket first follows an open request, never a settled one", () => {
    expect(clientNotificationKindOf(null, waiting)).toBe("sent");
    expect(clientNotificationKindOf(quoteStream({ RequestId: "request-0" }), waiting)).toBe("sent");
    expect(clientNotificationKindOf(null, quoteStream({ Status: "Accepted" }))).toBeNull();
    expect(clientNotificationKindOf(waiting, null)).toBeNull();
  });

  it("tells the price received, the price pulled and back, and nothing for a new version of a price", () => {
    expect(clientNotificationKindOf(waiting, priced)).toBe("priced");
    expect(clientNotificationKindOf(priced, quoteStream({ Status: "Pulled" }))).toBe("pulled");
    expect(clientNotificationKindOf(quoteStream({ Status: "Pulled" }), priced)).toBe("resumed");
    expect(clientNotificationKindOf(priced, quoteStream({ QuoteVersion: 2, Bid: "3595" }))).toBeNull();
  });

  it("tells how a request ended: traded, declined, expired or cancelled", () => {
    expect(clientNotificationKindOf(priced, quoteStream({ Status: "Accepted" }))).toBe("traded");
    expect(clientNotificationKindOf(priced, quoteStream({ Status: "Rejected" }))).toBe("rejected");
    expect(clientNotificationKindOf(quoteStream({ Status: "Pulled" }), quoteStream({ Status: "Expired" }))).toBe(
      "expired",
    );
    expect(clientNotificationKindOf(waiting, quoteStream({ Status: "Cancelled" }))).toBe("cancelled");
    expect(
      clientNotificationKindOf(quoteStream({ Status: "Accepted" }), quoteStream({ Status: "Accepted" })),
    ).toBeNull();
  });

  it("keeps the option to open, the time, and the reason only of a decline, unread", () => {
    const declined = clientNotificationOf(
      priced,
      quoteStream({ Status: "Rejected", RejectionReason: "reason:sizeTooLarge" }),
      1_800_000_000_000,
    );

    expect(declined).toEqual({
      id: "request-1:rejected:1800000000000",
      requestId: "request-1",
      kind: "rejected",
      atUnixMilliseconds: 1_800_000_000_000,
      option: {
        optionId: "option-1",
        underlyingSymbol: "BTC",
        expiryDate: "2026-12-25",
        strike: 60_000,
        right: "Call",
      },
      reason: "reason:sizeTooLarge",
      isRead: false,
    });
    expect(clientNotificationOf(waiting, quoteStream({ RejectionReason: "kept" }), 1)?.reason).toBeNull();
    expect(clientNotificationOf(priced, priced, 1)).toBeNull();
  });

  it("lists the newest first, keeps a bounded number, and counts and marks what is unread", () => {
    const first = clientNotificationOf(null, waiting, 1);
    const second = clientNotificationOf(waiting, priced, 2);
    if (first === null || second === null) {
      throw new Error("expected two notifications");
    }
    const listed = withNotification(withNotification([], first), second);

    expect(listed.map((notification) => notification.kind)).toEqual(["priced", "sent"]);
    expect(withNotification(listed, second).length).toBe(2);
    expect(withNotification(listed, first, 1).map((notification) => notification.kind)).toEqual(["sent"]);
    expect(unreadCountOf(listed)).toBe(2);
    expect(unreadCountOf(markedRead(listed, first.id))).toBe(1);
    const readOnce = markedRead(listed, first.id);
    expect(markedRead(readOnce, first.id)[1]).toBe(readOnce[1]);
    expect(unreadCountOf(allMarkedRead(listed))).toBe(0);
  });
});
