import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { addQuoteMessages } from "../i18n/quoteMessages";
import { alertArrivals, type BrowserAlerts, notificationAlerts } from "./browserAlerts";
import type { QuoteStreamMessage } from "./quoteStreams";
import { useQuoteStreamWatcher } from "./quoteStreamWatcher";
import { titleWithUnseen } from "./requestInbox";
import { streamNoticeOf } from "./streamNotices";

addQuoteMessages();

export function useStreamNotices(stream: QuoteStreamMessage | null, alerts: BrowserAlerts = notificationAlerts) {
  const { t } = useTranslation();
  const previous = useRef<QuoteStreamMessage | null>(null);
  const unseen = useRef(0);
  const watcher = useQuoteStreamWatcher();
  useEffect(() => {
    const before = previous.current;
    const notice = streamNoticeOf(before, stream);
    previous.current = stream;
    if (before !== stream) {
      watcher?.(before, stream);
    }
    if (notice === null) {
      return;
    }
    const text = t(`quotes.notices.${notice}`);
    if (notice === "traded") {
      toast.success(text);
    } else {
      toast.info(text);
    }
    if (document.visibilityState === "hidden") {
      unseen.current += 1;
      document.title = titleWithUnseen(document.title, unseen.current);
    }
    if (stream !== null) {
      alertArrivals(
        [{ requestId: `${stream.RequestId}-${notice}`, text }],
        t("quotes.notificationTitle"),
        document.visibilityState === "hidden",
        alerts,
      );
    }
  }, [stream, t, alerts, watcher]);
  useEffect(() => {
    const seen = () => {
      if (document.visibilityState === "visible") {
        unseen.current = 0;
        document.title = titleWithUnseen(document.title, 0);
      }
    };
    document.addEventListener("visibilitychange", seen);
    return () => document.removeEventListener("visibilitychange", seen);
  }, []);
}
