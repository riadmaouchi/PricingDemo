import { BookOpenIcon } from "lucide-react";
import type { ComponentPropsWithRef } from "react";
import { useTranslation } from "react-i18next";
import "./Glossary.css";

export function GlossaryTrigger(button: Readonly<ComponentPropsWithRef<"button">>) {
  const { t } = useTranslation();
  return (
    <button type="button" className="glossary-trigger" aria-label={t("client.glossary.title")} {...button}>
      <BookOpenIcon aria-hidden="true" size={16} />
      <span>{t("client.glossary.title")}</span>
    </button>
  );
}
