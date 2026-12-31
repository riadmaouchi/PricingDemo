import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const glossaryMessageTree = {
  client: {
    glossary: {
      terms: {
        call: {
          name: { fr: "Call", en: "Call" },
          meaning: {
            fr: "Le droit d'acheter le sous-jacent au strike à l'échéance : il gagne quand le prix monte.",
            en: "The right to buy the underlying at the strike on expiry: it gains when the price rises.",
          },
        },
        put: {
          name: { fr: "Put", en: "Put" },
          meaning: {
            fr: "Le droit de vendre le sous-jacent au strike à l'échéance : il gagne quand le prix baisse.",
            en: "The right to sell the underlying at the strike on expiry: it gains when the price falls.",
          },
        },
        strike: {
          name: { fr: "Strike", en: "Strike" },
          meaning: { fr: "Le prix auquel l'option s'exerce.", en: "The price at which the option is exercised." },
        },
        expiry: {
          name: { fr: "Échéance", en: "Expiry" },
          meaning: {
            fr: "Le jour où l'option prend fin, à 8 h UTC pour les cryptomonnaies, réglée sur le prix de livraison de Deribit.",
            en: "The day the option ends, at 08:00 UTC for crypto, settled on the Deribit delivery price.",
          },
        },
        premium: {
          name: { fr: "Prime", en: "Premium" },
          meaning: {
            fr: "Le prix de l'option : payé par l'acheteur, c'est le plus qu'il puisse perdre.",
            en: "The price of the option: paid by the buyer, it is the most the buyer can lose.",
          },
        },
        forward: {
          name: { fr: "Forward", en: "Forward" },
          meaning: {
            fr: "Le prix du sous-jacent attendu à l'échéance, lu sur le marché ; il sépare les options dans et hors de la monnaie.",
            en: "The underlying price expected on expiry, read from the market; it separates options in and out of the money.",
          },
        },
        impliedVolatility: {
          name: { fr: "Volatilité implicite", en: "Implied volatility" },
          meaning: {
            fr: "L'agitation du sous-jacent que le prix de l'option suppose, en pourcentage par an : plus elle est haute, plus l'option coûte.",
            en: "How much the underlying moves according to the option price, in percent a year: the higher, the dearer the option.",
          },
        },
        delta: {
          name: { fr: "Delta", en: "Delta" },
          meaning: {
            fr: "Ce que l'option gagne ou perd quand le sous-jacent bouge d'un dollar ; aussi, à peu près, la chance de finir dans la monnaie.",
            en: "What the option gains or loses when the underlying moves by one dollar; also, roughly, the chance of ending in the money.",
          },
        },
        breakeven: {
          name: { fr: "Point mort", en: "Breakeven" },
          meaning: {
            fr: "Le prix du sous-jacent à l'échéance où la position ne gagne ni ne perd, prime comprise.",
            en: "The underlying price on expiry where the position neither gains nor loses, premium included.",
          },
        },
      },
    },
  },
} as const satisfies MessageTree;

type GlossaryMessages = InOneLanguage<typeof glossaryMessageTree>;

export const glossaryMessages: { fr: GlossaryMessages; en: GlossaryMessages } = {
  fr: inOneLanguage(glossaryMessageTree, "fr"),
  en: inOneLanguage(glossaryMessageTree, "en"),
};

export function addGlossaryMessages() {
  i18next.addResourceBundle("fr", "translation", glossaryMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", glossaryMessages.en, true, false);
}
