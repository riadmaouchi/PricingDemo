import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addSimulatorMessages } from "../i18n/simulatorMessages";
import { mostSimulatedOptions, type SimulatedOption, simulatedFrom, useSimulatedOptions } from "./simulatedOptions";

addSimulatorMessages();

export function SimulateButton({ option }: Readonly<{ option: QuotedOptionRequest }>) {
  const { t } = useTranslation();
  const [simulated, changeSimulated] = useSimulatedOptions();
  const tried = simulatedFrom(option);
  const isPartOfIt = (kept: SimulatedOption) => tried.some((leg) => leg.optionId === kept.optionId);
  const isSimulated = tried.every((leg) => simulated.some((kept) => kept.optionId === leg.optionId));
  return (
    <div className="client-ticket-simulate">
      <Button
        type="button"
        size="sm"
        variant="outline"
        aria-pressed={isSimulated}
        disabled={!isSimulated && simulated.length + tried.length > mostSimulatedOptions}
        onClick={() =>
          changeSimulated((current) =>
            isSimulated
              ? current.filter((kept) => !isPartOfIt(kept))
              : [...current.filter((kept) => !isPartOfIt(kept)), ...tried],
          )
        }
      >
        {t("simulator.try")}
      </Button>
      <p>{t(isSimulated ? "simulator.tried" : "simulator.tryHint")}</p>
    </div>
  );
}
