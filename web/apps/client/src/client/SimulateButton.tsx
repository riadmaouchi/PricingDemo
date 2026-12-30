import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addSimulatorMessages } from "../i18n/simulatorMessages";
import { mostSimulatedOptions, simulatedFrom, useSimulatedOptions } from "./simulatedOptions";

addSimulatorMessages();

export function SimulateButton({ option }: Readonly<{ option: QuotedOptionRequest }>) {
  const { t } = useTranslation();
  const [simulated, changeSimulated] = useSimulatedOptions();
  const isSimulated = simulated.some((kept) => kept.optionId === option.optionId);
  return (
    <div className="client-ticket-simulate">
      <Button
        type="button"
        size="sm"
        variant="outline"
        aria-pressed={isSimulated}
        disabled={!isSimulated && simulated.length >= mostSimulatedOptions}
        onClick={() =>
          changeSimulated((current) =>
            isSimulated
              ? current.filter((kept) => kept.optionId !== option.optionId)
              : [...current, simulatedFrom(option)],
          )
        }
      >
        {t("simulator.try")}
      </Button>
      <p>{t(isSimulated ? "simulator.tried" : "simulator.tryHint")}</p>
    </div>
  );
}
