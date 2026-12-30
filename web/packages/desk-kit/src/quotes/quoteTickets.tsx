import { createContext, type ReactNode, useCallback, useContext, useMemo, useRef, useState } from "react";
import { useClientQuoteRequests } from "./clientQuoteRequests";
import type { QuotedOptionRequest } from "./quoteStreams";
import { staysOnTheSameTicket } from "./ticketIdentity";

export type QuoteTicketState = {
  option: QuotedOptionRequest;
  requestId: string | null;
};

type QuoteTickets = {
  ticket: QuoteTicketState | null;
  open: (option: QuotedOptionRequest) => void;
  attach: (requestId: string) => void;
  recordOpenStream: (isOpen: boolean) => void;
  startOver: () => void;
};

const QuoteTicketsContext = createContext<QuoteTickets | null>(null);

export function QuoteTicketsProvider({ children }: Readonly<{ children: ReactNode }>) {
  const client = useClientQuoteRequests();
  const [ticket, setTicket] = useState<QuoteTicketState | null>(null);
  const isStreamOpen = useRef(false);
  const open = useCallback(
    (option: QuotedOptionRequest) =>
      setTicket((current) => {
        if (current && staysOnTheSameTicket(current.option, option)) {
          return option.side ? { ...current, option: { ...current.option, side: option.side } } : current;
        }
        if (current?.requestId && isStreamOpen.current) {
          client.cancel(current.requestId).catch(() => {});
        }
        isStreamOpen.current = false;
        return { option, requestId: null };
      }),
    [client],
  );
  const attach = useCallback(
    (requestId: string) => setTicket((current) => (current ? { ...current, requestId } : current)),
    [],
  );
  const recordOpenStream = useCallback((isOpen: boolean) => {
    isStreamOpen.current = isOpen;
  }, []);
  const startOver = useCallback(() => {
    isStreamOpen.current = false;
    setTicket((current) => (current ? { ...current, requestId: null } : current));
  }, []);
  const value = useMemo(
    () => ({ ticket, open, attach, recordOpenStream, startOver }),
    [ticket, open, attach, recordOpenStream, startOver],
  );
  return <QuoteTicketsContext.Provider value={value}>{children}</QuoteTicketsContext.Provider>;
}

const withoutTickets: QuoteTickets = {
  ticket: null,
  open: () => {},
  attach: () => {},
  recordOpenStream: () => {},
  startOver: () => {},
};

export function useQuoteTickets(): QuoteTickets {
  return useContext(QuoteTicketsContext) ?? withoutTickets;
}
