import { antiForgeryHeaders } from "../gateway/gatewayRequests";
import { isMissingDeskFile } from "./missingDeskFiles";

const browserFailuresPath = "/bff/browser-failures";
export const maximumFailuresToldPerPage = 10;

type FailureKind = "file" | "screen" | "script";
export type BrowserFailure = { kind: FailureKind; error: string; place: string | null };

const placeInADeskScript = /\/assets\/([\w.-]+\.js:\d+:\d+)/;
const errorName = /^[A-Za-z]{1,60}$/;

export function browserFailureOf(kind: FailureKind, error: unknown): BrowserFailure {
  const { name, stack } = error instanceof Error ? error : { name: "Unknown", stack: undefined };
  return {
    kind,
    error: errorName.test(name) ? name : "Unknown",
    place: placeInADeskScript.exec(stack ?? "")?.[1] ?? null,
  };
}

export function sendFailureToGateway(failure: BrowserFailure): void {
  void fetch(browserFailuresPath, {
    method: "POST",
    keepalive: true,
    credentials: "same-origin",
    headers: { ...antiForgeryHeaders, "Content-Type": "application/json" },
    body: JSON.stringify(failure),
  }).catch(() => {});
}

export function createFailureTeller(send: (failure: BrowserFailure) => void) {
  const told = new Set<string>();
  const tell = (failure: BrowserFailure) => {
    const described = JSON.stringify(failure);
    if (told.size < maximumFailuresToldPerPage && !told.has(described)) {
      told.add(described);
      send(failure);
    }
  };
  const tellOfAScript = (error: unknown) => {
    const failure = browserFailureOf("script", error);
    if (failure.place !== null) {
      tell(failure);
    }
  };
  return {
    tellInterruption: (error: unknown) => tell(browserFailureOf(isMissingDeskFile(error) ? "file" : "screen", error)),
    watchScripts: () => {
      const onError = (event: ErrorEvent) => tellOfAScript(event.error);
      const onRejection = (event: PromiseRejectionEvent) => tellOfAScript(event.reason);
      window.addEventListener("error", onError);
      window.addEventListener("unhandledrejection", onRejection);
      return () => {
        window.removeEventListener("error", onError);
        window.removeEventListener("unhandledrejection", onRejection);
      };
    },
  };
}

export const browserFailures = createFailureTeller(sendFailureToGateway);
