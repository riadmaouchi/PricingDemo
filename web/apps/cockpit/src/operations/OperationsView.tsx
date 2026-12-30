import { lazy } from "react";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { PagedView } from "../shell/PagedView";
import { SettingsHistory } from "./SettingsHistory";

addCockpitViewMessages();

const AutoPricingRulesEditor = lazy(() =>
  import("../quotes/AutoPricingRulesEditor").then((module) => ({ default: module.AutoPricingRulesEditor })),
);
const TokenLedgerView = lazy(() =>
  import("../tokens/TokenLedgerView").then((module) => ({ default: module.TokenLedgerView })),
);
const InstrumentsBrowser = lazy(() =>
  import("../instruments/InstrumentsBrowser").then((module) => ({ default: module.InstrumentsBrowser })),
);
const SourcedMarketsView = lazy(() =>
  import("../markets/SourcedMarketsView").then((module) => ({ default: module.SourcedMarketsView })),
);

export function OperationsView({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  const { t } = useTranslation();
  return (
    <PagedView
      label={t("operations.pages")}
      loadingLabel={t("operations.loading")}
      pages={[
        {
          name: "history",
          title: t("operations.history.title"),
          content: () => <SettingsHistory key={underlyingSymbol} underlyingSymbol={underlyingSymbol} />,
        },
        { name: "rules", title: t("operations.rules"), content: () => <AutoPricingRulesEditor /> },
        { name: "tokens", title: t("deskViews.tokens"), content: () => <TokenLedgerView /> },
        { name: "referential", title: t("deskViews.instruments"), content: () => <InstrumentsBrowser /> },
        {
          name: "sources",
          title: t("operations.sources"),
          content: () => <SourcedMarketsView underlyingSymbol={underlyingSymbol} />,
        },
      ]}
    />
  );
}
