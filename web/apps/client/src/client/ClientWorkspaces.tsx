import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { MarketsView } from "@pricing/desk-kit/desk/MarketsView";
import { WorkspaceHost } from "@pricing/desk-kit/workspaces/WorkspaceHost";
import type { WidgetKind } from "@pricing/desk-kit/workspaces/widgetKinds";
import { clientFirstWorkspaces } from "@pricing/desk-kit/workspaces/workspaces";
import { useTranslation } from "react-i18next";
import { ClientTradePage } from "./ClientTradePage";
import { MarketCards } from "./MarketCards";
import { OwnPortfolioPage, OwnTrades } from "./OwnTrades";

const clientWidgets: readonly WidgetKind[] = ["chain", "ownTrades", "portfolio", "markets"];

type ClientWorkspacesProps = {
  board: TraderBoard | null;
  now: number;
  underlyingSymbol: string;
  canRequestPrices: boolean;
  onTrade: () => void;
  onShowChain: (chain: ChainSelection) => void;
};

export function ClientWorkspaces({
  board,
  now,
  underlyingSymbol,
  canRequestPrices,
  onTrade,
  onShowChain,
}: Readonly<ClientWorkspacesProps>) {
  const { t } = useTranslation();
  return (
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
          return <OwnTrades onTrade={onTrade} onShowChain={onShowChain} withPortfolio={false} />;
        }
        if (kind === "portfolio") {
          return <OwnPortfolioPage onTrade={onTrade} onShowChain={onShowChain} />;
        }
        if (kind === "markets") {
          return (
            <>
              <MarketCards onOpen={(opened) => onShowChain({ underlyingSymbol: opened, expiryDate: "" })} />
              <MarketsView underlyingSymbol={underlyingSymbol} />
            </>
          );
        }
        return (
          <section className="client-trade" aria-label={t("client.sections.trade")}>
            <ClientTradePage board={board} now={now} canRequestPrices={canRequestPrices} onShowChain={onShowChain} />
          </section>
        );
      }}
    />
  );
}
