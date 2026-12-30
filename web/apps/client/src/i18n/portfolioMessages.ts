import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const portfolioMessageTree = {
  client: {
    portfolio: {
      unavailableHint: {
        fr: "Vos trades ne peuvent pas être lus pour le moment ; la page réessaie toutes les 10 s.",
        en: "Your trades cannot be read for now; the page tries again every 10 s.",
      },
      nearExpiryTitle: { fr: "Échéances proches", en: "Expiries close" },
      positions: { fr: "Vos positions", en: "Your positions" },
      timeline: { fr: "Échéances de vos positions", en: "Expiries of your positions" },
      day: { fr: "Résultat du jour (estimé)", en: "Day (estimate)" },
      dayHint: {
        fr: "Estimé sur le mouvement du sous-jacent en 24 heures, au second ordre, et une journée de décroissance ; le mouvement de volatilité n'est pas compté.",
        en: "Estimated from the move of the underlying over 24 hours, second order, and a day of decay; the volatility move is not counted.",
      },
      timelinePositions_one: { fr: "{{count}} position", en: "{{count}} position" },
      timelinePositions_other: { fr: "{{count}} positions", en: "{{count}} positions" },
      nearExpiry_one: {
        fr: "Votre position {{chain}} expire dans {{hours}} h, à {{time}} UTC : clôturez-la ou elle sera réglée au prix de livraison.",
        en: "Your {{chain}} position expires in {{hours}} h, at {{time}} UTC: close it or it is settled at the delivery price.",
      },
      nearExpiry_other: {
        fr: "Vos {{count}} positions {{chain}} expirent dans {{hours}} h, à {{time}} UTC : clôturez-les ou elles seront réglées au prix de livraison.",
        en: "Your {{count}} {{chain}} positions expire in {{hours}} h, at {{time}} UTC: close them or they are settled at the delivery price.",
      },
      nextExpiry: { fr: "Prochaine échéance", en: "Next expiry" },
      value: { fr: "Valeur au marché", en: "Market value" },
      profitAndLoss: { fr: "Résultat", en: "Profit and loss" },
      delta: { fr: "Delta", en: "Delta" },
      dollarDelta: { fr: "Delta en dollars", en: "Dollar delta" },
      vega: { fr: "Vega par point", en: "Vega per point" },
      whatIf: {
        title: { fr: "Et si ?", en: "What if?" },
        spotMovePercent: { fr: "Spot (%)", en: "Spot (%)" },
        volatilityMovePoints: { fr: "Volatilité (points)", en: "Volatility (points)" },
        daysAhead: { fr: "Jours plus tard", en: "Days later" },
        outcome: { fr: "Votre portefeuille : {{amount}}", en: "Your portfolio: {{amount}}" },
        waiting: { fr: "En attente du marché de vos positions", en: "Waiting for the market of your positions" },
        outOfBounds: {
          fr: "Spot entre −50 et 50 %, volatilité entre −30 et 30 points, de 0 à 365 jours",
          en: "Spot between −50 and 50 %, volatility between −30 and 30 points, 0 to 365 days",
        },
        hint: {
          fr: "Estimation par les grecques actuelles (theta par jour pour le temps), chaque sous-jacent bougeant du même pourcentage ; rien n'est envoyé.",
          en: "Estimated from the current greeks (theta per day for time), every underlying moving by the same percentage; nothing is sent.",
        },
      },
      mark: { fr: "Mark", en: "Mark" },
      markValue: { fr: "Valeur", en: "Value" },
      theoretical: { fr: "théorique", en: "theoretical" },
      waiting: { fr: "en attente du marché", en: "waiting for the market" },
      profitHint: {
        fr: "Valeur des positions au milieu du marché, moins la prime nette payée sur tous vos trades.",
        en: "Value of the positions at the market mid, less the net premium paid over all your trades.",
      },
      close: { fr: "Clôturer", en: "Close" },
      roll: { fr: "Rouler", en: "Roll" },
      actions: { fr: "Actions", en: "Actions" },
      expiredHint: {
        fr: "Résultat indisponible tant qu'une position échue n'est pas réglée.",
        en: "Profit unavailable while an expired position is not settled.",
      },
    },
  },
} as const satisfies MessageTree;

type PortfolioMessages = InOneLanguage<typeof portfolioMessageTree>;

const portfolioMessages: { fr: PortfolioMessages; en: PortfolioMessages } = {
  fr: inOneLanguage(portfolioMessageTree, "fr"),
  en: inOneLanguage(portfolioMessageTree, "en"),
};

export function addPortfolioMessages() {
  i18next.addResourceBundle("fr", "translation", portfolioMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", portfolioMessages.en, true, false);
}
