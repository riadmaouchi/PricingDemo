import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { deskLanguages, isDeskLanguage, useDeskLanguage } from "../i18n/deskLanguage";

export function LanguageSwitcher() {
  const { t } = useTranslation();
  const { language, setLanguage } = useDeskLanguage();
  return (
    <ToggleGroup
      type="single"
      size="sm"
      variant="outline"
      value={language}
      onValueChange={(value) => {
        if (isDeskLanguage(value)) {
          setLanguage(value);
        }
      }}
      aria-label={t("topBar.language")}
    >
      {deskLanguages.map((option) => (
        <ToggleGroupItem
          key={option.language}
          value={option.language}
          lang={option.language}
          className="px-2 font-mono text-xs"
        >
          {option.label}
        </ToggleGroupItem>
      ))}
    </ToggleGroup>
  );
}
