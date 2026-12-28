import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { SendHorizontalIcon, SquareIcon } from "lucide-react";
import { type KeyboardEvent, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { startOfTheDay } from "../analysis/dayFigures";
import { AssistantProposals } from "./AssistantProposals";
import { longestQuestion } from "./assistantAnswers";
import type { Exchange } from "./assistantConversation";
import { DeskWatch } from "./DeskWatch";
import { useAssistantActions } from "./useAssistantActions";
import { useAssistantConversation } from "./useAssistantConversation";
import { useAssistantStatus } from "./useAssistantStatus";
import "./DeskAssistant.css";

const knownReadings = [
  "describe_spot",
  "describe_venues",
  "describe_chain_inputs",
  "describe_requests",
  "describe_request_pricing",
  "describe_desk",
  "describe_desk_marks",
  "describe_desk_result",
  "describe_positions",
  "describe_economic_calendar",
  "describe_venue_announcements",
] as const;

function ExchangeShown({ exchange }: Readonly<{ exchange: Exchange }>) {
  const { t } = useTranslation();
  const readings = knownReadings.filter((reading) => exchange.readings.includes(reading));
  return (
    <li className="assistant-exchange">
      <p className="assistant-question">
        {exchange.events === undefined
          ? exchange.question
          : exchange.events.map((event) => t(`assistant.watch.events.${event}`)).join(" · ")}
      </p>
      {readings.length > 0 && (
        <p className="assistant-readings">
          {t("assistant.read", { readings: readings.map((reading) => t(`assistant.readings.${reading}`)).join(", ") })}
        </p>
      )}
      {exchange.answer !== "" && <p className="assistant-answer">{exchange.answer}</p>}
      {exchange.ending === null && <p className="assistant-state">{t("assistant.answering")}</p>}
      {exchange.ending !== null && exchange.ending !== "Answered" && (
        <p className="assistant-state">{t(`assistant.endings.${exchange.ending}`)}</p>
      )}
    </li>
  );
}

const readyQuestions = ["morning", "result"] as const;

const toTheSecond = (instant: number) => `${new Date(instant).toISOString().slice(0, 19)}Z`;

const noChain: readonly ChainSelection[] = [];

export function DeskAssistant({ chains = noChain }: Readonly<{ chains?: readonly ChainSelection[] }>) {
  const { t } = useTranslation();
  const { compactAmount } = useDeskFormatters();
  const clock = useDeskClock();
  const status = useAssistantStatus(true);
  const { exchanges, ask, look, stop } = useAssistantConversation();
  const [typed, setTyped] = useState("");
  const isAnswering = exchanges.at(-1)?.ending === null;
  const actions = useAssistantActions(isAnswering);
  const offersActions = actions.offered.length > 0;
  const question = typed.trim();

  const send = () => {
    if (question === "" || isAnswering) {
      return;
    }
    setTyped("");
    void ask(question);
  };
  const sendOnEnter = (event: KeyboardEvent) => {
    if (event.key === "Enter" && !event.shiftKey && !event.nativeEvent.isComposing) {
      event.preventDefault();
      send();
    }
  };

  return (
    <section className="desk-assistant" aria-label={t("assistant.title")}>
      <header className="assistant-header">
        <h2>{t("assistant.title")}</h2>
        {status !== null && status.secondsBetweenLooks !== undefined && status.secondsBetweenLooks > 0 && (
          <DeskWatch
            look={look}
            chains={chains}
            secondsBetweenLooks={status.secondsBetweenLooks}
            hasTokensLeft={status.tokensSpentToday < status.dailyTokens}
          />
        )}
        {status !== null && (
          <span className="assistant-tokens">
            {t("assistant.tokens", {
              spent: compactAmount.format(status.tokensSpentToday),
              ceiling: compactAmount.format(status.dailyTokens),
            })}
          </span>
        )}
      </header>
      <div className="assistant-conversation" role="log" aria-busy={isAnswering} aria-label={t("assistant.log")}>
        {exchanges.length === 0 ? (
          <p className="assistant-state">{t(offersActions ? "assistant.emptyWithActions" : "assistant.empty")}</p>
        ) : (
          <ol>
            {exchanges.map((exchange) => (
              <ExchangeShown key={exchange.id} exchange={exchange} />
            ))}
          </ol>
        )}
      </div>
      <div className="assistant-ready-questions">
        {readyQuestions.map((ready) => (
          <Button
            key={ready}
            type="button"
            variant="outline"
            size="sm"
            disabled={isAnswering}
            onClick={() =>
              void ask(t(`assistant.ready.${ready}.question`, { since: toTheSecond(startOfTheDay(clock.now())) }))
            }
          >
            {t(`assistant.ready.${ready}.label`)}
          </Button>
        ))}
      </div>
      {actions.settings.length > 0 && <AssistantProposals actions={actions} />}
      <form
        className="assistant-ask"
        onSubmit={(event) => {
          event.preventDefault();
          send();
        }}
      >
        <Textarea
          aria-label={t("assistant.question")}
          placeholder={t("assistant.placeholder")}
          maxLength={longestQuestion}
          value={typed}
          onChange={(event) => setTyped(event.target.value)}
          onKeyDown={sendOnEnter}
        />
        {isAnswering ? (
          <Button type="button" variant="outline" size="sm" onClick={stop}>
            <SquareIcon aria-hidden="true" />
            {t("assistant.stop")}
          </Button>
        ) : (
          <Button type="submit" size="sm" disabled={question === ""}>
            <SendHorizontalIcon aria-hidden="true" />
            {t("assistant.ask")}
          </Button>
        )}
      </form>
    </section>
  );
}
