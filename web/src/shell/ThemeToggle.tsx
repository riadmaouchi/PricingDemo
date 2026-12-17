import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { type DeskThemePreference, deskThemePreferences } from "./deskTheme";

type ThemeToggleProps = { preference: DeskThemePreference; onChange: (preference: DeskThemePreference) => void };

export function ThemeToggle({ preference, onChange }: Readonly<ThemeToggleProps>) {
  const { t } = useTranslation();
  return (
    <ToggleGroup
      type="single"
      size="sm"
      variant="outline"
      value={preference}
      onValueChange={(value) => {
        if (value) {
          onChange(value as DeskThemePreference);
        }
      }}
      aria-label={t("topBar.theme")}
    >
      {deskThemePreferences.map((option) => (
        <ToggleGroupItem key={option} value={option} className="px-2 text-xs">
          {t(`themes.${option}`)}
        </ToggleGroupItem>
      ))}
    </ToggleGroup>
  );
}
