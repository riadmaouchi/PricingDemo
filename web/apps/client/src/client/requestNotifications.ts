import { isOpen, type QuotedOptionRequest, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";

export type ClientNotificationKind =
  "sent" | "priced" | "pulled" | "resumed" | "traded" | "rejected" | "expired" | "cancelled";

export type PriceReachedNotification = {
  id: string;
  kind: "priceReached";
  underlyingSymbol: string;
  direction: "above" | "below";
  level: number;
  atUnixMilliseconds: number;
  isRead: boolean;
};

export type ClientNotification = RequestNotification | PriceReachedNotification;

export type RequestNotification = {
  id: string;
  requestId: string;
  kind: ClientNotificationKind;
  atUnixMilliseconds: number;
  option: QuotedOptionRequest;
  reason: string | null;
  isRead: boolean;
};

export const keptNotifications = 30;

const endings: Readonly<Record<string, ClientNotificationKind>> = {
  Accepted: "traded",
  Rejected: "rejected",
  Expired: "expired",
  Cancelled: "cancelled",
};

const isPriced = (stream: QuoteStreamMessage) =>
  stream.Status === "Streaming" && (stream.Bid !== null || stream.Ask !== null);

export function clientNotificationKindOf(
  previous: QuoteStreamMessage | null,
  current: QuoteStreamMessage | null,
): ClientNotificationKind | null {
  if (current === null) {
    return null;
  }
  if (previous === null || previous.RequestId !== current.RequestId) {
    return isOpen(current) ? "sent" : null;
  }
  if (isOpen(previous) && !isOpen(current)) {
    return endings[current.Status] ?? null;
  }
  if (previous.Status === "Streaming" && current.Status === "Pulled") {
    return "pulled";
  }
  if (previous.Status === "Pulled" && current.Status === "Streaming") {
    return "resumed";
  }
  return !isPriced(previous) && isPriced(current) ? "priced" : null;
}

export function optionOfStream(stream: QuoteStreamMessage): QuotedOptionRequest {
  return {
    optionId: stream.OptionId,
    underlyingSymbol: stream.UnderlyingSymbol,
    expiryDate: stream.ExpiryDate,
    strike: Number(stream.Strike),
    right: stream.Right,
  };
}

export function clientNotificationOf(
  previous: QuoteStreamMessage | null,
  current: QuoteStreamMessage | null,
  atUnixMilliseconds: number,
): RequestNotification | null {
  const kind = clientNotificationKindOf(previous, current);
  if (kind === null || current === null) {
    return null;
  }
  return {
    id: `${current.RequestId}:${kind}:${atUnixMilliseconds}`,
    requestId: current.RequestId,
    kind,
    atUnixMilliseconds,
    option: optionOfStream(current),
    reason: kind === "rejected" ? current.RejectionReason : null,
    isRead: false,
  };
}

export function withNotification(
  notifications: readonly ClientNotification[],
  notification: ClientNotification,
  kept: number = keptNotifications,
): ClientNotification[] {
  return [notification, ...notifications.filter((candidate) => candidate.id !== notification.id)].slice(0, kept);
}

export function markedRead(notifications: readonly ClientNotification[], id: string): ClientNotification[] {
  return notifications.map((notification) =>
    notification.id === id && !notification.isRead ? { ...notification, isRead: true } : notification,
  );
}

export function allMarkedRead(notifications: readonly ClientNotification[]): ClientNotification[] {
  return notifications.map((notification) => (notification.isRead ? notification : { ...notification, isRead: true }));
}

export function unreadCountOf(notifications: readonly ClientNotification[]): number {
  return notifications.filter((notification) => !notification.isRead).length;
}
