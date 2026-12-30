import { ExpiryStrip } from "@pricing/desk-kit/chains/ExpiryStrip";
import { useChainInTheAddress } from "@pricing/desk-kit/chains/useChainInTheAddress";
import { type ChainSelection, useOptionChainStream } from "@pricing/desk-kit/chains/useOptionChainStream";
import { QuoteTicketsProvider } from "@pricing/desk-kit/quotes/quoteTickets";
import { canRequestPrices, type SignedInTrader } from "@pricing/desk-kit/session/useSignedInTrader";
import { AccountMenu } from "@pricing/desk-kit/shell/AccountMenu";
import { type DeskTheme, type DeskThemePreference, isDarkDeskTheme } from "@pricing/desk-kit/shell/deskTheme";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import type { WidgetKind } from "@pricing/desk-kit/workspaces/widgetKinds";
import { clientFirstWorkspaces } from "@pricing/desk-kit/workspaces/workspaces";
import { lazy, Suspense, useCallback } from "react";
import { useTranslation } from "react-i18next";
import { Redirect, useLocation } from "wouter";
import { addClientMessages } from "../i18n/clientMessages";
import { ClientNotificationsProvider } from "./ClientNotifications";
import { ClientTradePage } from "./ClientTradePage";
import { type ClientSection, clientLocationOf, clientPathOf, clientSections } from "./clientPaths";
import { Glossary } from "./Glossary";
import { NotificationCentre } from "./NotificationCentre";

addClientMessages();

const FirstVisitGuide = lazy(() => import("./FirstVisitGuide").then((module) => ({ default: module.FirstVisitGuide })));
const OwnTrades = lazy(() => import("./OwnTrades").then((module) => ({ default: module.OwnTrades })));
const OwnPortfolioPage = lazy(() => import("./OwnTrades").then((module) => ({ default: module.OwnPortfolioPage })));
const MarketCards = lazy(() => import("./MarketCards").then((module) => ({ default: module.MarketCards })));
const PriceAlertWatch = lazy(() => import("./PriceAlertWatch").then((module) => ({ default: module.PriceAlertWatch })));
const MarketsView = lazy(() =>
  import("@pricing/desk-kit/desk/MarketsView").then((module) => ({ default: module.MarketsView })),
);
const UnderlyingPicker = lazy(() =>
  import("@pricing/desk-kit/chains/UnderlyingPicker").then((module) => ({ default: module.UnderlyingPicker })),
);
const Toaster = lazy(() => import("@/components/ui/sonner").then((module) => ({ default: module.Toaster })));

const WorkspaceHost = lazy(() =>
  import("@pricing/desk-kit/workspaces/WorkspaceHost").then((module) => ({ default: module.WorkspaceHost })),
);

const clientWidgets: readonly WidgetKind[] = ["chain", "ownTrades", "portfolio", "markets"];

const defaultUnderlyingSymbol = "BTC";

const chainAddress = {
  chainOf: (pathname: string) => clientLocationOf(pathname).selection,
  pathOf: (selection: ChainSelection) => clientPathOf("trade", selection),
  isAddressed: (pathname: string) => clientLocationOf(pathname).section === "trade",
  firstChain: { underlyingSymbol: defaultUnderlyingSymbol, expiryDate: "" },
};

type ClientDeskProps = {
  client: SignedInTrader;
  theme: DeskTheme;
  preference: DeskThemePreference;
  setPreference: (preference: DeskThemePreference) => void;
};

export function ClientDesk({ client, theme, preference, setPreference }: Readonly<ClientDeskProps>) {
  const { t } = useTranslation();
  const [pathname, navigate] = useLocation();
  const addressedSection = clientLocationOf(pathname).section;
  const section: ClientSection = addressedSection ?? "trade";
  const [selection, setSelection] = useChainInTheAddress(chainAddress);
  const setSection = (next: ClientSection) => navigate(clientPathOf(next, selection));
  const followsAChain = section === "trade" || section === "workspaces";
  const streamedSelection = followsAChain && selection.expiryDate ? selection : null;
  const { board } = useOptionChainStream(streamedSelection);
  const now = useNow(1_000);
  const showTrade = () => setSection("trade");
  const showChain = (chain: ChainSelection) => {
    setSelection(chain);
    navigate(clientPathOf("trade", chain));
  };
  const selectExpiry = useCallback((expiryDate: string) => setSelection((current) => ({ ...current, expiryDate })), []);
  const openNearestExpiryUnlessChosen = useCallback(
    (expiryDate: string) => setSelection((current) => (current.expiryDate ? current : { ...current, expiryDate })),
    [],
  );

  if (addressedSection === null) {
    return <Redirect to={clientPathOf("trade", selection)} replace />;
  }

  return (
    <QuoteTicketsProvider>
      <ClientNotificationsProvider>
        <div className="client-app">
          <header className="client-header">
            <span className="client-brand">
              <span className="brand-mark" aria-hidden="true" />
              {t("client.brand")}
            </span>
            <nav aria-label={t("client.navigation")} className="client-nav">
              {clientSections.map((candidate) => (
                <button
                  key={candidate}
                  type="button"
                  className="client-nav-item"
                  aria-current={candidate === section ? "page" : undefined}
                  onClick={() => setSection(candidate)}
                >
                  {t(`client.sections.${candidate}`)}
                </button>
              ))}
            </nav>
            <span className="client-header-spacer" />
            <NotificationCentre onShowChain={showChain} />
            <Glossary />
            <AccountMenu
              displayName={client.displayName}
              label={t("client.account.open", { name: client.displayName })}
              preference={preference}
              setPreference={setPreference}
            />
          </header>
          <main className="client-main">
            {section === "markets" && (
              <Suspense fallback={<div className="grid-skeleton" />}>
                <MarketCards onOpen={(underlyingSymbol) => showChain({ underlyingSymbol, expiryDate: "" })} />
                <MarketsView underlyingSymbol={selection.underlyingSymbol} />
              </Suspense>
            )}
            {followsAChain && (
              <div className="client-trade-pickers">
                <Suspense fallback={<span className="client-picker-placeholder">{selection.underlyingSymbol}</span>}>
                  <UnderlyingPicker
                    underlyingSymbol={selection.underlyingSymbol}
                    onPick={(underlyingSymbol) => setSelection({ underlyingSymbol, expiryDate: "" })}
                  />
                </Suspense>
                <ExpiryStrip
                  underlyingSymbol={selection.underlyingSymbol}
                  expiryDate={selection.expiryDate}
                  onSelect={selectExpiry}
                  onNearestExpiry={openNearestExpiryUnlessChosen}
                />
              </div>
            )}
            {section === "trade" && (
              <section className="client-trade" aria-label={t("client.sections.trade")}>
                <ClientTradePage
                  board={board}
                  now={now}
                  canRequestPrices={canRequestPrices(client)}
                  onShowChain={showChain}
                  offersSimpleMode={client.offersSimpleMode === true}
                  guide={
                    <Suspense fallback={null}>
                      <FirstVisitGuide />
                    </Suspense>
                  }
                />
              </section>
            )}
            {section === "workspaces" && (
              <Suspense fallback={<div className="grid-skeleton" />}>
                <WorkspaceHost
                  firstWorkspacesOf={(idOf) =>
                    clientFirstWorkspaces(
                      { trade: t("client.workspaces.trade"), portfolio: t("client.workspaces.portfolio") },
                      idOf,
                    )
                  }
                  offeredKinds={clientWidgets}
                  renderWidget={(kind) => {
                    if (kind === "ownTrades") {
                      return <OwnTrades onTrade={showTrade} onShowChain={showChain} withPortfolio={false} />;
                    }
                    if (kind === "portfolio") {
                      return <OwnPortfolioPage onTrade={showTrade} onShowChain={showChain} />;
                    }
                    if (kind === "markets") {
                      return (
                        <>
                          <MarketCards onOpen={(underlyingSymbol) => showChain({ underlyingSymbol, expiryDate: "" })} />
                          <MarketsView underlyingSymbol={selection.underlyingSymbol} />
                        </>
                      );
                    }
                    return (
                      <section className="client-trade" aria-label={t("client.sections.trade")}>
                        <ClientTradePage
                          board={board}
                          now={now}
                          canRequestPrices={canRequestPrices(client)}
                          onShowChain={showChain}
                        />
                      </section>
                    );
                  }}
                />
              </Suspense>
            )}
            {section === "portfolio" && (
              <Suspense fallback={<div className="grid-skeleton" />}>
                <OwnPortfolioPage onTrade={showTrade} onShowChain={showChain} />
              </Suspense>
            )}
            {section === "activity" && (
              <Suspense fallback={<div className="grid-skeleton" />}>
                <OwnTrades onTrade={showTrade} onShowChain={showChain} withPortfolio={false} />
              </Suspense>
            )}
          </main>
          <Suspense fallback={null}>
            <PriceAlertWatch />
            <Toaster theme={isDarkDeskTheme(theme) ? "dark" : "light"} position="bottom-right" />
          </Suspense>
        </div>
      </ClientNotificationsProvider>
    </QuoteTicketsProvider>
  );
}
