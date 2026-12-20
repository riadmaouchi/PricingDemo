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
      callBidPrice: { fr: "Call · achat", en: "Call · bid" },
      callMarkPrice: { fr: "Call · mark", en: "Call · mark" },
      putMarkPrice: { fr: "Put · mark", en: "Put · mark" },
      deltaBand: { fr: "Delta", en: "Delta" },
      sides: { fr: "Côtés affichés", en: "Sides shown" },
      sideChoices: {
        both: { fr: "Calls et puts", en: "Calls and puts" },
        call: { fr: "Calls", en: "Calls" },
        put: { fr: "Puts", en: "Puts" },
      },
      moneyLine: { fr: "Forward {{forward}}", en: "Forward {{forward}}" },
      noPriceNow: { fr: "Pas de prix pour l'instant", en: "No price right now" },
      deltaBands: {
        all: { fr: "Tous les strikes", en: "Every strike" },
        liquid: { fr: "Δ 0,10 à 0,90", en: "Δ 0.10 to 0.90" },
        core: { fr: "Δ 0,25 à 0,75", en: "Δ 0.25 to 0.75" },
      },
      callAskPrice: { fr: "Call · vente", en: "Call · ask" },
      strike: { fr: "Strike", en: "Strike" },
      putBidPrice: { fr: "Put · achat", en: "Put · bid" },
      putAskPrice: { fr: "Put · vente", en: "Put · ask" },
      callTheoreticalValue: { fr: "Call · indicatif", en: "Call · indicative" },
      putTheoreticalValue: { fr: "Put · indicatif", en: "Put · indicative" },
      callModelVolatility: { fr: "Call · vol. du desk", en: "Call · desk vol." },
      putModelVolatility: { fr: "Put · vol. du desk", en: "Put · desk vol." },
      indicativeHint: {
        fr: "Prix indicatifs du desk : demandez un prix pour en obtenir un exécutable.",
        en: "Indicative prices from the desk: request a price to get an executable one.",
      },
      callVolatility: { fr: "Call · vol. implicite", en: "Call · implied vol." },
      putVolatility: { fr: "Put · vol. implicite", en: "Put · implied vol." },
      greeks: { fr: "Grecques", en: "Greeks" },
      callDelta: { fr: "Call · delta", en: "Call · delta" },
      callTheta: { fr: "Call · theta / jour", en: "Call · theta / day" },
      putDelta: { fr: "Put · delta", en: "Put · delta" },
      putTheta: { fr: "Put · theta / jour", en: "Put · theta / day" },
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
    portfolio: {
      nearExpiryTitle: { fr: "Échéances proches", en: "Expiries close" },
      nearExpiry_one: {
        fr: "Votre position {{chain}} expire dans {{hours}} h, à 8 h UTC : clôturez-la ou elle sera réglée au prix de livraison.",
        en: "Your {{chain}} position expires in {{hours}} h, at 08:00 UTC: close it or it is settled at the delivery price.",
      },
      nearExpiry_other: {
        fr: "Vos {{count}} positions {{chain}} expirent dans {{hours}} h, à 8 h UTC : clôturez-les ou elles seront réglées au prix de livraison.",
        en: "Your {{count}} {{chain}} positions expire in {{hours}} h, at 08:00 UTC: close them or they are settled at the delivery price.",
      },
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
    market: {
      title: { fr: "Marché de {{underlying}}", en: "{{underlying}} market" },
      spot: { fr: "Sous-jacent", en: "Underlying" },
      forward: { fr: "Forward à l'échéance", en: "Forward at expiry" },
      atTheMoneyVolatility: { fr: "Volatilité implicite à la monnaie", en: "At-the-money implied volatility" },
      change: { fr: "{{amount}} ({{ratio}}) sur 24 h", en: "{{amount}} ({{ratio}}) over 24 h" },
      sparkline: {
        fr: "Sous-jacent sur 24 heures, de {{lowest}} à {{highest}}",
        en: "Underlying over 24 hours, from {{lowest}} to {{highest}}",
      },
      daysToExpiry: { fr: "Échéance", en: "Expiry" },
      days_one: { fr: "dans {{count}} jour", en: "in {{count}} day" },
      days_other: { fr: "dans {{count}} jours", en: "in {{count}} days" },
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
