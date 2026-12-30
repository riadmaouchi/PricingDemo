import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import {
  alertArrivals,
  type BrowserAlerts,
  notificationAlerts,
  useBrowserAlertPermission,
} from "@pricing/desk-kit/quotes/browserAlerts";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import {
  amountOf,
  type DeskQuotingMessage,
  haltReasonShown,
  isOpen,
  type QuoteStreamMessage,
  rejectionReasonShown,
} from "@pricing/desk-kit/quotes/quoteStreams";
import {
  arrivedRequestsOf,
  clientLabelOf,
  type InboxSelection,
  inboxOrder,
  inboxSearchTextOf,
  inboxSelectionOf,
  lifetimeLeftOf,
  matchesInboxSearch,
  noInboxSelection,
  selectedRequestOf,
  settledTodayOf,
  timeLeftInSeconds,
  titleWithUnseen,
  urgencyOf,
} from "@pricing/desk-kit/quotes/requestInbox";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { browserChime, type Chime } from "./arrivalChime";
import { blotterKeyActionOf, isTypingIn, neighbourOf, priceKeyEffectOf } from "./blotterKeys";
import { ClientStanding } from "./ClientStanding";
import { readClientMarkOuts } from "./clientMarkOuts";
import { DeskExposure } from "./DeskExposure";
import { HaltQuoting } from "./HaltQuoting";
import { forgetInboxFocus, useInboxFocus } from "./inboxFocus";
import { OptionDescription } from "./OptionDescription";
import { EdgeInTicks } from "./RequestAgainstTheMarket";
import { type Act, type KeyCommand, RequestDetail } from "./RequestDetail";
import { SettledTodayHeader } from "./SettledTodayHeader";
import { storedTraderAlerts, storeTraderAlerts } from "./storedTraderAlerts";
import { expiringRequestsOf, readTraderAlerts, soundsFor, type TraderAlertPreferences } from "./traderAlerts";
import { useClientTiers } from "./useClientTiers";

addQuoteMessages();

addCockpitViewMessages();

type BlotterFilter = "all" | "open";

const deskStatusRefreshInMilliseconds = 3_000;

export function QuoteBlotter({
  alerts = notificationAlerts,
  readMarkOuts = readClientMarkOuts,
  chime = browserChime,
  steersTheDesk = true,
}: Readonly<{
  alerts?: BrowserAlerts;
  readMarkOuts?: typeof readClientMarkOuts;
  chime?: Chime;
  steersTheDesk?: boolean;
}> = {}) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const [streams, setStreams] = useState<QuoteStreamMessage[]>([]);
  const [failure, setFailure] = useState<string | null>(null);
  const [selection, setSelection] = useState<InboxSelection>(noInboxSelection);
  const [filter, setFilter] = useState<BlotterFilter>("all");
  const [settledChoice, setSettledChoice] = useState<boolean | null>(null);
  const [settledSearch, setSettledSearch] = useState("");
  const clientTiers = useClientTiers();
  const [alertPreferences, setAlertPreferences] = useState<TraderAlertPreferences>(() =>
    readTraderAlerts(storedTraderAlerts()),
  );
  const changeAlerts = (change: Partial<TraderAlertPreferences>) =>
    setAlertPreferences((current) => {
      const next = { ...current, ...change };
      storeTraderAlerts(next);
      return next;
    });
  const isChiming = useRef(false);
  isChiming.current = soundsFor(alertPreferences);
  const isQuiet = useRef(false);
  isQuiet.current = alertPreferences.quiet;
  const browserAlerts = useBrowserAlertPermission(alerts);

  const now = useNow(1_000);
  useEffect(() => client.watchBlotter(setStreams), [client]);
  const inboxFocus = useInboxFocus();
  useEffect(() => {
    if (inboxFocus !== null) {
      setFilter("all");
      setSelection({ requestId: inboxFocus.requestId, isChosenSettled: true });
      forgetInboxFocus();
    }
  }, [inboxFocus]);
  const knownRequests = useRef<Set<string> | null>(null);
  const [unseen, setUnseen] = useState(0);
  useEffect(() => {
    if (knownRequests.current === null) {
      if (streams.length > 0) {
        knownRequests.current = new Set(streams.map((stream) => stream.RequestId));
      }
      return;
    }
    const known = knownRequests.current;
    const arrived = arrivedRequestsOf(known, streams);
    for (const stream of streams) {
      known.add(stream.RequestId);
    }
    const arrivals = arrived.map((stream) => ({
      requestId: stream.RequestId,
      text: t("blotter.arrived", {
        client: clientLabelOf(stream),
        option: `${stream.UnderlyingSymbol} ${stream.ExpiryDate} ${stream.Strike} ${stream.Right}`,
      }),
    }));
    for (const arrival of arrivals) {
      toast.info(arrival.text);
    }
    if (!isQuiet.current) {
      alertArrivals(arrivals, t("blotter.title"), document.visibilityState === "hidden", alerts);
    }
    if (arrivals.length > 0 && isChiming.current) {
      chime();
    }
    if (arrived.length > 0 && document.visibilityState === "hidden") {
      setUnseen((count) => count + arrived.length);
    }
  }, [streams, t, alerts, chime]);
  useEffect(() => {
    document.title = titleWithUnseen(document.title, unseen);
  }, [unseen]);
  const announcedExpiries = useRef(new Set<string>());
  useEffect(() => {
    const expiring = expiringRequestsOf(streams, now, announcedExpiries.current);
    if (expiring.length === 0) {
      return;
    }
    const notices = expiring.map((stream) => {
      announcedExpiries.current.add(stream.RequestId);
      return {
        requestId: stream.RequestId,
        text: t("blotter.expiringSoon", {
          client: clientLabelOf(stream),
          option: `${stream.UnderlyingSymbol} ${stream.ExpiryDate} ${stream.Strike} ${stream.Right}`,
          seconds: timeLeftInSeconds(stream, now),
        }),
      };
    });
    for (const notice of notices) {
      toast.warning(notice.text);
    }
    if (!isQuiet.current) {
      alertArrivals(notices, t("blotter.title"), document.visibilityState === "hidden", alerts);
    }
    if (isChiming.current) {
      chime();
    }
  }, [streams, now, t, alerts, chime]);
  useEffect(() => {
    const seen = () => {
      if (document.visibilityState === "visible") {
        setUnseen(0);
      }
    };
    document.addEventListener("visibilitychange", seen);
    return () => {
      document.removeEventListener("visibilitychange", seen);
      document.title = titleWithUnseen(document.title, 0);
    };
  }, []);

  const [desk, setDesk] = useState<DeskQuotingMessage | null>(null);
  const [pulledCount, setPulledCount] = useState<number | null>(null);
  const refreshDesk = useCallback(
    () =>
      client
        .describeDesk()
        .then(setDesk)
        .catch(() => {}),
    [client],
  );
  useEffect(() => {
    void refreshDesk();
    const timer = window.setInterval(() => void refreshDesk(), deskStatusRefreshInMilliseconds);
    return () => window.clearInterval(timer);
  }, [refreshDesk]);
  const haltQuoting = (reason: string) =>
    client
      .haltQuoting(reason)
      .then((pulled) => {
        setPulledCount(pulled);
        setFailure(null);
        void refreshDesk();
        return true;
      })
      .catch((error: unknown) => {
        setFailure(reasonOf(error));
        return false;
      });
  const act: Act = (action) => {
    action.then(() => setFailure(null)).catch((error: unknown) => setFailure(reasonOf(error)));
  };
  const resumeQuoting = () => {
    setPulledCount(null);
    act(client.resumeQuoting().then(refreshDesk));
  };

  const priceOf = (wire: string | null) => (wire === null ? "—" : formatters.price.format(amountOf(wire)));
  const openStreams = inboxOrder(streams.filter(isOpen));
  const settledToday = filter === "open" ? [] : inboxOrder(settledTodayOf(streams, now));
  const isSettledExpanded =
    settledChoice ??
    (openStreams.length === 0 ||
      (selection.isChosenSettled && settledToday.some((stream) => stream.RequestId === selection.requestId)));
  const settledShown = isSettledExpanded
    ? settledToday.filter((stream) =>
        matchesInboxSearch(inboxSearchTextOf(stream, t(`quotes.status.${stream.Status}`)), settledSearch),
      )
    : [];
  const shownStreams = [...openStreams, ...settledShown];
  const selected = selectedRequestOf(shownStreams, selection);
  const [keyCommand, setKeyCommand] = useState<KeyCommand | null>(null);
  const keyboard = useRef({ shownStreams, selected });
  keyboard.current = { shownStreams, selected };
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      const action = blotterKeyActionOf(event.key, event, isTypingIn(event.target));
      const { shownStreams: shown, selected: current } = keyboard.current;
      if (action === null) {
        return;
      }
      event.preventDefault();
      if (action === "pullOrResume" || action === "skewDown" || action === "skewUp") {
        setKeyCommand((previous) => ({ action, sequence: (previous?.sequence ?? 0) + 1 }));
        return;
      }
      if (action !== "next" && action !== "previous") {
        const effect = priceKeyEffectOf(action, current);
        if (effect?.kind === "focus") {
          document.querySelector<HTMLElement>(`[data-blotter-key="${effect.field}"]`)?.focus();
        }
        return;
      }
      const neighbour = neighbourOf(shown, current?.RequestId ?? null, action === "next" ? 1 : -1);
      setSelection(inboxSelectionOf(shown.find((stream) => stream.RequestId === neighbour) ?? null));
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  });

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
        <ClientStanding clientId={stream.ClientId} streams={streams} tiers={clientTiers} />
      </TableCell>
      <TableCell className="whitespace-nowrap">
        <button type="button" className="blotter-open" onClick={() => setSelection(inboxSelectionOf(stream))}>
          <OptionDescription stream={stream} />
        </button>
      </TableCell>
      <TableCell className="text-right">{formatters.amount.format(amountOf(stream.Quantity))}</TableCell>
      <TableCell className="whitespace-nowrap">
        <Badge variant={isOpen(stream) ? "default" : "secondary"}>{t(`quotes.status.${stream.Status}`)}</Badge>
        {stream.Status === "Rejected" && stream.RejectionReason && (
          <span className="blotter-trade"> {rejectionReasonShown(stream.RejectionReason, t)}</span>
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
        <EdgeInTicks stream={stream} />
      </TableCell>
      <TableCell className="whitespace-normal">
        {stream.Mode === "Manual"
          ? t("blotter.manual")
          : t("blotter.automatic", { halfSpread: stream.HalfSpreadInTicks, skew: stream.SkewInTicks })}
      </TableCell>
    </TableRow>
  );

  return (
    <section className="quote-blotter" aria-label={t("blotter.title")}>
      <header className="quote-blotter-header">
        <h2 className="panel-title">{t("blotter.title")}</h2>
        {browserAlerts.permission === "default" && (
          <Button type="button" variant="outline" size="sm" onClick={browserAlerts.enable}>
            {t("blotter.enableBrowserAlerts")}
          </Button>
        )}
        {browserAlerts.permission === "granted" && (
          <output className="panel-hint">{t("blotter.browserAlertsOn")}</output>
        )}
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-pressed={alertPreferences.sound}
          disabled={alertPreferences.quiet}
          onClick={() => changeAlerts({ sound: !alertPreferences.sound })}
        >
          {t("blotter.arrivalSound")}
        </Button>
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-pressed={alertPreferences.quiet}
          onClick={() => changeAlerts({ quiet: !alertPreferences.quiet })}
        >
          {t("blotter.quietMode")}
        </Button>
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
          <Table className="desk-table text-xs">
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
                <TableHead>{t("blotter.pricing")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {openStreams.length > 0 && (
                <TableRow className="blotter-group">
                  <TableCell colSpan={10}>{t("blotter.openSection", { count: openStreams.length })}</TableCell>
                </TableRow>
              )}
              {openStreams.map(rowOf)}
              {settledToday.length > 0 && (
                <SettledTodayHeader
                  settledToday={settledToday.length}
                  shown={settledShown.length}
                  isExpanded={isSettledExpanded}
                  onToggle={() => setSettledChoice(!isSettledExpanded)}
                  search={settledSearch}
                  onSearch={setSettledSearch}
                />
              )}
              {settledShown.map(rowOf)}
            </TableBody>
          </Table>
          {selected && (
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
