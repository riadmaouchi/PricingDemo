import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const tradeConfirmationMessageTree = {
  tradeConfirmation: {
    download: { fr: "Télécharger la confirmation", en: "Download the confirmation" },
    title: { fr: "Confirmation de trade MINT", en: "MINT trade confirmation" },
    trade: { fr: "Trade", en: "Trade" },
    request: { fr: "Demande de prix", en: "Price request" },
    tradedAt: { fr: "Traité le", en: "Traded at" },
    strategy: { fr: "Stratégie", en: "Strategy" },
    side: { fr: "Votre sens", en: "Your side" },
    quantity: { fr: "Quantité", en: "Quantity" },
    leg: { fr: "Jambe {{position}}", en: "Leg {{position}}" },
    price: { fr: "Prix unitaire", en: "Unit price" },
    premiumPaid: { fr: "Prime que vous payez", en: "Premium you pay" },
    premiumReceived: { fr: "Prime que vous recevez", en: "Premium you receive" },
    optionsOnly: {
      fr: "Cette confirmation porte sur les options. Une couverture en delta échangée avec elles n'y figure pas.",
      en: "This confirmation covers the options. A delta hedge exchanged with them is not part of it.",
    },
    origin: {
      fr: "Établie à partir de l'historique de vos demandes. Elle ne remplace pas un avis d'opéré réglementaire.",
      en: "Drawn from the history of your requests. It does not replace a regulatory contract note.",
    },
  },
} as const satisfies MessageTree;

type TradeConfirmationMessages = InOneLanguage<typeof tradeConfirmationMessageTree>;

export const tradeConfirmationMessages: { fr: TradeConfirmationMessages; en: TradeConfirmationMessages } = {
  fr: inOneLanguage(tradeConfirmationMessageTree, "fr"),
  en: inOneLanguage(tradeConfirmationMessageTree, "en"),
};

export function addTradeConfirmationMessages() {
  i18next.addResourceBundle("fr", "translation", tradeConfirmationMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", tradeConfirmationMessages.en, true, false);
}
