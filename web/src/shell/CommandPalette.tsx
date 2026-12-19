import { useTranslation } from "react-i18next";
import { Command, CommandEmpty, CommandGroup, CommandInput, CommandItem, CommandList } from "@/components/ui/command";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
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
      </DialogContent>
    </Dialog>
  );
}
