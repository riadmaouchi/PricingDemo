import { useTranslation } from "react-i18next";
import {
  Command,
  CommandDialog,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from "@/components/ui/command";
import { type DeskView, deskViewOptions } from "./TopBar";

export function CommandPalette({
  isOpen,
  onOpenChange,
  availableViews,
  onViewChange,
}: Readonly<{
  isOpen: boolean;
  onOpenChange: (isOpen: boolean) => void;
  availableViews: readonly DeskView[];
  onViewChange: (view: DeskView) => void;
}>) {
  const { t } = useTranslation();
  return (
    <CommandDialog open={isOpen} onOpenChange={onOpenChange} title={t("palette.title")} description={t("palette.hint")}>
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
                  onSelect={() => {
                    onViewChange(option.view);
                    onOpenChange(false);
                  }}
                >
                  {t(option.label)}
                </CommandItem>
              ))}
          </CommandGroup>
        </CommandList>
      </Command>
    </CommandDialog>
  );
}
