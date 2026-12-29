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
      <InterruptionBoundary>
        <QueryClientProvider client={deskQueryClient()}>{application}</QueryClientProvider>
      </InterruptionBoundary>
    </StrictMode>,
  );
  void loadWebVitalListeners()
    .then((listeners) => reportWebVitals(sendToGateway, listeners))
    .catch(() => {});
}
