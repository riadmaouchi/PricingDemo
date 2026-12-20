import { LogOutIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { signOut } from "../session/signOut";
import type { DeskThemePreference } from "./deskTheme";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { ThemeToggle } from "./ThemeToggle";
import "./AccountMenu.css";

export function initialsOf(displayName: string): string {
  return (
    displayName
      .split(/\s+/)
      .map((part) => part[0] ?? "")
      .join("")
      .slice(0, 2)
      .toUpperCase() || "?"
  );
}

type AccountMenuProps = {
  displayName: string;
  label: string;
  preference: DeskThemePreference;
  setPreference: (preference: DeskThemePreference) => void;
};

export function AccountMenu({ displayName, label, preference, setPreference }: Readonly<AccountMenuProps>) {
  const { t } = useTranslation();
  return (
    <Popover>
      <PopoverTrigger asChild>
        <button type="button" className="account-trigger" aria-label={label}>
          <span className="account-avatar" aria-hidden="true">
            {initialsOf(displayName)}
          </span>
          <span className="account-name">{displayName}</span>
        </button>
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
