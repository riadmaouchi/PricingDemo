import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { allows, type DeskQuotingMessage, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import type { Act } from "./RequestDetail";
import "./RequestHandling.css";

addCockpitViewMessages();

type HandledRequest = Pick<QuoteStreamMessage, "HandledBy">;
type DeskPresence = Pick<DeskQuotingMessage, "PresentTraders" | "SignsAs"> | null;

export function HandlerMark({ stream, desk }: Readonly<{ stream: HandledRequest; desk: DeskPresence }>) {
  const { t } = useTranslation();
  if (!stream.HandledBy) {
    return null;
  }
  const isMine = stream.HandledBy === desk?.SignsAs;
  return (
    <span className={isMine ? "handler-mark handler-mark--mine" : "handler-mark"}>
      {isMine ? t("requestHandling.markYou") : stream.HandledBy}
    </span>
  );
}

export function RequestHandling({
  stream,
  desk,
  act,
}: Readonly<{ stream: QuoteStreamMessage; desk: DeskPresence; act: Act }>) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  if (!allows(stream, "Assign")) {
    return null;
  }
  const handler = stream.HandledBy ?? null;
  const isMine = handler !== null && handler === desk?.SignsAs;
  const colleagues = (desk?.PresentTraders ?? []).filter((trader) => trader !== desk?.SignsAs && trader !== handler);
  const state = () => {
    if (handler === null) {
      return t("requestHandling.nobody");
    }
    return isMine ? t("requestHandling.you") : t("requestHandling.colleague", { trader: handler });
  };
  return (
    <fieldset className="request-handling" aria-label={t("requestHandling.label")}>
      <span className="request-handling-state">{state()}</span>
      {isMine ? (
        <Button size="sm" variant="ghost" onClick={() => act(client.release(stream.RequestId))}>
          {t("requestHandling.release")}
        </Button>
      ) : (
        <Button size="sm" variant="outline" onClick={() => act(client.takeOn(stream.RequestId))}>
          {t(handler === null ? "requestHandling.takeOn" : "requestHandling.takeOver")}
        </Button>
      )}
      {colleagues.length > 0 && (
        <select
          aria-label={t("requestHandling.handOver")}
          value=""
          onChange={(event) => act(client.handOver(stream.RequestId, event.target.value))}
        >
          <option value="" disabled>
            {t("requestHandling.handOver")}
          </option>
          {colleagues.map((colleague) => (
            <option key={colleague} value={colleague}>
              {colleague}
            </option>
          ))}
        </select>
      )}
    </fieldset>
  );
}
