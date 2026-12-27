import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf } from "@pricing/desk-kit/quotes/requestInbox";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { OptionDescription } from "../quotes/OptionDescription";
import { AssistantReview } from "./AssistantReview";
import { AssistantSettings } from "./AssistantSettings";
import { type AssistantProposal, isWaiting, proposalsAt, secondsLeft } from "./proposalDecisions";
import type { AssistantActions } from "./useAssistantActions";
import "./AssistantProposals.css";

function useRequestsOfTheDesk(isNeeded: boolean): readonly QuoteStreamMessage[] {
  const requests = useDeskQuoteRequests();
  const [streams, setStreams] = useState<readonly QuoteStreamMessage[]>([]);
  useEffect(() => (isNeeded ? requests.watchBlotter(setStreams) : undefined), [requests, isNeeded]);
  return streams;
}

function useActionName() {
  const { t } = useTranslation();
  const { ticks, amount, expiry, volatilityPoints } = useDeskFormatters();
  return ({ action, value, marks }: AssistantProposal) =>
    t(`assistant.proposals.actions.${action}`, {
      value: (action === "ShiftVolatility" ? ticks : amount).format(value ?? 0),
      ...(marks && {
        chain: `${marks.underlyingSymbol} ${expiry.format(new Date(`${marks.expiryDate}T00:00:00Z`))}`,
        atTheMoney: volatilityPoints.format(marks.atTheMoneyShift),
        skew: volatilityPoints.format(marks.skewShift),
      }),
    });
}

function RequestConcerned({ id, streams }: Readonly<{ id: string; streams: readonly QuoteStreamMessage[] }>) {
  const { t } = useTranslation();
  const stream = streams.find((candidate) => candidate.RequestId === id);
  return (
    <p className="assistant-proposal-request">
      {stream === undefined ? (
        t("assistant.proposals.requestGone", { id: id.slice(-8) })
      ) : (
        <>
          <OptionDescription stream={stream} /> · {clientLabelOf(stream)}
        </>
      )}
    </p>
  );
}

export function AssistantProposals({ actions }: Readonly<{ actions: AssistantActions }>) {
  const { t } = useTranslation();
  const nameOf = useActionName();
  const hasWaiting = actions.proposals.some(isWaiting);
  const now = useNow(1_000);
  const streams = useRequestsOfTheDesk(hasWaiting);
  const { waiting, settled } = proposalsAt(actions.proposals, now);

  return (
    <section className="assistant-proposals" aria-label={t("assistant.proposals.title")}>
      <header>
        <h3>{t("assistant.proposals.title")}</h3>
        <Button type="button" variant="outline" size="sm" onClick={() => actions.switchActions(!actions.isSwitchedOff)}>
          {t(actions.isSwitchedOff ? "assistant.proposals.switchOn" : "assistant.proposals.switchOff")}
        </Button>
      </header>
      {actions.isSwitchedOff && <p className="assistant-state">{t("assistant.proposals.switchedOff")}</p>}
      {actions.hasFailed && (
        <p className="assistant-proposals-failure" role="alert">
          {t("assistant.proposals.failed")}
        </p>
      )}
      <ul className="assistant-proposals-waiting" aria-live="polite">
        {!actions.isSwitchedOff &&
          waiting.map((proposal) => (
            <li key={proposal.id}>
              <strong>{nameOf(proposal)}</strong>
              {proposal.requestId !== null && <RequestConcerned id={proposal.requestId} streams={streams} />}
              <p>{proposal.why}</p>
              <div className="assistant-proposal-decision">
                <Button
                  type="button"
                  size="sm"
                  disabled={actions.isDeciding}
                  aria-label={t("assistant.proposals.approveNamed", { action: nameOf(proposal) })}
                  onClick={() => actions.approve(proposal.id)}
                >
                  {t("assistant.proposals.approve")}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  disabled={actions.isDeciding}
                  aria-label={t("assistant.proposals.rejectNamed", { action: nameOf(proposal) })}
                  onClick={() => actions.reject(proposal.id)}
                >
                  {t("assistant.proposals.reject")}
                </Button>
                <span className="assistant-proposal-time" aria-live="off">
                  {t("assistant.proposals.expiresIn", { seconds: secondsLeft(proposal, now) })}
                </span>
              </div>
            </li>
          ))}
      </ul>
      {settled.length > 0 && (
        <ul className="assistant-proposals-settled">
          {settled.map((proposal) => (
            <li key={proposal.id}>
              {nameOf(proposal)} · {t(`assistant.proposals.statuses.${proposal.status}`)}
              {proposal.ranAlone && ` · ${t("assistant.proposals.ranAlone")}`}
            </li>
          ))}
        </ul>
      )}
      <AssistantSettings actions={actions} />
      <AssistantReview />
    </section>
  );
}
