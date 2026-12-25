import { tradingAndExpired } from "@pricing/desk-kit/chains/expiryCalendar";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { StopWatching } from "@pricing/desk-kit/quotes/quoteRequestHub";
import { isOpen as isOpenRequest, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
  CommandShortcut,
} from "@/components/ui/command";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { favouriteKey } from "../chains/favouriteChains";
import { focusRequest } from "../quotes/inboxFocus";
import { viewShortcutOf } from "./deskShortcuts";
import { type DeskView, deskViewOptions } from "./TopBar";

export const paletteUnderlyingsPath = "/api/instruments/underlyings?limit=100";

type CommandPaletteProps = {
  isOpen: boolean;
  onOpenChange: (isOpen: boolean) => void;
  availableViews: readonly DeskView[];
  onViewChange: (view: DeskView) => void;
  favourites?: readonly ChainSelection[];
  onChainChange?: (chain: ChainSelection) => void;
  onShowShortcuts?: () => void;
  onSignOut?: () => void;
  readUnderlyings?: () => Promise<string[]>;
  underlyingSymbol?: string;
  readExpiries?: (underlyingSymbol: string) => Promise<string[]>;
  watchRequests?: ((onViews: (views: QuoteStreamMessage[]) => void) => StopWatching) | undefined;
};

export function CommandPalette({
  isOpen,
  onOpenChange,
  availableViews,
  onViewChange,
  favourites = [],
  onChainChange,
  onShowShortcuts,
  onSignOut,
  readUnderlyings = () => readFromGateway<string[]>(paletteUnderlyingsPath),
  underlyingSymbol,
  readExpiries = (underlying) => readFromGateway<string[]>(`/api/instruments/underlyings/${underlying}/expiries`),
  watchRequests,
}: Readonly<CommandPaletteProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const desk = useDeskQuoteRequests();
  const watchesRequests = isOpen && availableViews.includes("quoteRequests");
  const watch = useRef(watchRequests ?? desk.watchBlotter);
  watch.current = watchRequests ?? desk.watchBlotter;
  const [requests, setRequests] = useState<QuoteStreamMessage[]>([]);
  useEffect(() => (watchesRequests ? watch.current(setRequests) : undefined), [watchesRequests]);
  const openRequests = watchesRequests ? requests.filter(isOpenRequest) : [];
  const requestNameOf = (request: QuoteStreamMessage) =>
    [
      request.ClientName ?? request.ClientId,
      request.UnderlyingSymbol,
      request.StrategyName === "Option"
        ? `${formatters.strike.format(Number(request.Strike))} ${request.Right}`
        : request.StrategyName,
      `× ${formatters.amount.format(Number(request.Quantity))}`,
    ].join(" ");
  const underlyings = useQuery({
    queryKey: ["palette-underlyings"],
    queryFn: readUnderlyings,
    enabled: isOpen && onChainChange !== undefined,
    staleTime: 60_000,
  });
  const expiries = useQuery({
    queryKey: ["expiries", underlyingSymbol],
    queryFn: () => readExpiries(underlyingSymbol ?? ""),
    enabled: isOpen && onChainChange !== undefined && Boolean(underlyingSymbol),
    staleTime: 60_000,
  });
  const now = useDeskClock().now();
  const tradingExpiries = tradingAndExpired(underlyingSymbol ?? "", expiries.data ?? [], now).trading;
  const run = (action: () => void) => () => {
    action();
    onOpenChange(false);
  };
  const chainNameOf = (chain: ChainSelection) =>
    `${chain.underlyingSymbol} ${formatters.expiry.format(new Date(`${chain.expiryDate}T00:00:00Z`))}`;
  return (
    <Dialog open={isOpen} onOpenChange={onOpenChange}>
      <DialogContent className="top-1/3 translate-y-0 overflow-hidden p-0" showCloseButton={false}>
        <DialogHeader className="sr-only">
          <DialogTitle>{t("palette.title")}</DialogTitle>
          <DialogDescription>{t("palette.hint")}</DialogDescription>
        </DialogHeader>
        <Command label={t("palette.title")}>
          <CommandInput placeholder={t("palette.placeholder")} />
          <CommandList>
            <CommandEmpty>{t("palette.nothing")}</CommandEmpty>
            <CommandGroup heading={t("palette.views")}>
              {deskViewOptions
                .filter((option) => availableViews.includes(option.view))
                .map((option) => (
                  <CommandItem
                    key={option.view}
                    value={t(option.label)}
                    onSelect={run(() => onViewChange(option.view))}
                  >
                    {t(option.label)}
                    <CommandShortcut>{viewShortcutOf(option.view)}</CommandShortcut>
                  </CommandItem>
                ))}
            </CommandGroup>
            {onChainChange && favourites.length > 0 && (
              <CommandGroup heading={t("palette.favourites")}>
                {favourites.map((chain) => (
                  <CommandItem
                    key={favouriteKey(chain)}
                    value={`${chainNameOf(chain)} ${chain.expiryDate}`}
                    onSelect={run(() => {
                      onChainChange(chain);
                      onViewChange("chain");
                    })}
                  >
                    {chainNameOf(chain)}
                  </CommandItem>
                ))}
              </CommandGroup>
            )}
            {openRequests.length > 0 && (
              <CommandGroup heading={t("palette.requests")}>
                {openRequests.map((request) => (
                  <CommandItem
                    key={request.RequestId}
                    value={`${requestNameOf(request)} ${request.RequestId}`}
                    onSelect={run(() => {
                      focusRequest(request.RequestId);
                      onViewChange("quoteRequests");
                    })}
                  >
                    {requestNameOf(request)}
                  </CommandItem>
                ))}
              </CommandGroup>
            )}
            {onChainChange && underlyingSymbol && tradingExpiries.length > 0 && (
              <CommandGroup heading={t("palette.expiries", { underlying: underlyingSymbol })}>
                {tradingExpiries.map((expiryDate) => (
                  <CommandItem
                    key={expiryDate}
                    value={`${chainNameOf({ underlyingSymbol, expiryDate })} ${expiryDate}`}
                    onSelect={run(() => {
                      onChainChange({ underlyingSymbol, expiryDate });
                      onViewChange("chain");
                    })}
                  >
                    {chainNameOf({ underlyingSymbol, expiryDate })}
                  </CommandItem>
                ))}
              </CommandGroup>
            )}
            {onChainChange && (underlyings.data ?? []).length > 0 && (
              <CommandGroup heading={t("palette.underlyings")}>
                {(underlyings.data ?? []).map((underlyingSymbol) => (
                  <CommandItem
                    key={underlyingSymbol}
                    value={underlyingSymbol}
                    onSelect={run(() => {
                      onChainChange({ underlyingSymbol, expiryDate: "" });
                      onViewChange("chain");
                    })}
                  >
                    {underlyingSymbol}
                  </CommandItem>
                ))}
              </CommandGroup>
            )}
            {(onShowShortcuts || onSignOut) && (
              <CommandGroup heading={t("palette.actions")}>
                {onShowShortcuts && (
                  <CommandItem value={t("palette.showShortcuts")} onSelect={run(onShowShortcuts)}>
                    {t("palette.showShortcuts")}
                    <CommandShortcut>?</CommandShortcut>
                  </CommandItem>
                )}
                {onSignOut && (
                  <CommandItem value={t("palette.signOut")} onSelect={run(onSignOut)}>
                    {t("palette.signOut")}
                  </CommandItem>
                )}
              </CommandGroup>
            )}
          </CommandList>
        </Command>
      </DialogContent>
    </Dialog>
  );
}
