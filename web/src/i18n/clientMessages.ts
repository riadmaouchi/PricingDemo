import { type InOneLanguage, inOneLanguage, type MessageTree } from "./messages";

const clientMessageTree = {
  client: {
    brand: { fr: "Options", en: "Options" },
    chain: {
      title: { fr: "Options {{underlying}}", en: "{{underlying}} options" },
      waiting: { fr: "Chargement de la chaîne…", en: "Loading the chain…" },
      unreliable: { fr: "Marché indisponible : prix en pause", en: "Market unavailable: prices paused" },
      everyStrike: { fr: "Tous les strikes", en: "Every strike" },
      aroundTheMoney: { fr: "Autour de la monnaie", en: "Around the money" },
      callBid: { fr: "Call · achat", en: "Call · bid" },
      callAsk: { fr: "Call · vente", en: "Call · ask" },
      strike: { fr: "Strike", en: "Strike" },
      putBid: { fr: "Put · achat", en: "Put · bid" },
      putAsk: { fr: "Put · vente", en: "Put · ask" },
      requestPrice: { fr: "Demander un prix : {{right}} {{strike}}", en: "Request a price: {{right}} {{strike}}" },
    },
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
