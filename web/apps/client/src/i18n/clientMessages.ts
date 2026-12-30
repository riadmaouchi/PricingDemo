import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const clientMessageTree = {
  client: {
    brand: { fr: "MINT", en: "MINT" },
    parentOrders: {
      title: { fr: "Exécuter dans le temps", en: "Work over time" },
      explain: {
        fr: "Le desk exécute la quantité par morceaux jusqu'à l'échéance, sans dépasser votre limite.",
        en: "The desk works the quantity in parts until the deadline, never beyond your limit.",
      },
      side: { fr: "Sens", en: "Side" },
      buy: { fr: "Acheter", en: "Buy" },
      sell: { fr: "Vendre", en: "Sell" },
      quantity: { fr: "Quantité", en: "Quantity" },
      duration: { fr: "Durée (minutes)", en: "Duration (minutes)" },
      limit: { fr: "Prix limite (facultatif)", en: "Limit price (optional)" },
      start: { fr: "Lancer l'ordre", en: "Start the order" },
      started: { fr: "Ordre lancé sur {{minutes}} min", en: "Order started over {{minutes}} min" },
      invalid: {
        fr: "Indiquez une quantité, une durée de 1 à 10 080 minutes et un prix limite valide",
        en: "Give a quantity, a duration of 1 to 10,080 minutes and a valid limit price",
      },
      refused: { fr: "Ordre refusé : {{reason}}", en: "Order refused: {{reason}}" },
      failed: { fr: "L'ordre n'a pas pu être lancé", en: "The order could not be started" },
      listTitle: { fr: "Vos ordres dans le temps", en: "Your orders over time" },
      order: {
        fr: "{{side}} {{quantity}} {{underlying}} {{expiry}} {{strike}} {{right}}",
        en: "{{side}} {{quantity}} {{underlying}} {{expiry}} {{strike}} {{right}}",
      },
      done: { fr: "{{done}} / {{quantity}} exécutés", en: "{{done}} / {{quantity}} done" },
      average: { fr: "prix moyen {{price}}", en: "average price {{price}}" },
      stop: { fr: "Arrêter", en: "Stop" },
      stopFinal: { fr: "Ce qui est exécuté reste acquis.", en: "What is done stays done." },
      confirmStop: { fr: "Confirmer l'arrêt", en: "Confirm the stop" },
      keepWorking: { fr: "Laisser l'ordre", en: "Keep the order" },
      stopFailed: { fr: "L'arrêt n'a pas pu être envoyé", en: "The stop could not be sent" },
      state: {
        Working: { fr: "En cours", en: "Working" },
        Paused: { fr: "Suspendu par le desk", en: "Paused by the desk" },
        Done: { fr: "Terminé", en: "Done" },
        Stopped: { fr: "Arrêté", en: "Stopped" },
        Expired: { fr: "Échu", en: "Expired" },
        Refused: { fr: "Refusé", en: "Refused" },
      },
    },
    inWords: {
      label: { fr: "Demander un prix en toutes lettres", en: "Ask for a price in words" },
      placeholder: { fr: "achat 10 BTC déc 70k calls", en: "buy 10 BTC Dec 70k calls" },
      read: { fr: "Lire", en: "Read" },
      openTicket: { fr: "Ouvrir le ticket", en: "Open the ticket" },
      understood: { fr: "Compris : {{request}}", en: "Understood: {{request}}" },
      buy: { fr: "achat de {{contracts}}", en: "buy {{contracts}}" },
      sell: { fr: "vente de {{contracts}}", en: "sell {{contracts}}" },
      either: { fr: "{{contracts}} contrats, achat ou vente", en: "{{contracts}} contracts, buy or sell" },
      missing: { fr: "Il manque : {{fields}}.", en: "Missing: {{fields}}." },
      fields: {
        underlying: { fr: "le sous-jacent", en: "the underlying" },
        expiry: { fr: "l'échéance", en: "the expiry" },
        strike: { fr: "le strike", en: "the strike" },
        right: { fr: "call ou put", en: "call or put" },
      },
      unread: { fr: "Mots non compris : {{words}}.", en: "Words not understood: {{words}}." },
      strategy: {
        fr: "Les stratégies se construisent dans le ticket : il s'ouvre sur la première jambe.",
        en: "Strategies are built in the ticket: it opens on the first leg.",
      },
      noUnderlying: { fr: "Aucune option listée sur {{underlying}}.", en: "No option is listed on {{underlying}}." },
      noExpiry: {
        fr: "Aucune échéance de {{underlying}} ne correspond à ce mois.",
        en: "No expiry of {{underlying}} matches that month.",
      },
      noStrike: {
        fr: "Le strike {{strike}} n'est pas listé ; les plus proches : {{nearest}}.",
        en: "Strike {{strike}} is not listed; the nearest: {{nearest}}.",
      },
      waiting: { fr: "Recherche de l'option…", en: "Finding the option…" },
    },
    ticket: {
      title: { fr: "Votre ticket", en: "Your ticket" },
      empty: { fr: "Choisissez un prix", en: "Choose a price" },
      emptyHint: {
        fr: "Touchez un prix de la chaîne : le ticket dit ce que vous payez, ce que vous pouvez gagner et ce que vous risquez avant de demander un prix ferme.",
        en: "Tap a price of the chain: the ticket tells what you pay, what you may gain and what you risk before you request a firm price.",
      },
    },
    chain: {
      hideTicket: { fr: "Réduire le ticket", en: "Collapse the ticket" },
      showTicket: { fr: "Ouvrir le ticket", en: "Open the ticket" },
      title: { fr: "Options {{underlying}}", en: "{{underlying}} options" },
      waiting: { fr: "Chargement de la chaîne…", en: "Loading the chain…" },
      unreliable: { fr: "Marché indisponible : prix en pause", en: "Market unavailable: prices paused" },
      everyStrike: { fr: "Tous les strikes", en: "Every strike" },
      aroundTheMoney: { fr: "Autour de la monnaie", en: "Around the money" },
      callBidPrice: { fr: "Call · vendre à", en: "Call · sell at" },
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
      callAskPrice: { fr: "Call · acheter à", en: "Call · buy at" },
      strike: { fr: "Strike", en: "Strike" },
      putBidPrice: { fr: "Put · vendre à", en: "Put · sell at" },
      putAskPrice: { fr: "Put · acheter à", en: "Put · buy at" },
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
      requestPrice: {
        fr: "{{price}} · Demander un prix : {{right}} {{strike}}",
        en: "{{price}} · Request a price: {{right}} {{strike}}",
      },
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
      execution: {
        title: { fr: "Qualité de vos exécutions", en: "Quality of your executions" },
        hint: {
          fr: "Chaque trade comparé au milieu de l'écran des plateformes au moment où son prix a été fait.",
          en: "Each trade against the mid of the venues' screen when its price was made.",
        },
        window_one: { fr: "{{count}} dernier jour", en: "Last {{count}} day" },
        window_other: { fr: "{{count}} derniers jours", en: "Last {{count}} days" },
        trades_one: { fr: "{{count}} trade", en: "{{count}} trade" },
        trades_other: { fr: "{{count}} trades", en: "{{count}} trades" },
        saved: { fr: "{{amount}} gagnés face au milieu", en: "{{amount}} saved against the mid" },
        paid: { fr: "{{amount}} payés au-delà du milieu", en: "{{amount}} paid beyond the mid" },
        atOrBetter: { fr: "{{share}} au milieu ou mieux", en: "{{share}} at the mid or better" },
      },
      timeline: { fr: "Vos demandes de prix", en: "Your requests for a price" },
      detail: {
        asked: { fr: "Demandé le", en: "Asked on" },
        ended: { fr: "Terminé le", en: "Ended on" },
        amount: { fr: "Montant", en: "Amount" },
      },
      askAgain: { fr: "Redemander un prix", en: "Ask for a price again" },
      story: {
        traded: { fr: "{{side}} au prix de {{price}}", en: "{{side}} at {{price}}" },
        declined: { fr: "le desk n'a pas coté : {{reason}}", en: "the desk did not quote: {{reason}}" },
        noReason: { fr: "sans raison donnée", en: "no reason given" },
        cancelled: { fr: "vous avez annulé la demande", en: "you cancelled the request" },
        expired: {
          fr: "la demande a expiré sans être traitée",
          en: "the request expired without a trade",
        },
        settled: { fr: "la demande est close", en: "the request is closed" },
      },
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
    market: {
      title: { fr: "Marché de {{underlying}}", en: "{{underlying}} market" },
      spot: { fr: "Sous-jacent", en: "Underlying" },
      forward: { fr: "Forward à l'échéance", en: "Forward at expiry" },
      atTheMoneyVolatility: { fr: "Volatilité implicite à la monnaie", en: "At-the-money implied volatility" },
      change: { fr: "{{amount}} ({{ratio}}) sur 24 h", en: "{{amount}} ({{ratio}}) over 24 h" },
      terms: { fr: "Volatilité à la monnaie par échéance", en: "At-the-money volatility by expiry" },
      termDays_one: { fr: "{{count}} j", en: "{{count}} d" },
      termDays_other: { fr: "{{count}} j", en: "{{count}} d" },
      sparkline: {
        fr: "Sous-jacent sur 24 heures, de {{lowest}} à {{highest}}",
        en: "Underlying over 24 hours, from {{lowest}} to {{highest}}",
      },
      daysToExpiry: { fr: "Échéance", en: "Expiry" },
      days_one: { fr: "dans {{count}} jour", en: "in {{count}} day" },
      days_other: { fr: "dans {{count}} jours", en: "in {{count}} days" },
    },
    navigation: { fr: "Navigation", en: "Navigation" },
    workspaces: {
      trade: { fr: "Trader", en: "Trade" },
      portfolio: { fr: "Portefeuille", en: "Portfolio" },
    },
    guide: {
      title: { fr: "Premiers pas", en: "First steps" },
      progress: { fr: "Étape {{step}} sur {{steps}}", en: "Step {{step}} of {{steps}}" },
      next: { fr: "Suivant", en: "Next" },
      done: { fr: "J'ai compris", en: "Got it" },
      skip: { fr: "Passer le guide", en: "Skip the guide" },
      steps: {
        expiry: {
          title: { fr: "Choisissez une échéance", en: "Choose an expiry" },
          text: {
            fr: "Les échéances sont au-dessus de la chaîne, avec les jours qui restent : la plus proche s'ouvre d'elle-même.",
            en: "Expiries sit above the chain with the days left: the nearest one opens by itself.",
          },
        },
        price: {
          title: { fr: "Touchez un prix", en: "Tap a price" },
          text: {
            fr: "Chaque ligne est un strike, les calls à gauche et les puts à droite ; toucher un prix demande un prix exécutable au desk.",
            en: "Each row is a strike, calls on the left and puts on the right; tapping a price asks the desk for an executable price.",
          },
        },
        ticket: {
          title: { fr: "Lisez le ticket", en: "Read the ticket" },
          text: {
            fr: "Le ticket dit ce que vous payez, ce que vous pouvez perdre au plus et où vous gagnez ; rien n'est traité sans votre geste.",
            en: "The ticket says what you pay, the most you can lose and where you profit; nothing trades without your action.",
          },
        },
      },
    },
    notifications: {
      title: { fr: "Notifications", en: "Notifications" },
      open: { fr: "Notifications", en: "Notifications" },
      openWithUnread_one: { fr: "Notifications · {{count}} non lue", en: "Notifications · {{count}} unread" },
      openWithUnread_other: { fr: "Notifications · {{count}} non lues", en: "Notifications · {{count}} unread" },
      empty: {
        fr: "Rien pour l'instant : vos demandes de prix apparaîtront ici.",
        en: "Nothing yet: your requests for a price will show here.",
      },
      markAllRead: { fr: "Tout marquer comme lu", en: "Mark all as read" },
      browserOn: { fr: "Recevoir les notifications du navigateur", en: "Get browser notifications" },
      browserOff: { fr: "Arrêter les notifications du navigateur", en: "Stop browser notifications" },
      browserBlocked: {
        fr: "Le navigateur bloque les notifications de ce site.",
        en: "The browser blocks notifications from this site.",
      },
      rejectedBecause: {
        fr: "{{option}} : refusée par le desk, {{reason}}",
        en: "{{option}}: declined by the desk, {{reason}}",
      },
      priceReached: {
        above: { fr: "{{underlying}} est monté à {{level}}", en: "{{underlying}} has risen to {{level}}" },
        below: { fr: "{{underlying}} est descendu à {{level}}", en: "{{underlying}} has fallen to {{level}}" },
      },
      kinds: {
        sent: { fr: "{{option}} : demande envoyée", en: "{{option}}: request sent" },
        priced: { fr: "{{option}} : votre prix est arrivé", en: "{{option}}: your price has arrived" },
        pulled: { fr: "{{option}} : prix retiré par le desk", en: "{{option}}: price pulled by the desk" },
        resumed: { fr: "{{option}} : prix de retour", en: "{{option}}: price back" },
        traded: { fr: "{{option}} : trade confirmé", en: "{{option}}: trade confirmed" },
        rejected: { fr: "{{option}} : refusée par le desk", en: "{{option}}: declined by the desk" },
        expired: { fr: "{{option}} : demande expirée", en: "{{option}}: request expired" },
        cancelled: { fr: "{{option}} : demande annulée", en: "{{option}}: request cancelled" },
      },
    },
    glossary: {
      title: { fr: "Glossaire", en: "Glossary" },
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
    markets: {
      title: { fr: "Marchés", en: "Markets" },
      open: { fr: "Trader {{underlying}}", en: "Trade {{underlying}}" },
      noChange: { fr: "24 h : —", en: "24 h: —" },
    },
    account: {
      open: { fr: "Compte de {{name}}", en: "Account of {{name}}" },
    },
    sections: {
      markets: { fr: "Marchés", en: "Markets" },
      trade: { fr: "Trader", en: "Trade" },
      portfolio: { fr: "Portefeuille", en: "Portfolio" },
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
