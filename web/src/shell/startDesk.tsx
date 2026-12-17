import { QueryClientProvider } from "@tanstack/react-query";
import { type ReactNode, StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { startDeskTranslations } from "../i18n/deskLanguage";
import { deskQueryClient } from "../session/sessionExpiry";
import { requireMarkupFreeHtml } from "./trustedTypes";
import { reportWebVitals } from "./webVitals";
import "../styles.css";

export function startDesk(application: ReactNode) {
  requireMarkupFreeHtml();
  startDeskTranslations();
  const rootElement = document.getElementById("root");
  if (!rootElement) {
    return;
  }
  createRoot(rootElement).render(
    <StrictMode>
      <QueryClientProvider client={deskQueryClient()}>{application}</QueryClientProvider>
    </StrictMode>,
  );
  reportWebVitals();
}
