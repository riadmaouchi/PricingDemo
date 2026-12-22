import { createContext, useContext } from "react";
import type { QuoteStreamMessage } from "./quoteStreams";

export type QuoteStreamWatcher = (previous: QuoteStreamMessage | null, current: QuoteStreamMessage | null) => void;

export const QuoteStreamWatcherContext = createContext<QuoteStreamWatcher | null>(null);

export function useQuoteStreamWatcher(): QuoteStreamWatcher | null {
  return useContext(QuoteStreamWatcherContext);
}
