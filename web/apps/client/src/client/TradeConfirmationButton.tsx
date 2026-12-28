import { type DeskFormatters, useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addTradeConfirmationMessages } from "../i18n/tradeConfirmationMessages";
import { download } from "./download";
import type { OwnRequest } from "./OwnTrades";
import {
  type ConfirmationRow,
  confirmationFileNameOf,
  confirmationPageOf,
  type TradeConfirmation,
  tradeConfirmationOf,
  utcInstantOf,
} from "./tradeConfirmation";

addTradeConfirmationMessages();

function rowsOf(confirmation: TradeConfirmation, t: TFunction, formatters: DeskFormatters): ConfirmationRow[] {
  const dollarsOf = (amount: number) => `${formatters.units.format(amount)} USD`;
  return [
    [t("tradeConfirmation.trade"), confirmation.tradeId],
    [t("tradeConfirmation.request"), confirmation.requestId],
    [t("tradeConfirmation.tradedAt"), utcInstantOf(confirmation.tradedAt)],
    [t("tradeConfirmation.strategy"), confirmation.strategyName],
    [t("tradeConfirmation.side"), t(`trades.sides.${confirmation.side}`)],
    [t("tradeConfirmation.quantity"), formatters.units.format(confirmation.quantity)],
    ...confirmation.legs.map(
      (leg, index): ConfirmationRow => [
        t("tradeConfirmation.leg", { position: index + 1 }),
        [
          t(`trades.sides.${leg.side}`),
          formatters.units.format(leg.contracts),
          "×",
          leg.underlyingSymbol,
          leg.expiryDate,
          formatters.strike.format(leg.strike),
          t(`trades.rights.${leg.right}`),
        ].join(" "),
      ],
    ),
    [t("tradeConfirmation.price"), dollarsOf(confirmation.price)],
    [
      t(confirmation.premiumPaid < 0 ? "tradeConfirmation.premiumReceived" : "tradeConfirmation.premiumPaid"),
      dollarsOf(Math.abs(confirmation.premiumPaid)),
    ],
  ];
}

export function TradeConfirmationButton({ request }: Readonly<{ request: OwnRequest }>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const formatters = useDeskFormatters();
  const confirmation = tradeConfirmationOf(request);
  if (confirmation === null) {
    return null;
  }
  const save = () =>
    download(
      confirmationPageOf({
        language,
        title: t("tradeConfirmation.title"),
        rows: rowsOf(confirmation, t, formatters),
        notes: [t("tradeConfirmation.optionsOnly"), t("tradeConfirmation.origin")],
      }),
      "text/html",
      confirmationFileNameOf(confirmation),
    );
  return (
    <Button type="button" size="sm" variant="outline" onClick={save}>
      {t("tradeConfirmation.download")}
    </Button>
  );
}
