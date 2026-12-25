import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { nextOpeningOf } from "./tradingSession";

type ClosedMarketProps = {
  underlyingSymbol: string;
  now: number;
  className: string;
  children: ReactNode;
};

export function ClosedMarket({ underlyingSymbol, now, className, children }: Readonly<ClosedMarketProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const opensAt = nextOpeningOf(underlyingSymbol, now);
  return opensAt === null ? (
    children
  ) : (
    <output className={className}>{t("board.closed", { opening: formatters.appointment.format(opensAt) })}</output>
  );
}
