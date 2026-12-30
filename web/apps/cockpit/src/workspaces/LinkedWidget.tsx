import { ExpiryStrip } from "@pricing/desk-kit/chains/ExpiryStrip";
import { UnderlyingPicker } from "@pricing/desk-kit/chains/UnderlyingPicker";
import { type ChainSelection, useOptionChainStream } from "@pricing/desk-kit/chains/useOptionChainStream";
import { type ReactNode, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { ChainTopLineContext } from "../chains/chainTopLine";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import type { ShownChain } from "../shell/DeskShell";
import { type WidgetGroup, widgetGroups } from "./linkedWidgets";
import "./LinkedWidget.css";

addCockpitViewMessages();

type LinkedWidgetProps = {
  group: WidgetGroup;
  chain: ChainSelection;
  onChain: (chain: ChainSelection) => void;
  children: (shown: ShownChain) => ReactNode;
};

export function LinkedWidget({
  group,
  chain: { underlyingSymbol, expiryDate },
  onChain,
  children,
}: Readonly<LinkedWidgetProps>) {
  const selection = useMemo(
    () => (expiryDate ? { underlyingSymbol, expiryDate } : null),
    [underlyingSymbol, expiryDate],
  );
  const { board, status } = useOptionChainStream(selection);
  const showExpiry = (chosen: string) => onChain({ underlyingSymbol, expiryDate: chosen });
  return (
    <ChainTopLineContext.Provider value={null}>
      <div className="linked-widget" data-group={group}>
        <div className="linked-widget-chain">
          <div className="linked-widget-underlying">
            <UnderlyingPicker
              underlyingSymbol={underlyingSymbol}
              onPick={(picked) => onChain({ underlyingSymbol: picked, expiryDate: "" })}
            />
          </div>
          <ExpiryStrip underlyingSymbol={underlyingSymbol} expiryDate={expiryDate} onSelect={showExpiry} />
        </div>
        <div className="linked-widget-content">{children({ selection, board, status })}</div>
      </div>
    </ChainTopLineContext.Provider>
  );
}

type WidgetGroupChoiceProps = {
  widget: string;
  group: WidgetGroup | null;
  onGroup: (group: WidgetGroup | null) => void;
};

export function WidgetGroupChoice({ widget, group, onGroup }: Readonly<WidgetGroupChoiceProps>) {
  const { t } = useTranslation();
  const label = t("workspaceGroups.label", { widget });
  return (
    <label className="widget-group" data-group={group ?? undefined} title={label}>
      <span className="widget-group-colour" aria-hidden="true" />
      <select
        aria-label={label}
        value={group ?? ""}
        onChange={(event) => onGroup(widgetGroups.find((offered) => offered === event.target.value) ?? null)}
      >
        <option value="">{t("workspaceGroups.desk")}</option>
        {widgetGroups.map((offered) => (
          <option key={offered} value={offered}>
            {t(`workspaceGroups.${offered}`)}
          </option>
        ))}
      </select>
    </label>
  );
}
