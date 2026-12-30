import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import type { RequestInbox } from "./useRequestInbox";

type InboxAlerts = Pick<RequestInbox, "alertPreferences" | "changeAlerts" | "browserAlerts">;

export function InboxAlertSettings({
  inbox: { alertPreferences, changeAlerts, browserAlerts },
}: Readonly<{ inbox: InboxAlerts }>) {
  const { t } = useTranslation();
  return (
    <>
      {browserAlerts.permission === "default" && (
        <Button type="button" variant="outline" size="sm" onClick={browserAlerts.enable}>
          {t("blotter.enableBrowserAlerts")}
        </Button>
      )}
      {browserAlerts.permission === "granted" && <output className="panel-hint">{t("blotter.browserAlertsOn")}</output>}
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
    </>
  );
}
