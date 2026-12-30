import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import type { PersonalAlert } from "./alertRules";

export function useAlertText() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (alert: PersonalAlert) =>
    t(`personalAlerts.${alert.direction}`, {
      measure: t(`personalAlerts.measures.${alert.measure}`),
      underlying: alert.underlyingSymbol ?? "",
      level:
        alert.measure === "spot"
          ? formatters.price.format(alert.level)
          : `${formatters.volatilityPoints.format(alert.level * 100)} %`,
    }).trim();
}
