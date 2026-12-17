import { type InOneLanguage, inOneLanguage, type MessageTree } from "./messages";

const clientMessageTree = {
  client: {
    brand: { fr: "Options", en: "Options" },
    navigation: { fr: "Navigation", en: "Navigation" },
    sections: {
      markets: { fr: "Marchés", en: "Markets" },
      trade: { fr: "Trader", en: "Trade" },
      activity: { fr: "Activité", en: "Activity" },
    },
  },
} as const satisfies MessageTree;

export type ClientMessages = InOneLanguage<typeof clientMessageTree>;

export const clientMessages: { fr: ClientMessages; en: ClientMessages } = {
  fr: inOneLanguage(clientMessageTree, "fr"),
  en: inOneLanguage(clientMessageTree, "en"),
};
