import { clientQuoteRequestsOver, type QuoteRequestClient } from "./clientQuoteRequests";
import { deskQuoteRequestsOver } from "./deskQuoteRequests";
import { type QuoteRequestHub, signalRQuoteRequestHub } from "./quoteRequestHub";

export { type QuoteRequestClient, QuoteRequestClientContext } from "./clientQuoteRequests";

export function signalRQuoteRequestClient(hub: QuoteRequestHub = signalRQuoteRequestHub()): QuoteRequestClient {
  return { ...clientQuoteRequestsOver(hub), ...deskQuoteRequestsOver(hub) };
}
