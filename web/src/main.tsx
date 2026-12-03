import { QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App";
import { startDeskTranslations } from "./i18n/deskLanguage";
import { deskQueryClient } from "./session/sessionExpiry";
import { requireMarkupFreeHtml } from "./shell/trustedTypes";
import { reportWebVitals } from "./shell/webVitals";
import "./styles.css";

requireMarkupFreeHtml();
startDeskTranslations();

const queryClient = deskQueryClient();
const rootElement = document.getElementById("root");

if (rootElement) {
  createRoot(rootElement).render(
    <StrictMode>
      <QueryClientProvider client={queryClient}>
        <App />
      </QueryClientProvider>
    </StrictMode>,
  );
  reportWebVitals();
}
