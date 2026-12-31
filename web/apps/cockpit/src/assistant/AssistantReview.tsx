import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { ProposedAction } from "./proposalDecisions";
import { assistantPath } from "./useAssistantStatus";
import "./AssistantReview.css";
import type * as Wire from "@pricing/desk-kit/wire/traderAgentApi.generated";

const daysReviewed = 7;

const otherEndings = ["rejected", "unanswered", "outOfDate", "ranAlone"] as const;

export type ActionReview = { action: ProposedAction; proposed: number; accepted: number } & Record<
  (typeof otherEndings)[number],
  number
>;

export type AssistantReviewRead = Wire.AssistantReviewResponse;

function ReviewShown({ review }: Readonly<{ review: AssistantReviewRead }>) {
  const { t } = useTranslation();
  const { compactAmount } = useDeskFormatters();
  const tokens = review.tokens.reduce((total, day) => total + day.tokens, 0);
  return (
    <>
      <p>{t("assistant.review.tokens", { tokens: compactAmount.format(tokens) })}</p>
      {review.actions.length === 0 ? (
        <p>{t("assistant.review.nothingProposed")}</p>
      ) : (
        <ul>
          {review.actions.map((action) => (
            <li key={action.action}>
              <strong>{t(`assistant.settings.actions.${action.action}`)}</strong>
              <span>
                {[
                  t("assistant.review.accepted", { accepted: action.accepted, proposed: action.proposed }),
                  ...otherEndings
                    .filter((ending) => action[ending] > 0)
                    .map((ending) => t(`assistant.review.${ending}`, { number: action[ending] })),
                ].join(" · ")}
              </span>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}

export function AssistantReview() {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const review = useQuery({
    queryKey: ["assistant-review"],
    queryFn: () => readFromGateway<AssistantReviewRead>(`${assistantPath}/actions/review?days=${daysReviewed}`),
    enabled: isOpen,
    retry: false,
  });
  return (
    <details className="assistant-review" onToggle={(event) => setIsOpen(event.currentTarget.open)}>
      <summary>{t("assistant.review.title")}</summary>
      {review.isError && <p role="alert">{t("assistant.review.unreadable")}</p>}
      {review.data !== undefined && <ReviewShown review={review.data} />}
    </details>
  );
}
