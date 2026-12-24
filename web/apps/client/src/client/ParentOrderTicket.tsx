import { useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useClientQuoteRequests } from "@pricing/desk-kit/quotes/clientQuoteRequests";
import { amountToWire, type ClientSide, type QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { useQueryClient } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { addClientMessages } from "../i18n/clientMessages";
import { clientParentOrdersQueryKey } from "./ClientParentOrders";
import { parentOrderDurationOf, quantityStepOf } from "./parentOrderTerms";
import "./ParentOrderTicket.css";

addClientMessages();

function ParentOrderForm({ option }: Readonly<{ option: QuotedOptionRequest }>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const client = useClientQuoteRequests();
  const queryClient = useQueryClient();
  const quantityId = useId();
  const durationId = useId();
  const limitId = useId();
  const [side, setSide] = useState<ClientSide>(option.asked?.side ?? "Buy");
  const [quantity, setQuantity] = useState(String(option.asked?.contracts ?? 1));
  const [duration, setDuration] = useState("60");
  const [limit, setLimit] = useState("");
  const [notice, setNotice] = useState<string | null>(null);
  const [isSending, setIsSending] = useState(false);
  const start = async () => {
    const quantityWire = amountToWire(quantity, language);
    const minutes = parentOrderDurationOf(duration);
    const limitPrice = limit.trim() === "" ? null : amountToWire(limit, language);
    if (quantityWire === null || minutes === null || (limit.trim() !== "" && limitPrice === null)) {
      setNotice(t("client.parentOrders.invalid"));
      return;
    }
    setIsSending(true);
    try {
      const order = await client.startParentOrder(
        option,
        side,
        quantityWire,
        quantityStepOf(quantityWire),
        minutes,
        limitPrice,
      );
      setNotice(
        order.Refusal === null
          ? t("client.parentOrders.started", { minutes })
          : t("client.parentOrders.refused", { reason: order.Refusal }),
      );
      await queryClient.invalidateQueries({ queryKey: clientParentOrdersQueryKey });
    } catch {
      setNotice(t("client.parentOrders.failed"));
    } finally {
      setIsSending(false);
    }
  };
  return (
    <section className="parent-order-ticket" aria-label={t("client.parentOrders.title")}>
      <h3>{t("client.parentOrders.title")}</h3>
      <p className="parent-order-explain">{t("client.parentOrders.explain")}</p>
      <fieldset className="parent-order-sides" aria-label={t("client.parentOrders.side")}>
        {(["Buy", "Sell"] as const).map((choice) => (
          <Button
            key={choice}
            type="button"
            size="sm"
            aria-pressed={side === choice}
            variant={side === choice ? "secondary" : "outline"}
            onClick={() => setSide(choice)}
          >
            {t(choice === "Buy" ? "client.parentOrders.buy" : "client.parentOrders.sell")}
          </Button>
        ))}
      </fieldset>
      <label htmlFor={quantityId}>{t("client.parentOrders.quantity")}</label>
      <Input
        id={quantityId}
        inputMode="decimal"
        value={quantity}
        onChange={(event) => setQuantity(event.target.value)}
      />
      <label htmlFor={durationId}>{t("client.parentOrders.duration")}</label>
      <Input
        id={durationId}
        inputMode="numeric"
        value={duration}
        onChange={(event) => setDuration(event.target.value)}
      />
      <label htmlFor={limitId}>{t("client.parentOrders.limit")}</label>
      <Input id={limitId} inputMode="decimal" value={limit} onChange={(event) => setLimit(event.target.value)} />
      <Button type="button" size="sm" disabled={isSending} onClick={() => void start()}>
        {t("client.parentOrders.start")}
      </Button>
      {notice === null ? null : <output className="parent-order-notice">{notice}</output>}
    </section>
  );
}

export function ParentOrderTicket() {
  const { ticket } = useQuoteTickets();
  if (ticket === null) {
    return null;
  }
  return <ParentOrderForm key={ticket.option.optionId} option={ticket.option} />;
}
