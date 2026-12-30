import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { HandoverPage } from "./HandoverPage";
import { TakingOverPage } from "./TakingOverPage";
import "./ReviewView.css";

addCockpitViewMessages();

const reviewPages = { takingOver: TakingOverPage, handover: HandoverPage } as const;
type ReviewPage = keyof typeof reviewPages;
const pageNames = Object.keys(reviewPages) as ReviewPage[];

export function ReviewView() {
  const { t } = useTranslation();
  const [page, setPage] = useState<ReviewPage>("takingOver");
  const Page = reviewPages[page];
  return (
    <div className="review">
      <ToggleGroup
        type="single"
        value={page}
        onValueChange={(chosen) => setPage(pageNames.find((name) => name === chosen) ?? page)}
        aria-label={t("review.pages")}
        className="review-pages"
      >
        {pageNames.map((name) => (
          <ToggleGroupItem key={name} value={name}>
            {t(`${name}.title`)}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
      <Page />
    </div>
  );
}
