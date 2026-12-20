import i18next from "i18next";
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
      callVolatility: { fr: "Call · vol. implicite", en: "Call · implied vol." },
      putVolatility: { fr: "Put · vol. implicite", en: "Put · implied vol." },
      requestPrice: { fr: "Demander un prix : {{right}} {{strike}}", en: "Request a price: {{right}} {{strike}}" },
    },
    sensitivities: {
      title: { fr: "Ce qui fait bouger sa valeur", en: "What moves its value" },
      spotRises: { fr: "Le sous-jacent monte de 1 % ({{move}})", en: "The underlying rises 1 % ({{move}})" },
      spotFalls: { fr: "Le sous-jacent baisse de 1 % ({{move}})", en: "The underlying falls 1 % ({{move}})" },
      volatilityRises: { fr: "La volatilité monte d'un point", en: "Volatility rises one point" },
      dayPasses: { fr: "Un jour passe, rien d'autre ne bouge", en: "A day passes, nothing else moves" },
      gains: { fr: "gain d'environ {{amount}}", en: "gains about {{amount}}" },
      loses: { fr: "perte d'environ {{amount}}", en: "loses about {{amount}}" },
    },
    activity: {
      portfolioHint: {
        fr: "Vos positions apparaissent ici dès qu'un prix demandé est traité, avec leur échéance.",
        en: "Your positions show here as soon as a price you asked for is traded, with their expiry.",
      },
      tradesHint: {
        fr: "Demandez un prix depuis une chaîne d'options : chaque demande apparaît ici avec son résultat.",
        en: "Ask for a price from an option chain: each request shows here with its outcome.",
      },
      tradeAnOption: { fr: "Trader une option", en: "Trade an option" },
    },
    navigation: { fr: "Navigation", en: "Navigation" },
    account: {
      open: { fr: "Compte de {{name}}", en: "Account of {{name}}" },
    },
    sections: {
      markets: { fr: "Marchés", en: "Markets" },
      trade: { fr: "Trader", en: "Trade" },
      workspaces: { fr: "Espaces", en: "Workspaces" },
      activity: { fr: "Activité", en: "Activity" },
    },
  },
} as const satisfies MessageTree;

export type ClientMessages = InOneLanguage<typeof clientMessageTree>;

export const clientMessages: { fr: ClientMessages; en: ClientMessages } = {
  fr: inOneLanguage(clientMessageTree, "fr"),
  en: inOneLanguage(clientMessageTree, "en"),
};

export function addClientMessages() {
  i18next.addResourceBundle("fr", "translation", clientMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", clientMessages.en, true, false);
}
