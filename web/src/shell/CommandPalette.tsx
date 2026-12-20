import { useQuery } from "@tanstack/react-query";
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
import type { ChainSelection } from "../chains/useOptionChainStream";
import { readFromGateway } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";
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
}: Readonly<CommandPaletteProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const underlyings = useQuery({
    queryKey: ["palette-underlyings"],
    queryFn: readUnderlyings,
    enabled: isOpen && onChainChange !== undefined,
    staleTime: 60_000,
  });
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
