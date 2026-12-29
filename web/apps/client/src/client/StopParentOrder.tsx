import { useClientQuoteRequests } from "@pricing/desk-kit/quotes/clientQuoteRequests";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import "./StopParentOrder.css";

type StopParentOrderProps = { orderId: string; onStopped: () => void };

export function StopParentOrder({ orderId, onStopped }: Readonly<StopParentOrderProps>) {
  const { t } = useTranslation();
  const client = useClientQuoteRequests();
  const [step, setStep] = useState<"offered" | "asked" | "sent" | "failed">("offered");
  const stop = () => {
    setStep("sent");
    client.stopOwnParentOrder(orderId).then(onStopped, () => setStep("failed"));
  };
  if (step === "offered" || step === "failed") {
    return (
      <span className="client-parent-order-stop">
        <Button size="sm" variant="outline" onClick={() => setStep("asked")}>
          {t("client.parentOrders.stop")}
        </Button>
        {step === "failed" && <span role="alert">{t("client.parentOrders.stopFailed")}</span>}
      </span>
    );
  }
  return (
    <span className="client-parent-order-stop">
      <span>{t("client.parentOrders.stopFinal")}</span>
      <Button size="sm" variant="destructive" disabled={step === "sent"} onClick={stop}>
        {t("client.parentOrders.confirmStop")}
      </Button>
      <Button size="sm" variant="outline" disabled={step === "sent"} onClick={() => setStep("offered")}>
        {t("client.parentOrders.keepWorking")}
      </Button>
    </span>
  );
}
