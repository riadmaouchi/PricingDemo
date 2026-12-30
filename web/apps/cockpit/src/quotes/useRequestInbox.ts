import {
  alertArrivals,
  type BrowserAlerts,
  notificationAlerts,
  useBrowserAlertPermission,
} from "@pricing/desk-kit/quotes/browserAlerts";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { type DeskQuotingMessage, isOpen, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import {
  arrivedRequestsOf,
  clientLabelOf,
  type InboxSelection,
  inboxOrder,
  inboxSearchTextOf,
  inboxSelectionOf,
  matchesInboxSearch,
  noInboxSelection,
  selectedRequestOf,
  settledTodayOf,
  timeLeftInSeconds,
  titleWithUnseen,
} from "@pricing/desk-kit/quotes/requestInbox";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { isKeyHeld } from "../shell/keysInUse";
import { browserChime, type Chime } from "./arrivalChime";
import {
  blotterKeyActionOf,
  isOnAControl,
  isTicketKeyAction,
  isTypingIn,
  neighbourOf,
  priceKeyEffectOf,
} from "./blotterKeys";
import { forgetInboxFocus, useInboxFocus } from "./inboxFocus";
import { type OpenRequestOrder, openRequestsIn, savedOpenRequestOrder, saveOpenRequestOrder } from "./openRequestOrder";
import type { Act } from "./RequestDetail";
import { storedTraderAlerts, storeTraderAlerts } from "./storedTraderAlerts";
import { expiringRequestsOf, readTraderAlerts, soundsFor, type TraderAlertPreferences } from "./traderAlerts";
import type { KeyCommand } from "./useKeyCommand";

export type BlotterFilter = "all" | "open";

const deskStatusRefreshInMilliseconds = 3_000;

export type RequestInbox = ReturnType<typeof useRequestInbox>;

export function useRequestInbox({
  alerts = notificationAlerts,
  chime = browserChime,
  listensToKeys = true,
}: Readonly<{ alerts?: BrowserAlerts; chime?: Chime; listensToKeys?: boolean }> = {}) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const [streams, setStreams] = useState<QuoteStreamMessage[]>([]);
  const [failure, setFailure] = useState<string | null>(null);
  const [selection, setSelection] = useState<InboxSelection>(noInboxSelection);
  const [choices, setChoices] = useState(0);
  const choose = useCallback((next: InboxSelection) => {
    setSelection(next);
    setChoices((count) => count + 1);
  }, []);
  const [filter, setFilter] = useState<BlotterFilter>("all");
  const [settledChoice, setSettledChoice] = useState<boolean | null>(null);
  const [settledSearch, setSettledSearch] = useState("");
  const [alertPreferences, setAlertPreferences] = useState<TraderAlertPreferences>(() =>
    readTraderAlerts(storedTraderAlerts()),
  );
  const changeAlerts = (change: Partial<TraderAlertPreferences>) =>
    setAlertPreferences((current) => {
      const next = { ...current, ...change };
      storeTraderAlerts(next);
      return next;
    });
  const [openRequestOrder, setOpenRequestOrder] = useState(savedOpenRequestOrder);
  const changeOpenRequestOrder = (order: OpenRequestOrder) => {
    setOpenRequestOrder(order);
    saveOpenRequestOrder(order);
  };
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
      choose({ requestId: inboxFocus.requestId, isChosenSettled: true });
      forgetInboxFocus();
    }
  }, [inboxFocus, choose]);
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

  const openStreams = openRequestsIn(openRequestOrder, streams.filter(isOpen));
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
  const [hedgeCalls, setHedgeCalls] = useState(0);
  const keyboard = useRef({ shownStreams, selected });
  keyboard.current = { shownStreams, selected };
  useEffect(() => {
    if (!listensToKeys) {
      return;
    }
    const onKey = (event: KeyboardEvent) => {
      if (isKeyHeld(event)) {
        return;
      }
      if (event.key === "Escape" && event.target instanceof HTMLElement && event.target.dataset.blotterKey) {
        event.target.blur();
        return;
      }
      const action = blotterKeyActionOf(event.key, event, isTypingIn(event.target));
      const { shownStreams: shown, selected: current } = keyboard.current;
      if (action === null || (action === "applyVolatility" && isOnAControl(event.target))) {
        return;
      }
      event.preventDefault();
      if (action === "hedge") {
        setHedgeCalls((count) => count + 1);
        return;
      }
      if (isTicketKeyAction(action)) {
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
      choose(inboxSelectionOf(shown.find((stream) => stream.RequestId === neighbour) ?? null));
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  });
  const select = (stream: QuoteStreamMessage) => choose(inboxSelectionOf(stream));
  const toggleSettled = () => setSettledChoice(!isSettledExpanded);

  return {
    streams,
    now,
    desk,
    refreshDesk,
    pulledCount,
    haltQuoting,
    resumeQuoting,
    act,
    failure,
    setFailure,
    filter,
    setFilter,
    alertPreferences,
    changeAlerts,
    browserAlerts,
    openRequestOrder,
    changeOpenRequestOrder,
    openStreams,
    settledToday,
    settledShown,
    isSettledExpanded,
    toggleSettled,
    settledSearch,
    setSettledSearch,
    selected,
    isChosen: selected !== null && (isOpen(selected) || selection.requestId === selected.RequestId),
    select,
    choices,
    keyCommand,
    hedgeCalls,
  };
}
