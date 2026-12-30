import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const marketMessageTree = {
  marketFigures: {
    volatility: { fr: "Volatilité", en: "Volatility" },
    expectedMove: { fr: "Mouvement attendu", en: "Expected move" },
    within_one: { fr: "± {{move}} en {{count}} jour", en: "± {{move}} in {{count}} day" },
    within_other: { fr: "± {{move}} en {{count}} jours", en: "± {{move}} in {{count}} days" },
    expectedMoveHint: {
      fr: "Le mouvement attendu est l'écart que les prix des options jugent courant d'ici l'échéance la plus proche d'une semaine : environ deux chances sur trois d'y rester.",
      en: "The expected move is the swing the prices of the options find usual by the expiry nearest to a week: about two chances in three to stay within it.",
    },
  },
  priceAlerts: {
    title: { fr: "Mes alertes de prix", en: "My price alerts" },
    when: { fr: "Me prévenir quand", en: "Tell me when" },
    reaches: { fr: "atteint", en: "reaches" },
    add: { fr: "Créer l'alerte", en: "Create the alert" },
    above: { fr: "{{underlying}} monte à {{level}}", en: "{{underlying}} rises to {{level}}" },
    below: { fr: "{{underlying}} baisse à {{level}}", en: "{{underlying}} falls to {{level}}" },
    reachedAt: { fr: "Atteint le {{when}}", en: "Reached on {{when}}" },
    remove: { fr: "Supprimer : {{alert}}", en: "Remove: {{alert}}" },
    whileOpen: {
      fr: "Gardées dans ce navigateur et surveillées tant que ce site y est ouvert, dans n'importe quel onglet.",
      en: "Kept in this browser and watched while this site is open in it, in any tab.",
    },
    full: {
      fr: "{{count}} alertes au plus : supprimez-en une pour en créer une autre.",
      en: "At most {{count}} alerts: remove one to create another.",
    },
  },
} as const satisfies MessageTree;

type MarketMessages = InOneLanguage<typeof marketMessageTree>;

const marketMessages: { fr: MarketMessages; en: MarketMessages } = {
  fr: inOneLanguage(marketMessageTree, "fr"),
  en: inOneLanguage(marketMessageTree, "en"),
};

export function addMarketMessages() {
  i18next.addResourceBundle("fr", "translation", marketMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", marketMessages.en, true, false);
}
