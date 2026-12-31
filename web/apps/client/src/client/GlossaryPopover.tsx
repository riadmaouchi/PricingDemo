import { useTranslation } from "react-i18next";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { addGlossaryMessages } from "../i18n/glossaryMessages";
import { GlossaryTrigger } from "./GlossaryTrigger";
import { glossaryTerms } from "./glossaryTerms";

addGlossaryMessages();

export function GlossaryPopover() {
  const { t } = useTranslation();
  return (
    <Popover defaultOpen>
      <PopoverTrigger asChild>
        <GlossaryTrigger />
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
