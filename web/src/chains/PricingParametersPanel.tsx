import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useEffect, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { GatewayRequestError } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { canMakePrices, useSignedInTrader } from "../session/useSignedInTrader";
import {
  changeDeskMarks,
  changeOf,
  changePricingParameters,
  type DeskMarksDraft,
  type DeskMarksProblem,
  type DraftProblem,
  deskMarksChangeOf,
  deskMarksDraftOf,
  deskMarksQueryKey,
  deskMarksRejectionOf,
  draftOf,
  inputSourceOf,
  type PricingInputs,
  type PricingParametersDraft,
  type PricingParametersRevision,
  parametersRefusalOf,
  pricingParametersQueryKey,
  type UnderlyingPricingParameters,
  useDeskMarks,
  usePricingInputs,
  usePricingParameters,
  usePricingParametersRevisions,
} from "./pricingParameters";

type PricingParametersPanelProps = {
  underlyingSymbol: string;
  expiryDate: string;
};

function parameterFailureOf(error: GatewayRequestError) {
  const refusal = parametersRefusalOf(error.refusal);
  if (refusal) {
    return `parameters.refusals.${refusal}` as const;
  }
  if (error.status === 409) {
    return "parameters.conflict";
  }
  return error.status === 403 ? "parameters.forbidden" : "parameters.failed";
}

export function PricingParametersPanel({ underlyingSymbol, expiryDate }: Readonly<PricingParametersPanelProps>) {
  const { t } = useTranslation();
  const canChange = canMakePrices(useSignedInTrader().data);
  const inputs = usePricingInputs(underlyingSymbol, expiryDate);
  const parameters = usePricingParameters(underlyingSymbol);
  const revisions = usePricingParametersRevisions(underlyingSymbol, parameters.data?.version);
  return (
    <section className="pricing-parameters" aria-label={t("parameters.title")}>
      <h3 className="panel-title">
        {t("parameters.title")} · {underlyingSymbol}
      </h3>
      <UsedByTheEngine inputs={inputs.data ?? null} />
      {parameters.data && <CurrentParameters parameters={parameters.data} />}
      {parameters.data && canChange && (
        <ChangeParametersForm underlyingSymbol={underlyingSymbol} parameters={parameters.data} />
      )}
      {canChange && <DeskMarksSection underlyingSymbol={underlyingSymbol} expiryDate={expiryDate} />}
      {revisions.data && revisions.data.length > 0 && <RevisionHistory revisions={revisions.data} />}
    </section>
  );
}

function UsedByTheEngine({ inputs }: Readonly<{ inputs: PricingInputs | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (!inputs) {
    return <p className="pricing-parameters-empty">{t("parameters.notValuedYet")}</p>;
  }
  const volatilitySource = inputSourceOf(inputs.VolatilitySource);
  const carrySource = inputSourceOf(inputs.CarrySource);
  return (
    <dl className="pricing-parameters-used" data-testid="pricing-inputs">
      <dt>{t("parameters.atTheMoneyVolatility")}</dt>
      <dd>
        {formatters.volatility.format(inputs.AtTheMoneyVolatility)}
        <span
          className={`pricing-parameters-source pricing-parameters-source--${volatilitySource}`}
          data-testid="volatility-source"
        >
          {t(`parameters.sources.${volatilitySource}`, { count: inputs.SmileStrikes })}
        </span>
      </dd>
      <dt>{t("parameters.riskFreeRate")}</dt>
      <dd>
        {formatters.rate.format(inputs.RiskFreeRate)}
        <span
          className={`pricing-parameters-source pricing-parameters-source--${carrySource}`}
          data-testid="carry-source"
        >
          {t(`parameters.sources.${carrySource}`, {
            count: carrySource === "Futures" ? inputs.FuturesVenues : inputs.PairedStrikes,
          })}
        </span>
      </dd>
      <dt>{t("parameters.dividendYield")}</dt>
      <dd>{formatters.rate.format(inputs.DividendYield)}</dd>
      <dt>{t("parameters.discountFactor")}</dt>
      <dd>{formatters.greek.format(inputs.DiscountFactor)}</dd>
      <dt>{t("board.forward")}</dt>
      <dd>{formatters.price.format(inputs.Forward)}</dd>
    </dl>
  );
}

function CurrentParameters({ parameters }: Readonly<{ parameters: UnderlyingPricingParameters }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <div className="pricing-parameters-current" data-testid="pricing-parameters-current">
      <h4 className="provider-section-title">{t("parameters.desk", { version: parameters.version })}</h4>
      <dl className="pricing-parameters-used">
        <dt>{t("parameters.volatility")}</dt>
        <dd>
          {formatters.volatility.format(parameters.volatility)}
          {parameters.forcesVolatility && <span className="badge badge--alert">{t("parameters.forced")}</span>}
        </dd>
        <dt>{t("parameters.riskFreeRate")}</dt>
        <dd>
          {formatters.rate.format(parameters.riskFreeRate)}
          {parameters.forcesCarry && <span className="badge badge--alert">{t("parameters.forced")}</span>}
        </dd>
        <dt>{t("parameters.dividendYield")}</dt>
        <dd>{formatters.rate.format(parameters.dividendYield)}</dd>
      </dl>
      <p className="pricing-parameters-author">
        {t(`parameters.origins.${parameters.origin}`, {
          author: parameters.changedBy,
          time: formatters.time.format(new Date(parameters.updatedAt)),
        })}
      </p>
    </div>
  );
}

function ChangeParametersForm({
  underlyingSymbol,
  parameters,
}: Readonly<{
  underlyingSymbol: string;
  parameters: UnderlyingPricingParameters;
}>) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<PricingParametersDraft>(() => draftOf(parameters));
  const [problems, setProblems] = useState<DraftProblem[]>([]);
  const formId = useId();
  useEffect(() => setDraft(draftOf(parameters)), [parameters]);
  const change = useMutation({
    mutationFn: (expectedVersion: number) => {
      const outcome = changeOf(draft, expectedVersion);
      setProblems(outcome.problems);
      return outcome.change
        ? changePricingParameters(underlyingSymbol, outcome.change)
        : Promise.reject(new Error("invalid"));
    },
    onSuccess: () => {
      toast.success(t("parameters.changed", { underlying: underlyingSymbol }));
      void queryClient.invalidateQueries({ queryKey: pricingParametersQueryKey(underlyingSymbol) });
    },
    onError: (error) => {
      if (error instanceof GatewayRequestError) {
        toast.error(t(parameterFailureOf(error)));
        void queryClient.invalidateQueries({ queryKey: pricingParametersQueryKey(underlyingSymbol) });
      }
    },
  });
  const field = (key: "volatilityPercent" | "riskFreeRatePercent" | "dividendYieldPercent", problem: DraftProblem) => (
    <label className="pricing-parameters-field" htmlFor={`${formId}-${problem}`}>
      <span>{t(`parameters.fields.${problem}`)}</span>
      <Input
        id={`${formId}-${problem}`}
        inputMode="decimal"
        value={draft[key]}
        aria-invalid={problems.includes(problem)}
        onChange={(event) => setDraft({ ...draft, [key]: event.target.value })}
      />
    </label>
  );
  return (
    <form
      className="pricing-parameters-form"
      aria-label={t("parameters.change")}
      onSubmit={(event) => {
        event.preventDefault();
        change.mutate(parameters.version);
      }}
    >
      {field("volatilityPercent", "volatility")}
      {field("riskFreeRatePercent", "riskFreeRate")}
      {field("dividendYieldPercent", "dividendYield")}
      <label className="chain-columns-choice">
        <input
          type="checkbox"
          checked={draft.forcesVolatility}
          onChange={() => setDraft({ ...draft, forcesVolatility: !draft.forcesVolatility })}
        />
        {t("parameters.forceVolatility")}
      </label>
      <label className="chain-columns-choice">
        <input
          type="checkbox"
          checked={draft.forcesCarry}
          onChange={() => setDraft({ ...draft, forcesCarry: !draft.forcesCarry })}
        />
        {t("parameters.forceCarry")}
      </label>
      <label className="pricing-parameters-field pricing-parameters-reason-field" htmlFor={`${formId}-reason`}>
        <span>{t("parameters.reason")}</span>
        <Input
          id={`${formId}-reason`}
          value={draft.reason}
          maxLength={200}
          onChange={(event) => setDraft({ ...draft, reason: event.target.value })}
        />
      </label>
      {problems.length > 0 && (
        <p className="pricing-parameters-problem">
          {problems.map((problem) => t(`parameters.problems.${problem}`)).join(" · ")}
        </p>
      )}
      <Button type="submit" size="sm" disabled={change.isPending}>
        {t("parameters.apply")}
      </Button>
    </form>
  );
}

function DeskMarksSection({
  underlyingSymbol,
  expiryDate,
}: Readonly<{ underlyingSymbol: string; expiryDate: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const queryClient = useQueryClient();
  const marks = useDeskMarks(underlyingSymbol, expiryDate, true);
  const [draft, setDraft] = useState<DeskMarksDraft>({ atTheMoneyShift: "0", skewShift: "0", reason: "" });
  const [problems, setProblems] = useState<DeskMarksProblem[]>([]);
  const formId = useId();
  useEffect(() => {
    if (marks.data) {
      setDraft(deskMarksDraftOf(marks.data));
    }
  }, [marks.data]);
  const apply = useMutation({
    mutationFn: async (next: DeskMarksDraft) => {
      const outcome = deskMarksChangeOf(next);
      setProblems(outcome.problems);
      if (!("atTheMoneyShift" in outcome) || !marks.data) {
        return null;
      }
      return changeDeskMarks(
        underlyingSymbol,
        expiryDate,
        outcome.atTheMoneyShift,
        outcome.skewShift,
        marks.data.Version,
        outcome.reason,
      );
    },
    onSuccess: (change) => {
      if (!change) {
        return;
      }
      if (change.IsAccepted) {
        toast.success(t("parameters.marks.changed", { expiry: expiryDate }));
      } else {
        toast.error(rejectionMessageOf(change.Rejection));
      }
      queryClient.setQueryData(deskMarksQueryKey(underlyingSymbol, expiryDate), change.Marks);
    },
    onError: () => toast.error(t("parameters.failed")),
  });
  const rejectionMessageOf = (rejection: string | null) => {
    if (rejection === "VersionConflict") {
      return t("parameters.conflict");
    }
    const known = deskMarksRejectionOf(rejection);
    return known ? t(`parameters.marks.rejections.${known}`) : t("parameters.failed");
  };
  if (!marks.data) {
    return null;
  }
  const field = (key: "atTheMoneyShift" | "skewShift") => (
    <label className="pricing-parameters-field" htmlFor={`${formId}-${key}`}>
      <span>{t(`parameters.marks.${key}`)}</span>
      <Input
        id={`${formId}-${key}`}
        inputMode="decimal"
        value={draft[key]}
        aria-invalid={problems.includes(key)}
        onChange={(event) => setDraft({ ...draft, [key]: event.target.value })}
      />
    </label>
  );
  return (
    <section className="pricing-parameters-marks" aria-label={t("parameters.marks.title")}>
      <h4 className="provider-section-title">
        {t("parameters.marks.title")} · v{marks.data.Version}
      </h4>
      <p className="pricing-parameters-author">{t("parameters.marks.explanation")}</p>
      <form
        className="pricing-parameters-form"
        aria-label={t("parameters.marks.change")}
        onSubmit={(event) => {
          event.preventDefault();
          apply.mutate(draft);
        }}
      >
        {field("atTheMoneyShift")}
        {field("skewShift")}
        <label className="pricing-parameters-field pricing-parameters-reason-field" htmlFor={`${formId}-reason`}>
          <span>{t("parameters.marks.reason")}</span>
          <Input
            id={`${formId}-reason`}
            value={draft.reason}
            maxLength={200}
            onChange={(event) => setDraft({ ...draft, reason: event.target.value })}
          />
        </label>
        {problems.length > 0 && (
          <p className="pricing-parameters-problem">
            {problems.map((problem) => t(`parameters.marks.problems.${problem}`)).join(" · ")}
          </p>
        )}
        <Button type="submit" size="sm" disabled={apply.isPending}>
          {t("parameters.apply")}
        </Button>
        <Button
          type="button"
          size="sm"
          variant="ghost"
          disabled={apply.isPending}
          onClick={() => apply.mutate({ atTheMoneyShift: "0", skewShift: "0", reason: "" })}
        >
          {t("parameters.marks.backToMarket")}
        </Button>
      </form>
      {marks.data.Revisions.length > 0 && (
        <ol className="pricing-parameters-history" aria-label={t("parameters.marks.history")}>
          {marks.data.Revisions.map((revision) => (
            <li key={revision.Version}>
              <span>v{revision.Version}</span>{" "}
              <span>{formatters.time.format(new Date(revision.ChangedAtUnixMilliseconds))}</span>{" "}
              <span>{revision.ChangedBy}</span>{" "}
              <span>
                {t("parameters.marks.summary", {
                  atTheMoney: formatters.volatilityPoints.format(revision.AtTheMoneyShift),
                  skew: formatters.volatilityPoints.format(revision.SkewShift),
                })}
              </span>
              {revision.Reason && <span className="pricing-parameters-reason"> {revision.Reason}</span>}
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}

function RevisionHistory({ revisions }: Readonly<{ revisions: readonly PricingParametersRevision[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <div className="pricing-parameters-history">
      <h4 className="provider-section-title">{t("parameters.history")}</h4>
      <ol aria-label={t("parameters.history")}>
        {revisions.map((revision) => (
          <li key={revision.version}>
            <span>v{revision.version}</span> <span>{formatters.time.format(new Date(revision.changedAt))}</span>{" "}
            <span>{revision.changedBy}</span> <span>σ {formatters.volatility.format(revision.volatility)}</span>{" "}
            <span>r {formatters.rate.format(revision.riskFreeRate)}</span>{" "}
            <span>q {formatters.rate.format(revision.dividendYield)}</span>
            {revision.reason && <span className="pricing-parameters-reason"> {revision.reason}</span>}
            {(revision.forcesVolatility || revision.forcesCarry) && (
              <span className="badge badge--alert">{t("parameters.forced")}</span>
            )}
          </li>
        ))}
      </ol>
    </div>
  );
}
