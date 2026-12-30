import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import {
  amountOf,
  haltReasonShown,
  isOpen,
  type QuoteStreamMessage,
  rejectionReasonShown,
} from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf, lifetimeLeftOf, timeLeftInSeconds, urgencyOf } from "@pricing/desk-kit/quotes/requestInbox";
import { useTranslation } from "react-i18next";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { browserChime, type Chime } from "./arrivalChime";
import { ClientStanding } from "./ClientStanding";
import { readClientMarkOuts } from "./clientMarkOuts";
import { DeskExposure } from "./DeskExposure";
import { HaltQuoting } from "./HaltQuoting";
import { InboxAlertSettings } from "./InboxAlertSettings";
import { OpenRequestOrderChoice } from "./OpenRequestOrderChoice";
import { OptionDescription } from "./OptionDescription";
import { EdgeInTicks } from "./RequestAgainstTheMarket";
import { RequestDetail } from "./RequestDetail";
import { HandlerMark } from "./RequestHandling";
import { SettledTodayHeader } from "./SettledTodayHeader";
import { useClientTiers } from "./useClientTiers";
import { type BlotterFilter, type RequestInbox, useRequestInbox } from "./useRequestInbox";
import "./QuoteBlotter.css";

addQuoteMessages();

addCockpitViewMessages();

type InboxTableProps = {
  inbox: RequestInbox;
  readMarkOuts?: typeof readClientMarkOuts;
  steersTheDesk?: boolean;
  showsTheRequest?: boolean;
};

type QuoteBlotterProps = Omit<InboxTableProps, "inbox"> & { alerts?: BrowserAlerts; chime?: Chime };

export function QuoteBlotter({
  alerts = notificationAlerts,
  chime = browserChime,
  ...table
}: Readonly<QuoteBlotterProps> = {}) {
  return <InboxTable inbox={useRequestInbox({ alerts, chime })} {...table} />;
}

export function InboxTable({
  inbox,
  readMarkOuts = readClientMarkOuts,
  steersTheDesk = true,
  showsTheRequest = true,
}: Readonly<InboxTableProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clientTiers = useClientTiers();
  const {
    streams,
    now,
    desk,
    pulledCount,
    haltQuoting,
    resumeQuoting,
    act,
    failure,
    setFailure,
    filter,
    setFilter,
    openStreams,
    settledToday,
    settledShown,
    isSettledExpanded,
    toggleSettled,
    settledSearch,
    setSettledSearch,
    selected,
    select,
    keyCommand,
  } = inbox;
  const priceOf = (wire: string | null) => (wire === null ? "—" : formatters.price.format(amountOf(wire)));
  const rowOf = (stream: QuoteStreamMessage) => (
    <TableRow
      key={stream.RequestId}
      data-state={isOpen(stream) ? "open" : "settled"}
      data-request-id={stream.RequestId}
      aria-selected={selected?.RequestId === stream.RequestId}
      className={`blotter-row blotter-row--${urgencyOf(stream, now)}`}
    >
      <TableCell className="blotter-client" title={stream.ClientId}>
        {clientLabelOf(stream)}
        <ClientStanding clientId={stream.ClientId} streams={streams} tiers={clientTiers} />{" "}
        <HandlerMark stream={stream} desk={desk} />
      </TableCell>
      <TableCell className="blotter-asked">
        <button type="button" className="blotter-open" onClick={() => select(stream)}>
          <OptionDescription stream={stream} />
        </button>
      </TableCell>
      <TableCell className="text-right">{formatters.amount.format(amountOf(stream.Quantity))}</TableCell>
      <TableCell className="blotter-outcome">
        <Badge variant={isOpen(stream) ? "default" : "secondary"}>{t(`quotes.status.${stream.Status}`)}</Badge>
        {stream.Status === "Rejected" && stream.RejectionReason && (
          <span className="blotter-trade" title={rejectionReasonShown(stream.RejectionReason, t)}>
            {" "}
            {rejectionReasonShown(stream.RejectionReason, t)}
          </span>
        )}
        {stream.TradeSide && stream.TradePrice && (
          <span className="blotter-trade">
            {" "}
            {t(`quotes.side.${stream.TradeSide}`)} {priceOf(stream.TradePrice)}
          </span>
        )}
      </TableCell>
      <TableCell className="text-right blotter-time-left">
        {isOpen(stream) ? (
          <>
            {t("blotter.secondsLeft", { count: timeLeftInSeconds(stream, now) })}
            <span className="blotter-countdown" aria-hidden="true">
              <span style={{ inlineSize: `${Math.round(lifetimeLeftOf(stream, now) * 100)}%` }} />
            </span>
          </>
        ) : (
          "—"
        )}
      </TableCell>
      <TableCell className="text-right">{priceOf(stream.Bid)}</TableCell>
      <TableCell className="text-right">{priceOf(stream.Ask)}</TableCell>
      <TableCell className="text-right">
        {stream.TheoreticalValue > 0 ? formatters.price.format(stream.TheoreticalValue) : "—"}
      </TableCell>
      <TableCell className="text-right">
        <EdgeInTicks stream={stream} />{" "}
        <span className="blotter-pricing">
          {stream.Mode === "Manual"
            ? t("blotter.manual")
            : t("blotter.automatic", { halfSpread: stream.HalfSpreadInTicks, skew: stream.SkewInTicks })}
        </span>
      </TableCell>
    </TableRow>
  );

  return (
    <section className="quote-blotter" aria-label={t("blotter.title")}>
      <header className="quote-blotter-header">
        <h2 className="panel-title">{t("blotter.title")}</h2>
        <InboxAlertSettings inbox={inbox} />
        <OpenRequestOrderChoice inbox={inbox} />
        <ToggleGroup
          type="single"
          value={filter}
          onValueChange={(value) => {
            if (value) {
              setFilter(value as BlotterFilter);
            }
          }}
          aria-label={t("blotter.filter")}
          className="inspector-tabs blotter-filter"
        >
          <ToggleGroupItem value="all" className="inspector-tab">
            {t("blotter.all")}
          </ToggleGroupItem>
          <ToggleGroupItem value="open" className="inspector-tab">
            {t("blotter.openOnly")}
          </ToggleGroupItem>
        </ToggleGroup>
        <span className="quote-blotter-spacer" />
        {steersTheDesk && !desk?.IsHalted && <HaltQuoting onHalt={haltQuoting} />}
      </header>
      {steersTheDesk && desk?.IsHalted && (
        <div className="desk-halt">
          <output className="block">
            {t("blotter.halted", {
              by: desk.HaltedBy ?? "?",
              time:
                desk.HaltedAtUnixMilliseconds === null ? "?" : formatters.time.format(desk.HaltedAtUnixMilliseconds),
              reason: haltReasonShown(desk.Reason ?? null, t),
            })}
            {pulledCount !== null && ` · ${t("blotter.haltedCount", { count: pulledCount })}`}
          </output>
          <Button type="button" size="sm" onClick={resumeQuoting}>
            {t("blotter.resumeQuoting")}
          </Button>
        </div>
      )}
      {steersTheDesk && desk && <DeskExposure desk={desk} />}
      {failure && (
        <p className="quote-notice" role="alert">
          {t("blotter.failed", { reason: failure })}
        </p>
      )}
      {openStreams.length === 0 && settledToday.length === 0 ? (
        <p className="panel-hint">{t("blotter.empty")}</p>
      ) : (
        <div className="quote-blotter-body">
          <Table className="desk-table requests-table">
            <TableHeader>
              <TableRow>
                <TableHead>{t("blotter.client")}</TableHead>
                <TableHead>{t("blotter.option")}</TableHead>
                <TableHead className="text-right">{t("blotter.quantity")}</TableHead>
                <TableHead>{t("blotter.status")}</TableHead>
                <TableHead className="text-right">{t("blotter.timeLeft")}</TableHead>
                <TableHead className="text-right">{t("blotter.bid")}</TableHead>
                <TableHead className="text-right">{t("blotter.ask")}</TableHead>
                <TableHead className="text-right">{t("blotter.theoretical")}</TableHead>
                <TableHead className="text-right">{t("blotter.edge")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {openStreams.length > 0 && (
                <TableRow className="blotter-group">
                  <TableCell colSpan={9}>{t("blotter.openSection", { count: openStreams.length })}</TableCell>
                </TableRow>
              )}
              {openStreams.map(rowOf)}
              {settledToday.length > 0 && (
                <SettledTodayHeader
                  settledToday={settledToday.length}
                  shown={settledShown.length}
                  isExpanded={isSettledExpanded}
                  onToggle={toggleSettled}
                  search={settledSearch}
                  onSearch={setSettledSearch}
                />
              )}
              {settledShown.map(rowOf)}
            </TableBody>
          </Table>
          {showsTheRequest && selected && (
            <RequestDetail
              key={selected.RequestId}
              stream={selected}
              streams={streams}
              act={act}
              onFailure={setFailure}
              desk={desk}
              readMarkOuts={readMarkOuts}
              keyCommand={keyCommand}
            />
          )}
        </div>
      )}
    </section>
  );
}
