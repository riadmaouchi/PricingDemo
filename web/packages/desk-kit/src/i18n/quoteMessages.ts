import i18next from "i18next";
import { type InOneLanguage, inOneLanguage, type MessageTree } from "./messages";

const quoteMessageTree = {
  quotes: {
    rolling: {
      buy: {
        fr: "Pour rouler, achetez {{contracts}} calendriers : la position est vendue sur cette échéance et rachetée au {{expiry}}.",
        en: "To roll, buy {{contracts}} calendars: the position is sold on this expiry and bought back on {{expiry}}.",
      },
      sell: {
        fr: "Pour rouler, vendez {{contracts}} calendriers : la position est rachetée sur cette échéance et revendue au {{expiry}}.",
        en: "To roll, sell {{contracts}} calendars: the position is bought back on this expiry and sold again on {{expiry}}.",
      },
      noLaterExpiry: {
        fr: "Aucune échéance plus lointaine ne cote cette option : la position ne peut pas être roulée.",
        en: "No later expiry lists this option: the position cannot be rolled.",
      },
    },
    notificationTitle: { fr: "Votre demande de prix", en: "Your request for a price" },
    enableAlerts: { fr: "Me prévenir hors de l'onglet", en: "Alert me outside the tab" },
    asked: {
      buy: {
        fr: "Vous avez demandé à acheter {{contracts}} contrats : touchez l'ask une fois le prix affiché.",
        en: "You asked to buy {{contracts}} contracts: hit the ask once the price streams.",
      },
      sell: {
        fr: "Vous avez demandé à vendre {{contracts}} contrats : touchez le bid une fois le prix affiché.",
        en: "You asked to sell {{contracts}} contracts: hit the bid once the price streams.",
      },
    },
    closing: {
      sell: {
        fr: "Pour clôturer, vendez {{contracts}} contrats au prix demandé.",
        en: "To close, sell {{contracts}} contracts at the price you ask for.",
      },
      buy: {
        fr: "Pour clôturer, rachetez {{contracts}} contrats au prix demandé.",
        en: "To close, buy back {{contracts}} contracts at the price you ask for.",
      },
    },
    ahead: {
      date: { fr: "Date", en: "Date" },
      today: { fr: "aujourd'hui", en: "today" },
      inDays_one: { fr: "dans {{count}} jour", en: "in {{count}} day" },
      inDays_other: { fr: "dans {{count}} jours", en: "in {{count}} days" },
      volatility: { fr: "Volatilité", en: "Volatility" },
      points: { fr: "{{points}} pts", en: "{{points}} pts" },
      atTheSpot: { fr: "Si le prix ne bouge pas :", en: "If the price does not move:" },
      atExpiry: { fr: "À l'échéance", en: "At expiry" },
      atTheDate: { fr: "À la date choisie", en: "On the date chosen" },
      chance: { fr: "Chances de gain", en: "Chance of profit" },
      chanceHint: {
        fr: "Chances de finir en gain à l'échéance d'après les prix actuels des options. Ce n'est pas une prévision.",
        en: "Chances of ending with a profit at expiry read from the current prices of the options. It is not a forecast.",
      },
    },
    payoff: {
      title: { fr: "Gain à l'échéance", en: "Payoff at expiry" },
      chart: {
        fr: "Gain ou perte selon le prix du sous-jacent à l'échéance",
        en: "Profit or loss by the underlying price at expiry",
      },
      atThePrice: { fr: "À l'achat au prix de {{price}}", en: "Bought at {{price}}" },
      sides: { fr: "Gain selon votre sens", en: "Payoff by your side" },
      ifIBuy: { fr: "Si j'achète", en: "If I buy" },
      ifISell: { fr: "Si je vends", en: "If I sell" },
      withoutWhatYouHold: {
        fr: "Sans compter les options que vous détenez déjà.",
        en: "Without counting the options you already hold.",
      },
      soldAtThePrice: { fr: "À la vente au prix de {{price}}", en: "Sold at {{price}}" },
      estimated: {
        fr: "Estimation, vers {{price}} : le prix ferme vient avec votre demande",
        en: "Estimate, around {{price}}: the firm price comes with your request",
      },
      beforeThePrice: { fr: "Forme du gain, avant le prix", en: "Shape of the payoff, before the price" },
      maxGain: { fr: "Gain max", en: "Max gain" },
      maxLoss: { fr: "Perte max", en: "Max loss" },
      breakevens: { fr: "Points morts", en: "Breakevens" },
      unlimited: { fr: "Illimité", en: "Unlimited" },
      sentence: {
        firm: {
          pays: { fr: "Vous payez {{amount}}", en: "You pay {{amount}}" },
          receives: { fr: "Vous recevez {{amount}}", en: "You receive {{amount}}" },
        },
        estimated: {
          pays: { fr: "Environ {{amount}} à payer", en: "About {{amount}} to pay" },
          receives: { fr: "Environ {{amount}} à recevoir", en: "About {{amount}} to receive" },
        },
        mostLoss: { fr: "vous perdez au plus {{amount}}", en: "the most you can lose is {{amount}}" },
        unlimitedLoss: { fr: "la perte n'a pas de limite", en: "the loss has no limit" },
        profit: {
          above: {
            fr: "vous gagnez si le sous-jacent finit au-dessus de {{level}}",
            en: "you profit if the underlying ends above {{level}}",
          },
          below: {
            fr: "vous gagnez si le sous-jacent finit en dessous de {{level}}",
            en: "you profit if the underlying ends below {{level}}",
          },
          between: {
            fr: "vous gagnez si le sous-jacent finit entre {{low}} et {{high}}",
            en: "you profit if the underlying ends between {{low}} and {{high}}",
          },
          outside: {
            fr: "vous gagnez si le sous-jacent finit sous {{low}} ou au-dessus de {{high}}",
            en: "you profit if the underlying ends below {{low}} or above {{high}}",
          },
          always: {
            fr: "vous gagnez quel que soit le prix à l'échéance",
            en: "you profit whatever the price at expiry",
          },
          never: {
            fr: "aucun prix à l'échéance ne vous fait gagner",
            en: "no price at expiry makes you a profit",
          },
        },
      },
      calendar: {
        fr: "Le gain d'un calendrier dépend de la volatilité à l'échéance la plus lointaine : pas de courbe à l'échéance.",
        en: "A calendar's payoff depends on volatility at the later expiry: no payoff at expiry is drawn.",
      },
    },
    title: { fr: "Demande de prix", en: "Request for stream" },
    hint: {
      fr: "Cliquez sur RFS dans la grille, ou sur « Demander un prix » dans le détail de l'option.",
      en: "Click RFS in the grid, or “Request a price” in the option detail.",
    },
    ready: { fr: "Prêt", en: "Ready" },
    buyLabel: { fr: "Acheter", en: "Buy" },
    holdToTrade: {
      fr: "Maintenez le bouton pour traiter ; au clavier, Entrée suffit.",
      en: "Hold the button to trade; on the keyboard, Enter is enough.",
    },
    sellLabel: { fr: "Vendre", en: "Sell" },
    sizeCovered: { fr: "Taille couverte par l'écran", en: "Size covered by the screen" },
    ticket: { fr: "Ticket de prix {{option}}", en: "Price ticket {{option}}" },
    dock: { fr: "Tickets de prix", en: "Price tickets" },
    rfs: { fr: "RFS", en: "RFS" },
    requestFor: {
      fr: "Demander un prix sur le {{right}} {{strike}}",
      en: "Request a price on the {{right}} {{strike}}",
    },
    requestInGrid: {
      fr: "Demander un prix sur le {{right}} {{strike}} · RFS",
      en: "Request a price on the {{right}} {{strike}} · RFS",
    },
    requestLabel: { fr: "Demander un prix", en: "Request a price" },
    close: { fr: "Fermer le ticket", en: "Close the ticket" },
    presets: { fr: "Quantités rapides", en: "Quick quantities" },
    strategyPicker: { fr: "Stratégie", en: "Strategy" },
    strategy: {
      Option: { fr: "Option", en: "Option" },
      CallSpread: { fr: "Call spread", en: "Call spread" },
      PutSpread: { fr: "Put spread", en: "Put spread" },
      Straddle: { fr: "Straddle", en: "Straddle" },
      Strangle: { fr: "Strangle", en: "Strangle" },
      Butterfly: { fr: "Butterfly", en: "Butterfly" },
      Calendar: { fr: "Calendar", en: "Calendar" },
    },
    screen: { fr: "Écran {{bid}} / {{ask}}", en: "Screen {{bid}} / {{ask}}" },
    sizeAdjustment: {
      fr: "Taille au-delà de l'écran : +{{bid}} t bid, +{{ask}} t ask",
      en: "Size beyond the screen: +{{bid}} t bid, +{{ask}} t ask",
    },
    quantity: { fr: "Quantité", en: "Quantity" },
    request: { fr: "Demander un prix", en: "Request a price" },
    invalidQuantity: { fr: "Quantité positive attendue", en: "A positive quantity is expected" },
    waiting: { fr: "En attente du prix…", en: "Waiting for the price…" },
    buy: { fr: "Acheter {{price}}", en: "Buy {{price}}" },
    sell: { fr: "Vendre {{price}}", en: "Sell {{price}}" },
    noPrice: { fr: "Pas de prix", en: "No price" },
    validFor: { fr: "Valable {{seconds}} s", en: "Valid {{seconds}} s" },
    countdown: { fr: "Temps restant pour traiter ce prix", en: "Time left to trade this price" },
    notices: {
      priced: { fr: "Votre prix est arrivé", en: "Your price has arrived" },
      traded: { fr: "Trade confirmé", en: "Trade confirmed" },
      expired: { fr: "Votre demande a expiré", en: "Your request has expired" },
      cancelled: { fr: "Demande annulée", en: "Request cancelled" },
      rejected: { fr: "Le desk a refusé votre demande", en: "The desk declined your request" },
    },
    lifecycle: {
      label: { fr: "Étapes de la demande", en: "Steps of the request" },
      requested: { fr: "Demandée", en: "Requested" },
      priced: { fr: "Cotée", en: "Priced" },
      traded: { fr: "Traitée", en: "Traded" },
      expired: { fr: "Expirée", en: "Expired" },
      cancelled: { fr: "Annulée", en: "Cancelled" },
      rejected: { fr: "Refusée par le desk", en: "Declined by the desk" },
    },
    receipt: {
      title: { fr: "Trade confirmé", en: "Trade confirmed" },
      premium: { fr: "Prime totale", en: "Total premium" },
      executedAt: { fr: "Exécuté à", en: "Executed at" },
      reference: { fr: "Référence", en: "Reference" },
      againstSeen: { fr: "Face au prix cliqué", en: "Against the price clicked" },
      atSeenPrice: { fr: "Exécuté au prix cliqué", en: "Filled at the price clicked" },
      improvedBy: { fr: "Amélioré de {{amount}} par contrat", en: "Improved by {{amount}} per contract" },
      worseBy: { fr: "Moins bon de {{amount}} par contrat", en: "Worse by {{amount}} per contract" },
      againstScreenMid: { fr: "Face au milieu de l'écran", en: "Against the screen mid" },
      atScreenMid: { fr: "Au milieu de l'écran", en: "At the screen mid" },
      aboveScreenMid: { fr: "{{amount}} au-dessus par contrat", en: "{{amount}} above per contract" },
      belowScreenMid: { fr: "{{amount}} en dessous par contrat", en: "{{amount}} below per contract" },
      activity: { fr: "Retrouvez-le dans Activité.", en: "Find it in Activity." },
    },
    version: { fr: "Cotation n° {{version}}", en: "Quote #{{version}}" },
    cancel: { fr: "Annuler la demande", en: "Cancel the request" },
    newRequest: { fr: "Nouvelle demande", en: "New request" },
    traded: { fr: "{{side}} de {{quantity}} à {{price}}", en: "{{side}} of {{quantity}} at {{price}}" },
    deltaHedge: {
      choice: { fr: "Couvrir le delta avec le sous-jacent", en: "Hedge the delta with the underlying" },
      hint: {
        fr: "Le desk vous vend ou vous achète le sous-jacent qui annule le delta du package, au spot de l'instant du trade.",
        en: "The desk sells or buys you the underlying that cancels the delta of the package, at the spot of the trade.",
      },
      pending: {
        fr: "Delta couvert : la jambe sur le sous-jacent est fixée au moment du trade.",
        en: "Delta hedged: the leg on the underlying is set when you trade.",
      },
      traded: {
        fr: "Couverture : {{side}} {{units}} {{underlying}} à {{price}}.",
        en: "Hedge: {{side}} {{units}} {{underlying}} at {{price}}.",
      },
      sides: {
        Buy: { fr: "achat de", en: "bought" },
        Sell: { fr: "vente de", en: "sold" },
      },
    },
    partial: {
      offer: {
        fr: "Le desk peut traiter {{quantity}} des {{requested}} demandés, au prix affiché.",
        en: "The desk can trade {{quantity}} of the {{requested}} requested, at the price shown.",
      },
      buy: { fr: "Acheter {{quantity}}", en: "Buy {{quantity}}" },
      sell: { fr: "Vendre {{quantity}}", en: "Sell {{quantity}}" },
    },
    passReasons: {
      sizeTooLarge: { fr: "Taille trop importante", en: "Size too large" },
      marketTooFast: { fr: "Marché trop agité", en: "Market moving too fast" },
      noAppetite: { fr: "Pas d'appétit sur ce strike", en: "No appetite at this strike" },
    },
    rejectedBecause: { fr: "Refusé par le desk : {{reason}}", en: "Rejected by the desk: {{reason}}" },
    failed: { fr: "Demande refusée : {{reason}}", en: "Request refused: {{reason}}" },
    side: {
      Buy: { fr: "Achat", en: "Buy" },
      Sell: { fr: "Vente", en: "Sell" },
    },
    status: {
      Streaming: { fr: "En cotation", en: "Streaming" },
      Pulled: { fr: "Retiré par le desk", en: "Pulled by the desk" },
      Accepted: { fr: "Exécuté", en: "Traded" },
      Cancelled: { fr: "Annulé", en: "Cancelled" },
      Expired: { fr: "Expiré", en: "Expired" },
      Rejected: { fr: "Refusé par le desk", en: "Rejected by the desk" },
    },
    rejection: {
      NotStreaming: { fr: "Le prix n'est plus coté", en: "The price is no longer quoted" },
      QuantityNotOffered: {
        fr: "Cette quantité n'est pas proposée par la demande",
        en: "This quantity is not offered by the request",
      },
      NoPriceOnThatSide: { fr: "Pas de prix de ce côté", en: "No price on that side" },
      StaleQuote: { fr: "Le prix a changé, réessayez", en: "The price moved, try again" },
      QuoteExpired: { fr: "Le prix a expiré, réessayez", en: "The price expired, try again" },
      MarketDataStale: {
        fr: "Le marché n'est plus à jour, le prix est retiré",
        en: "The market data is no longer current, the price is withdrawn",
      },
      DeskHalted: { fr: "Le desk a coupé tous les prix", en: "The desk pulled every price" },
      PremiumTooLarge: { fr: "Prime au-delà de la limite du desk", en: "Premium above the desk limit" },
      TradeNotRecorded: {
        fr: "Le trade n'a pas pu être enregistré, rien n'a été traité",
        en: "The trade could not be recorded, nothing was traded",
      },
      TradeUnconfirmed: {
        fr: "Le trade n'est pas encore confirmé : suivez la demande avant de recommencer",
        en: "The trade is not confirmed yet: follow the request before trying again",
      },
      QuantityTooLarge: { fr: "Nombre de contrats au-delà de la limite du desk", en: "Contracts above the desk limit" },
      NotionalTooLarge: {
        fr: "Notionnel du sous-jacent au-delà de la limite du desk",
        en: "Underlying notional above the desk limit",
      },
      VegaTooLarge: { fr: "Vega au-delà de la limite du desk", en: "Vega above the desk limit" },
      NetDeltaTooLarge: {
        fr: "Le desk ne prend plus de delta sur ce sous-jacent",
        en: "The desk takes no more delta on this underlying",
      },
      NetVegaTooLarge: { fr: "Le desk ne prend plus de vega", en: "The desk takes no more vega" },
      ExpiryVegaTooLarge: {
        fr: "Le desk ne prend plus de vega sur cette échéance",
        en: "The desk takes no more vega on this expiry",
      },
      StressLossTooLarge: {
        fr: "Le desk atteint la perte maximale de ses scénarios de crise",
        en: "The desk reached the largest loss of its stress scenarios",
      },
    },
    refused: {
      DeskHalted: {
        fr: "Le desk a coupé tous les prix, réessayez plus tard",
        en: "The desk pulled every price, try again later",
      },
      QuantityTooLarge: { fr: "Quantité au-delà de la limite du desk", en: "Quantity above the desk limit" },
      TooManyOpenStreams: { fr: "Trop de demandes ouvertes, fermez-en une", en: "Too many open requests, close one" },
      PremiumTooLarge: { fr: "Prime au-delà de la limite du desk", en: "Premium above the desk limit" },
    },
  },
} as const satisfies MessageTree;

export type QuoteMessages = InOneLanguage<typeof quoteMessageTree>;

export const quoteMessages: { fr: QuoteMessages; en: QuoteMessages } = {
  fr: inOneLanguage(quoteMessageTree, "fr"),
  en: inOneLanguage(quoteMessageTree, "en"),
};

export function addQuoteMessages() {
  i18next.addResourceBundle("fr", "translation", quoteMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", quoteMessages.en, true, false);
}
