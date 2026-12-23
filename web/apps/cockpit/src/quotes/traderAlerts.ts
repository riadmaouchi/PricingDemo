import { isOpen, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { expiringWithinMilliseconds } from "@pricing/desk-kit/quotes/requestInbox";

export type TraderAlertPreferences = { sound: boolean; quiet: boolean };

export const traderAlertStorageKey = "pricing-desk.trader-alerts";
export const defaultTraderAlerts: TraderAlertPreferences = { sound: false, quiet: false };

export function readTraderAlerts(stored: string | null): TraderAlertPreferences {
  try {
    const read: unknown = JSON.parse(stored ?? "null");
    if (read !== null && typeof read === "object") {
      const { sound, quiet } = read as Partial<TraderAlertPreferences>;
      return { sound: sound === true, quiet: quiet === true };
    }
  } catch {
    return defaultTraderAlerts;
  }
  return defaultTraderAlerts;
}

export function soundsFor(preferences: TraderAlertPreferences): boolean {
  return preferences.sound && !preferences.quiet;
}

export function expiringRequestsOf(
  streams: readonly QuoteStreamMessage[],
  now: number,
  announced: ReadonlySet<string>,
): QuoteStreamMessage[] {
  return streams.filter(
    (stream) =>
      isOpen(stream) &&
      !announced.has(stream.RequestId) &&
      stream.ExpiresAtUnixMilliseconds > now &&
      stream.ExpiresAtUnixMilliseconds - now <= expiringWithinMilliseconds,
  );
}
