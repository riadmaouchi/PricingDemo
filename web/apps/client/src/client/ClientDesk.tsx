import { ExpiryStrip } from "@pricing/desk-kit/chains/ExpiryStrip";
import { type ChainSelection, useOptionChainStream } from "@pricing/desk-kit/chains/useOptionChainStream";
import { QuoteTicketsProvider } from "@pricing/desk-kit/quotes/quoteTickets";
import { canRequestPrices, type SignedInTrader } from "@pricing/desk-kit/session/useSignedInTrader";
import { AccountMenu } from "@pricing/desk-kit/shell/AccountMenu";
import { type DeskTheme, type DeskThemePreference, isDarkDeskTheme } from "@pricing/desk-kit/shell/deskTheme";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { clientFirstWorkspaces, type WidgetKind } from "@pricing/desk-kit/workspaces/workspaces";
import { lazy, Suspense, useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { addClientMessages } from "../i18n/clientMessages";
import { ClientNotificationsProvider } from "./ClientNotifications";
import { ClientTradePage } from "./ClientTradePage";
import { FirstVisitGuide } from "./FirstVisitGuide";
import { Glossary } from "./Glossary";
import { MarketCards } from "./MarketCards";
import { NotificationCentre } from "./NotificationCentre";

addClientMessages();

const OwnTrades = lazy(() => import("./OwnTrades").then((module) => ({ default: module.OwnTrades })));
const OwnPortfolioPage = lazy(() => import("./OwnTrades").then((module) => ({ default: module.OwnPortfolioPage })));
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

export const clientSections = ["markets", "trade", "portfolio", "workspaces", "activity"] as const;

const clientWidgets: readonly WidgetKind[] = ["chain", "ownTrades", "portfolio", "markets"];
export type ClientSection = (typeof clientSections)[number];

const defaultUnderlyingSymbol = "BTC";

type ClientDeskProps = {
  client: SignedInTrader;
  theme: DeskTheme;
  preference: DeskThemePreference;
  setPreference: (preference: DeskThemePreference) => void;
};

export function ClientDesk({ client, theme, preference, setPreference }: Readonly<ClientDeskProps>) {
  const { t } = useTranslation();
  const [section, setSection] = useState<ClientSection>("trade");
  const [selection, setSelection] = useState<ChainSelection>({
    underlyingSymbol: defaultUnderlyingSymbol,
    expiryDate: "",
  });
  const followsAChain = section === "trade" || section === "workspaces";
  const streamedSelection = followsAChain && selection.expiryDate ? selection : null;
  const { board } = useOptionChainStream(streamedSelection);
  const now = useNow(1_000);
  const showTrade = () => setSection("trade");
  const showChain = (chain: ChainSelection) => {
    setSelection(chain);
    showTrade();
  };
  const selectExpiry = useCallback((expiryDate: string) => setSelection((current) => ({ ...current, expiryDate })), []);
  const openNearestExpiryUnlessChosen = useCallback(
    (expiryDate: string) => setSelection((current) => (current.expiryDate ? current : { ...current, expiryDate })),
    [],
  );

  return (
    <QuoteTicketsProvider>
      <ClientNotificationsProvider>
        <div className="client-app">
          <header className="client-header">
            <span className="client-brand">
              <span className="brand-mark" aria-hidden="true">
                ◆
              </span>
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
              <>
                <MarketCards onOpen={(underlyingSymbol) => showChain({ underlyingSymbol, expiryDate: "" })} />
                <Suspense fallback={<div className="grid-skeleton" />}>
                  <MarketsView underlyingSymbol={selection.underlyingSymbol} />
                </Suspense>
              </>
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
                  guide={<FirstVisitGuide />}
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
                      return <MarketsView underlyingSymbol={selection.underlyingSymbol} />;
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
            <Toaster theme={isDarkDeskTheme(theme) ? "dark" : "light"} position="bottom-right" />
          </Suspense>
        </div>
      </ClientNotificationsProvider>
    </QuoteTicketsProvider>
  );
}
