import "@pricing/desk-kit/styles.css";
import { startDeskTranslations } from "@pricing/desk-kit/i18n/deskLanguage";
import { quoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { cleanup, configure } from "@testing-library/react";
import { cockpitMessages } from "../apps/cockpit/src/i18n/cockpitMessages";

startDeskTranslations("en", {
  fr: { ...cockpitMessages.fr, ...quoteMessages.fr },
  en: { ...cockpitMessages.en, ...quoteMessages.en },
});

configure({ asyncUtilTimeout: 10_000 });

afterEach(cleanup);
