import "@testing-library/jest-dom/vitest";
import { startDeskTranslations } from "@pricing/desk-kit/i18n/deskLanguage";
import { quoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { beforeEach, vi } from "vitest";
import { clientMessages } from "./apps/client/src/i18n/clientMessages";
import { tradeConfirmationMessages } from "./apps/client/src/i18n/tradeConfirmationMessages";
import { cockpitMessages } from "./apps/cockpit/src/i18n/cockpitMessages";
import { cockpitViewMessages } from "./apps/cockpit/src/i18n/cockpitViewMessages";

startDeskTranslations("fr", {
  fr: {
    ...cockpitMessages.fr,
    ...cockpitViewMessages.fr,
    ...quoteMessages.fr,
    ...clientMessages.fr,
    ...tradeConfirmationMessages.fr,
  },
  en: {
    ...cockpitMessages.en,
    ...cockpitViewMessages.en,
    ...quoteMessages.en,
    ...clientMessages.en,
    ...tradeConfirmationMessages.en,
  },
});
export const deskTestInstant = Date.UTC(2026, 11, 3, 10, 0, 0);

beforeEach(() => {
  startDeskTranslations("fr", {
    fr: {
      ...cockpitMessages.fr,
      ...cockpitViewMessages.fr,
      ...quoteMessages.fr,
      ...clientMessages.fr,
      ...tradeConfirmationMessages.fr,
    },
    en: {
      ...cockpitMessages.en,
      ...cockpitViewMessages.en,
      ...quoteMessages.en,
      ...clientMessages.en,
      ...tradeConfirmationMessages.en,
    },
  });
  vi.useFakeTimers({ toFake: ["Date"], now: deskTestInstant });
});

class ResizeObserverForTests {
  observe() {}
  unobserve() {}
  disconnect() {}
}

if (typeof window !== "undefined") {
  window.ResizeObserver ??= ResizeObserverForTests;
  Element.prototype.scrollIntoView ??= () => {};
  Element.prototype.hasPointerCapture ??= () => false;
  Element.prototype.releasePointerCapture ??= () => {};
  window.matchMedia ??= (query: string) =>
    ({
      matches: false,
      media: query,
      onchange: null,
      addEventListener: () => {},
      removeEventListener: () => {},
      addListener: () => {},
      removeListener: () => {},
      dispatchEvent: () => false,
    }) as MediaQueryList;
}

function canvasThatDrawsNothing(): CanvasRenderingContext2D {
  const measuredText = { width: 0 } as TextMetrics;
  return new Proxy({} as CanvasRenderingContext2D, {
    get: (target, property) => {
      if (property === "measureText") {
        return () => measuredText;
      }
      if (property in target) {
        return target[property as keyof CanvasRenderingContext2D];
      }
      return () => {};
    },
    set: (target, property, value) => {
      (target as unknown as Record<PropertyKey, unknown>)[property] = value;
      return true;
    },
  });
}

class PathThatDrawsNothing {
  moveTo() {}
  lineTo() {}
  rect() {}
  arc() {}
  closePath() {}
  bezierCurveTo() {}
  quadraticCurveTo() {}
  addPath() {}
}

if (typeof HTMLCanvasElement !== "undefined") {
  globalThis.Path2D ??= PathThatDrawsNothing as unknown as typeof Path2D;
  HTMLCanvasElement.prototype.getContext = function getContextForTests() {
    return canvasThatDrawsNothing();
  } as unknown as typeof HTMLCanvasElement.prototype.getContext;
}
