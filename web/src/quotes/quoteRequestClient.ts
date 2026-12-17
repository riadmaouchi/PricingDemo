import { clientQuoteRequestsOver, type QuoteRequestClient } from "./clientQuoteRequests";
import { deskQuoteRequestsOver } from "./deskQuoteRequests";
import { signalRQuoteRequestHub } from "./quoteRequestHub";

export { type QuoteRequestClient, QuoteRequestClientContext } from "./clientQuoteRequests";

export function signalRQuoteRequestClient(): QuoteRequestClient {
  const hub = signalRQuoteRequestHub();
  return { ...clientQuoteRequestsOver(hub), ...deskQuoteRequestsOver(hub) };
}
