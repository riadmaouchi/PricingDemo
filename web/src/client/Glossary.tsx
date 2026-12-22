import { BookOpenIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import "./Glossary.css";

export const glossaryTerms = [
  "call",
  "put",
  "strike",
  "expiry",
  "premium",
  "forward",
  "impliedVolatility",
  "delta",
  "breakeven",
] as const;

export function Glossary() {
  const { t } = useTranslation();
  return (
    <Popover>
      <PopoverTrigger asChild>
        <button type="button" className="glossary-trigger" aria-label={t("client.glossary.title")}>
          <BookOpenIcon aria-hidden="true" size={16} />
          <span>{t("client.glossary.title")}</span>
        </button>
      </PopoverTrigger>
      <PopoverContent align="end" className="glossary">
        <h2 className="glossary-title">{t("client.glossary.title")}</h2>
        <dl className="glossary-terms">
          {glossaryTerms.map((term) => (
            <div key={term} className="glossary-term">
              <dt>{t(`client.glossary.terms.${term}.name`)}</dt>
              <dd>{t(`client.glossary.terms.${term}.meaning`)}</dd>
            </div>
          ))}
        </dl>
      </PopoverContent>
    </Popover>
  );
}
