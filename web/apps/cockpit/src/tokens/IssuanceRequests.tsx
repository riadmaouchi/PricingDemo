import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { LedgerAccountButton } from "./LedgerAccountButton";
import { approveIssuance, type IssuanceRequest, movementRefusalOf, tokenLedgerKey } from "./tokenLedger";
import "./IssuanceRequests.css";

type IssuanceRequestsProps = {
  requests: readonly IssuanceRequest[];
  now: number;
  onOpenAccount: (accountId: string) => void;
};

export function IssuanceRequests({ requests, now, onOpenAccount }: Readonly<IssuanceRequestsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const queryClient = useQueryClient();
  const titleId = useId();
  const approval = useMutation({
    mutationFn: approveIssuance,
    onSettled: () => queryClient.invalidateQueries({ queryKey: tokenLedgerKey }),
  });
  return (
    <section className="issuance-requests" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("tokens.issuances.title")}</h3>
      <p className="panel-hint">{t("tokens.issuances.hint")}</p>
      {approval.isError && (
        <p className="issuance-requests-refused" role="alert">
          {t(`tokens.movement.refusals.${movementRefusalOf(approval.error)}`)}
        </p>
      )}
      <Table className="desk-table text-xs" aria-labelledby={titleId}>
        <TableHeader>
          <TableRow>
            {(["account", "amount", "requestedBy", "requestedAt", "approval"] as const).map((column) => (
              <TableHead key={column}>{t(`tokens.issuances.${column}`)}</TableHead>
            ))}
          </TableRow>
        </TableHeader>
        <TableBody>
          {requests.map((request) => (
            <TableRow key={request.movementId}>
              <TableCell>
                <LedgerAccountButton accountId={request.account} onOpen={onOpenAccount} />
              </TableCell>
              <TableCell>{formatters.units.format(request.amount)}</TableCell>
              <TableCell>{request.requestedBy}</TableCell>
              <TableCell>
                <time
                  dateTime={request.requestedAt}
                  title={formatters.appointment.format(Date.parse(request.requestedAt))}
                >
                  {relativeTimeOf(Date.parse(request.requestedAt), now, formatters.relativeTime)}
                </time>
              </TableCell>
              <TableCell>
                {request.youMayApprove ? (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={approval.isPending}
                    onClick={() => approval.mutate(request)}
                  >
                    {t("tokens.issuances.approve")}
                  </Button>
                ) : (
                  t("tokens.issuances.awaitsAnother")
                )}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </section>
  );
}
