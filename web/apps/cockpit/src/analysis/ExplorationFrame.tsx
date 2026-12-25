import {
  type Exploration,
  type ExplorationAnswer,
  type ExplorationRequest,
  explorationOriginOf,
} from "@pricing/desk-kit/exploration/explorationFrame";
import { CloudOffIcon } from "lucide-react";
import { useEffect, useRef, useState, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import "./ExplorationFrame.css";

addCockpitViewMessages();

const longestOpeningInMilliseconds = 30_000;

type FrameState = "opening" | "ready" | "shown" | "failed";

function followTheTheme(onChange: () => void) {
  const observer = new MutationObserver(onChange);
  observer.observe(document.documentElement, { attributeFilter: ["data-theme"] });
  return () => observer.disconnect();
}

const isDarkNow = () => document.documentElement.dataset.theme !== "day";

export function ExplorationFrame({
  exploration,
  openingTimeInMilliseconds = longestOpeningInMilliseconds,
}: Readonly<{ exploration: Exploration; openingTimeInMilliseconds?: number }>) {
  const { t, i18n } = useTranslation();
  const frame = useRef<HTMLIFrameElement>(null);
  const [state, setState] = useState<FrameState>("opening");
  const isDark = useSyncExternalStore(followTheTheme, isDarkNow);
  const language: ExplorationRequest["language"] = i18n.language === "en" ? "en" : "fr";
  const address = explorationOriginOf(window.location);
  const isListening = state === "ready" || state === "shown";

  useEffect(() => {
    const read = (event: MessageEvent<ExplorationAnswer>) => {
      if (event.origin === address && event.source === frame.current?.contentWindow) {
        setState(event.data.kind);
      }
    };
    window.addEventListener("message", read);
    return () => window.removeEventListener("message", read);
  }, [address]);

  useEffect(() => {
    if (state !== "opening") {
      return;
    }
    const tooLong = setTimeout(() => setState("failed"), openingTimeInMilliseconds);
    return () => clearTimeout(tooLong);
  }, [state, openingTimeInMilliseconds]);

  useEffect(() => {
    if (isListening) {
      const request: ExplorationRequest = { kind: "explore", exploration, isDark, language };
      frame.current?.contentWindow?.postMessage(request, address);
    }
  }, [isListening, exploration, isDark, language, address]);

  if (state === "failed") {
    return (
      <EmptyState
        tone="error"
        icon={<CloudOffIcon size={18} />}
        title={t("requestAnalysis.explorationUnavailable")}
        hint={t("requestAnalysis.explorationUnavailableHint", { address })}
      />
    );
  }
  return (
    <div className="exploration-frame" data-state={state}>
      {state === "opening" && <LoadingState label={t("requestAnalysis.exploring")} />}
      <iframe
        ref={frame}
        src={`${address}/`}
        title={t("requestAnalysis.exploration")}
        sandbox="allow-scripts allow-same-origin"
        referrerPolicy="no-referrer"
      />
    </div>
  );
}
