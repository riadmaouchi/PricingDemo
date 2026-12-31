import { QueryClientProvider } from "@tanstack/react-query";
import { type ReactNode, StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { startDeskTranslations } from "../i18n/deskLanguage";
import { deskQueryClient } from "../session/sessionExpiry";
import { InterruptionBoundary } from "./DeskInterrupted";
import { noticeMissingDeskFiles } from "./missingDeskFiles";
import { requireMarkupFreeHtml } from "./trustedTypes";
import { loadWebVitalListeners, reportWebVitals, sendToGateway } from "./webVitals";
import "../styles.css";

const withBrowserFailures = (use: (failures: typeof import("./browserFailures").browserFailures) => void) =>
  void import("./browserFailures").then(({ browserFailures }) => use(browserFailures)).catch(() => {});

const tellInterruption = (error: unknown) => withBrowserFailures((failures) => failures.tellInterruption(error));

export function startDesk(application: ReactNode, pageMessages?: Parameters<typeof startDeskTranslations>[1]) {
  requireMarkupFreeHtml();
  noticeMissingDeskFiles();
  startDeskTranslations(undefined, pageMessages);
  const rootElement = document.getElementById("root");
  if (!rootElement) {
    return;
  }
  createRoot(rootElement).render(
    <StrictMode>
      <InterruptionBoundary onInterruption={tellInterruption}>
        <QueryClientProvider client={deskQueryClient()}>{application}</QueryClientProvider>
      </InterruptionBoundary>
    </StrictMode>,
  );
  withBrowserFailures((failures) => failures.watchScripts());
  void loadWebVitalListeners()
    .then((listeners) => reportWebVitals(sendToGateway, listeners))
    .catch(() => {});
}
