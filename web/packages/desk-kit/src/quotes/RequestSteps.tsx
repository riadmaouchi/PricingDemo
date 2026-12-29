import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import type { QuoteStreamMessage } from "./quoteStreams";
import { lifecycleOf } from "./requestLifecycle";

export function RequestSteps({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <ol className="request-lifecycle" aria-label={t("quotes.lifecycle.label")}>
      {lifecycleOf(stream).map((step) => (
        <li
          key={step.name}
          className={`request-lifecycle-step request-lifecycle-step--${step.state}`}
          {...(step.state === "current" ? { "aria-current": "step" as const } : {})}
        >
          <span>{t(`quotes.lifecycle.${step.name}`)}</span>
          {step.at !== null && <time className="font-mono">{formatters.time.format(step.at)}</time>}
        </li>
      ))}
    </ol>
  );
}
