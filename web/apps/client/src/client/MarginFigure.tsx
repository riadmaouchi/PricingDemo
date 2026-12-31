import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import { addOwnTokenAccountMessages } from "../i18n/ownTokenAccountMessages";
import type { OwnTokenAccountReading } from "./OwnTokenAccount";
import { useOwnTokenAccount } from "./useOwnTokenAccount";

addOwnTokenAccountMessages();

type MarginState = "unknown" | "none" | "awaitingSettlement" | "covered" | "missing";

const hasASaleToSettle = (account: OwnTokenAccountReading) =>
  account.settlements.some((settlement) => !settlement.isBought && settlement.settledAt === null);

export function marginStateOf(account: OwnTokenAccountReading | undefined): MarginState {
  if (!account?.margin.isMeasured || account.margin.required === null) {
    return "unknown";
  }
  if ((account.margin.tokensMissing ?? 0) > 0) {
    return "missing";
  }
  if (account.margin.required > 0) {
    return "covered";
  }
  return hasASaleToSettle(account) ? "awaitingSettlement" : "none";
}

export function MarginFigure() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { data: account } = useOwnTokenAccount();
  const state = marginStateOf(account);
  const required = account?.margin.required ?? null;
  return (
    <div>
      <dt>{t("ownTokens.marginRequired")}</dt>
      <dd>{state === "unknown" || required === null ? "—" : formatters.units.format(required)}</dd>
      <dd className="portfolio-figure-note" data-state={state}>
        {t(`ownTokens.margins.${state}`, { missing: formatters.units.format(account?.margin.tokensMissing ?? 0) })}
      </dd>
    </div>
  );
}
