import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { DeskLimitRaiseMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import "./LimitRaises.css";

addCockpitViewMessages();

export type LimitRaisesProps = { raises: readonly DeskLimitRaiseMessage[]; onDecided: () => void };

export function LimitRaises({ raises, onDecided }: Readonly<LimitRaisesProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  if (raises.length === 0) {
    return null;
  }
  const decide = (decision: Promise<string | null>) => {
    void decision
      .then((refusal) => {
        if (refusal !== null) {
          toast.error(t(`limitRaise.refusals.${refusal}`, { defaultValue: refusal }));
        }
        onDecided();
      })
      .catch(() => toast.error(t("limitRaise.failed")));
  };
  return (
    <ul className="limit-raises" aria-label={t("limitRaise.open")}>
      {raises.map((raise) => (
        <li key={raise.RaiseId} className="limit-raise" title={raise.Reason}>
          <span>
            {t(raise.ApprovedBy === null ? "limitRaise.waiting" : "limitRaise.approved", {
              limit: t(`limitRaise.limits.${raise.Limit}`),
              usual: formatters.compactAmount.format(Number(raise.UsualLimit)),
              raised: formatters.compactAmount.format(Number(raise.RaisedTo)),
              askedBy: raise.AskedBy,
              approvedBy: raise.ApprovedBy,
              reason: raise.Reason,
            })}
          </span>
          {raise.MayApprove && (
            <Button type="button" size="sm" onClick={() => decide(client.approveLimitRaise(raise.RaiseId))}>
              {t("limitRaise.approve")}
            </Button>
          )}
          <Button type="button" size="sm" variant="outline" onClick={() => decide(client.endLimitRaise(raise.RaiseId))}>
            {t(raise.ApprovedBy === null ? "limitRaise.decline" : "limitRaise.end")}
          </Button>
        </li>
      ))}
    </ul>
  );
}
