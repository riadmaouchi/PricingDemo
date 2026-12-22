import { LogOutIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { signOut } from "../session/signOut";
import { AccountTrigger } from "./AccountTrigger";
import type { DeskThemePreference } from "./deskTheme";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { ThemeToggle } from "./ThemeToggle";

export type AccountMenuProps = {
  displayName: string;
  label: string;
  preference: DeskThemePreference;
  setPreference: (preference: DeskThemePreference) => void;
};

export function AccountPopover({ displayName, label, preference, setPreference }: Readonly<AccountMenuProps>) {
  const { t } = useTranslation();
  return (
    <Popover defaultOpen>
      <PopoverTrigger asChild>
        <AccountTrigger displayName={displayName} label={label} />
      </PopoverTrigger>
      <PopoverContent align="end" className="account-menu">
        <p className="account-heading">{displayName}</p>
        <div className="account-row">
          <span>{t("topBar.language")}</span>
          <LanguageSwitcher />
        </div>
        <div className="account-row account-row--stacked">
          <span>{t("topBar.theme")}</span>
          <ThemeToggle preference={preference} onChange={setPreference} />
        </div>
        <Button variant="ghost" size="sm" className="account-sign-out" onClick={() => void signOut()}>
          <LogOutIcon />
          {t("topBar.signOut")}
        </Button>
      </PopoverContent>
    </Popover>
  );
}
