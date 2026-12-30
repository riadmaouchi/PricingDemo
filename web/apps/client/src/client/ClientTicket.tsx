import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { lazy, Suspense, useState } from "react";
import { useTranslation } from "react-i18next";
import { SimulateButton } from "./SimulateButton";
import "./ClientTicket.css";

const ParentOrderTicket = lazy(() =>
  import("./ParentOrderTicket").then((module) => ({ default: module.ParentOrderTicket })),
);
const QuoteTicket = lazy(() =>
  import("@pricing/desk-kit/quotes/QuoteTicket").then((module) => ({ default: module.QuoteTicket })),
);

export function ClientTicket({ board, howToStart }: Readonly<{ board: TraderBoard; howToStart?: string }>) {
  const { t } = useTranslation();
  const { ticket } = useQuoteTickets();
  const [isCollapsed, setIsCollapsed] = useState(false);
  if (!ticket) {
    return (
      <aside className="client-ticket client-ticket--empty" data-theme="night" aria-label={t("client.ticket.title")}>
        <h2 className="client-ticket-invitation">{t("client.ticket.empty")}</h2>
        <p>{howToStart ?? t("client.ticket.emptyHint")}</p>
      </aside>
    );
  }
  return (
    <aside
      className="client-ticket"
      data-theme="night"
      data-collapsed={isCollapsed}
      aria-label={t("client.ticket.title")}
    >
      <button
        type="button"
        className="client-ticket-handle"
        aria-expanded={!isCollapsed}
        onClick={() => setIsCollapsed((collapsed) => !collapsed)}
      >
        {t(isCollapsed ? "client.chain.showTicket" : "client.chain.hideTicket")}
      </button>
      <div className="client-ticket-body">
        <Suspense fallback={null}>
          <QuoteTicket board={board} />
          <SimulateButton option={ticket.option} />
          <ParentOrderTicket />
        </Suspense>
      </div>
    </aside>
  );
}
