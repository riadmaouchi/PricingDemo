import { LogOutIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { signOut } from "../session/signOut";
import type { DeskThemePreference } from "../shell/deskTheme";
import { LanguageSwitcher } from "../shell/LanguageSwitcher";
import { ThemeToggle } from "../shell/ThemeToggle";
import "./ClientAccountMenu.css";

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

type ClientAccountMenuProps = {
  displayName: string;
  preference: DeskThemePreference;
  setPreference: (preference: DeskThemePreference) => void;
};

export function ClientAccountMenu({ displayName, preference, setPreference }: Readonly<ClientAccountMenuProps>) {
  const { t } = useTranslation();
  return (
    <Popover>
      <PopoverTrigger asChild>
        <button
          type="button"
          className="client-account-trigger"
          aria-label={t("client.account.open", { name: displayName })}
        >
          <span className="client-account-avatar" aria-hidden="true">
            {initialsOf(displayName)}
          </span>
          <span className="client-account-name">{displayName}</span>
        </button>
      </PopoverTrigger>
      <PopoverContent align="end" className="client-account-menu">
        <p className="client-account-heading">{displayName}</p>
        <div className="client-account-row">
          <span>{t("topBar.language")}</span>
          <LanguageSwitcher />
        </div>
        <div className="client-account-row client-account-row--stacked">
          <span>{t("topBar.theme")}</span>
          <ThemeToggle preference={preference} onChange={setPreference} />
        </div>
        <Button variant="ghost" size="sm" className="client-account-sign-out" onClick={() => void signOut()}>
          <LogOutIcon />
          {t("topBar.signOut")}
        </Button>
      </PopoverContent>
    </Popover>
  );
}
