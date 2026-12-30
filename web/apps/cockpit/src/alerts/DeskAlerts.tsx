import { alertArrivals, type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Link } from "wouter";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { browserChime, type Chime } from "../quotes/arrivalChime";
import { focusRequest } from "../quotes/inboxFocus";
import { storedTraderAlerts } from "../quotes/storedTraderAlerts";
import { readTraderAlerts, soundsFor } from "../quotes/traderAlerts";
import { alertsToAnnounce, type DeskAlert, type KnownAlerts, knownAlertsOf } from "./alertUrgency";
import { PersonalAlertsPanel, PersonalAlertWatch } from "./PersonalAlerts";
import { type AlertReaders, useDeskAlerts } from "./useDeskAlerts";
import { usePersonalAlerts } from "./usePersonalAlerts";
import "./DeskAlerts.css";

addCockpitViewMessages();

const focusTheListItself = (event: Event) => {
  event.preventDefault();
  (event.currentTarget as HTMLElement).focus();
};

type DeskAlertsProps = AlertReaders & { desk: DeskQuotingMessage; browserAlerts?: BrowserAlerts; chime?: Chime };

function AlertLine({ alert, onFollowed }: Readonly<{ alert: DeskAlert; onFollowed: () => void }>) {
  const { t } = useTranslation();
  const follow = () => {
    if (alert.requestId !== undefined) {
      focusRequest(alert.requestId);
    }
    onFollowed();
  };
  return (
    <li className="desk-alert" data-severity={alert.severity}>
      <span className="desk-alert-severity">{t(`deskAlerts.severities.${alert.severity}`)}</span>
      <span data-testid="desk-alert-text">{alert.text}</span>
      <Link href={alert.href} className="desk-alert-action" onClick={follow}>
        {alert.action}
      </Link>
    </li>
  );
}

export function DeskAlerts({
  desk,
  browserAlerts = notificationAlerts,
  chime = browserChime,
  ...readers
}: Readonly<DeskAlertsProps>) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const personal = usePersonalAlerts();
  const { alerts, sourcesRead } = useDeskAlerts(desk, personal.alerts, readers);
  const known = useRef<KnownAlerts>(new Map());
  useEffect(() => {
    const announced = alertsToAnnounce(known.current, alerts);
    known.current = knownAlertsOf(known.current, alerts, sourcesRead);
    for (const alert of announced) {
      const tell = alert.severity === "coming" ? toast.info : toast.warning;
      tell(alert.text);
    }
    alertArrivals(
      announced.map((alert) => ({ requestId: alert.key, text: alert.text })),
      t("deskAlerts.title"),
      document.visibilityState === "hidden",
      browserAlerts,
    );
    if (announced.some((alert) => alert.severity === "urgent") && soundsFor(readTraderAlerts(storedTraderAlerts()))) {
      chime();
    }
  }, [alerts, sourcesRead, t, browserAlerts, chime]);
  return (
    <>
      <PersonalAlertWatch browserAlerts={browserAlerts} />
      <Popover open={isOpen} onOpenChange={setIsOpen}>
        <PopoverTrigger asChild>
          <Button
            type="button"
            size="sm"
            variant="outline"
            className="desk-alerts-open"
            data-severity={alerts[0]?.severity ?? "none"}
          >
            {t("deskAlerts.open", { count: alerts.length })}
          </Button>
        </PopoverTrigger>
        <PopoverContent align="end" className="desk-alerts-popover" onOpenAutoFocus={focusTheListItself}>
          <section aria-label={t("deskAlerts.title")} className="desk-alerts">
            <h3 className="panel-title">{t("deskAlerts.title")}</h3>
            {alerts.length === 0 && <p className="panel-hint">{t("deskAlerts.none")}</p>}
            <ul className="desk-alerts-list">
              {alerts.map((alert) => (
                <AlertLine key={alert.key} alert={alert} onFollowed={() => setIsOpen(false)} />
              ))}
            </ul>
            <p className="panel-hint">{t("deskAlerts.soundHint")}</p>
          </section>
          <PersonalAlertsPanel />
        </PopoverContent>
      </Popover>
    </>
  );
}
