import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";

const cockpitMessageTree = {
  assistant: {
    title: { fr: "Assistant du desk", en: "Desk assistant" },
    log: { fr: "Conversation avec l'assistant", en: "Conversation with the assistant" },
    empty: {
      fr: "Demandez pourquoi un prix a bougé. L'assistant lit le desk et ne change rien.",
      en: "Ask why a price moved. The assistant reads the desk and changes nothing.",
    },
    question: { fr: "Votre question", en: "Your question" },
    placeholder: { fr: "Pourquoi le bid a-t-il bougé ?", en: "Why did the bid move?" },
    ask: { fr: "Demander", en: "Ask" },
    stop: { fr: "Arrêter", en: "Stop" },
    answering: { fr: "L'assistant répond…", en: "The assistant is answering…" },
    tokens: { fr: "{{spent}} / {{ceiling}} tokens aujourd'hui", en: "{{spent}} / {{ceiling}} tokens today" },
    read: { fr: "A lu : {{readings}}", en: "Read: {{readings}}" },
    readings: {
      describe_spot: { fr: "le spot", en: "the spot" },
      describe_venues: { fr: "les plateformes", en: "the venues" },
      describe_chain_inputs: { fr: "les entrées de la chaîne", en: "the inputs of the chain" },
      describe_requests: { fr: "les demandes", en: "the requests" },
      describe_request_pricing: { fr: "le prix d'une demande", en: "the pricing of a request" },
      describe_desk: { fr: "l'état du desk", en: "the state of the desk" },
    },
    endings: {
      CutShort: { fr: "La réponse a été coupée avant la fin.", en: "The answer was cut before its end." },
      DeclinedByTheModel: { fr: "Le modèle a refusé cette question.", en: "The model declined this question." },
      DailyTokensSpent: {
        fr: "Votre budget de tokens du jour est épuisé, il repart à zéro à minuit UTC.",
        en: "Your tokens of the day are spent, they start again at midnight UTC.",
      },
      TooManyReadings: {
        fr: "La question demandait trop de lectures. Posez-en une plus précise.",
        en: "The question took too many readings. Ask a narrower one.",
      },
      TooSlow: { fr: "La réponse a pris trop de temps.", en: "The answer took too long." },
      AlreadyAnswering: {
        fr: "Une autre réponse est en cours dans un autre onglet.",
        en: "Another answer is under way in another tab.",
      },
      ModelUnavailable: { fr: "Le modèle ne répond pas.", en: "The model does not answer." },
      Stopped: { fr: "Réponse arrêtée.", en: "Answer stopped." },
      Unreachable: { fr: "L'assistant est injoignable.", en: "The assistant cannot be reached." },
    },
  },
  parameters: {
    title: { fr: "Paramètres de pricing", en: "Pricing parameters" },
    open: { fr: "Voir les paramètres de pricing", en: "Show the pricing parameters" },
    notValuedYet: { fr: "Cette chaîne n'est pas encore valorisée.", en: "This chain is not valued yet." },
    atTheMoneyVolatility: { fr: "Volatilité à la monnaie", en: "At-the-money volatility" },
    volatility: { fr: "Volatilité", en: "Volatility" },
    riskFreeRate: { fr: "Taux sans risque", en: "Risk-free rate" },
    dividendYield: { fr: "Rendement du dividende", en: "Dividend yield" },
    discountFactor: { fr: "Facteur d'actualisation", en: "Discount factor" },
    desk: { fr: "Paramètres du desk v{{version}}", en: "Desk parameters v{{version}}" },
    forced: { fr: "Forcé", en: "Forced" },
    sources: {
      Smile_one: { fr: "smile du marché ({{count}} strike)", en: "market smile ({{count}} strike)" },
      Smile_other: { fr: "smile du marché ({{count}} strikes)", en: "market smile ({{count}} strikes)" },
      PutCallParity_one: { fr: "parité call-put ({{count}} paire)", en: "put-call parity ({{count}} pair)" },
      PutCallParity_other: { fr: "parité call-put ({{count}} paires)", en: "put-call parity ({{count}} pairs)" },
      Futures_one: { fr: "futures ({{count}} plateforme)", en: "futures ({{count}} venue)" },
      Futures_other: { fr: "futures ({{count}} plateformes)", en: "futures ({{count}} venues)" },
      Parameters: { fr: "paramètres du desk", en: "desk parameters" },
      ForcedByTheDesk: { fr: "forcé par le desk", en: "forced by the desk" },
    },
    origins: {
      Trader: { fr: "Modifié par {{author}} à {{time}}", en: "Changed by {{author}} at {{time}}" },
      Calibration: { fr: "Calibré sur le marché à {{time}}", en: "Calibrated on the market at {{time}}" },
    },
    change: { fr: "Modifier les paramètres", en: "Change the parameters" },
    fields: {
      volatility: { fr: "Volatilité (%)", en: "Volatility (%)" },
      riskFreeRate: { fr: "Taux (%)", en: "Rate (%)" },
      dividendYield: { fr: "Dividende (%)", en: "Dividend (%)" },
    },
    forceVolatility: { fr: "Forcer la volatilité (ignorer le smile)", en: "Force the volatility (ignore the smile)" },
    forceCarry: {
      fr: "Forcer le taux et le dividende (ignorer la parité)",
      en: "Force rate and dividend (ignore the parity)",
    },
    reason: {
      fr: "Motif (obligatoire au-delà de 5 pts de vol ou 1 pt de taux)",
      en: "Reason (required beyond 5 vol pts or 1 rate pt)",
    },
    refusals: {
      ReasonRequired: {
        fr: "Un changement de plus de 5 pts de vol ou 1 pt de taux demande un motif",
        en: "A change of more than 5 vol pts or 1 rate pt needs a reason",
      },
      ChangeTooLarge: {
        fr: "Un changement de plus de 25 pts de vol ou 10 pts de taux se fait par étapes",
        en: "A change of more than 25 vol pts or 10 rate pts is made in steps",
      },
      ReasonTooLong: { fr: "Motif de 200 caractères au plus", en: "Reason of at most 200 characters" },
    },
    problems: {
      volatility: { fr: "volatilité entre 0 et 500 %", en: "volatility between 0 and 500 %" },
      riskFreeRate: { fr: "taux entre −10 et 100 %", en: "rate between −10 and 100 %" },
      dividendYield: { fr: "dividende entre −10 et 100 %", en: "dividend between −10 and 100 %" },
    },
    apply: { fr: "Appliquer", en: "Apply" },
    changed: { fr: "Paramètres de {{underlying}} modifiés", en: "Parameters of {{underlying}} changed" },
    conflict: {
      fr: "Les paramètres ont changé entre-temps : relisez-les avant de modifier.",
      en: "The parameters changed in the meantime: read them again before changing them.",
    },
    forbidden: { fr: "Seul un trader peut modifier les paramètres.", en: "Only a trader can change the parameters." },
    failed: { fr: "La modification des paramètres a échoué.", en: "Changing the parameters failed." },
    history: { fr: "Historique", en: "History" },
    marks: {
      title: { fr: "Marks du desk", en: "Desk marks" },
      explanation: {
        fr: "Le fair du desk est le smile du marché décalé de ces marks ; les RFS se cotent autour de lui.",
        en: "The desk fair is the market smile shifted by these marks; requests for stream are quoted around it.",
      },
      change: { fr: "Modifier les marks du desk", en: "Change the desk marks" },
      atTheMoneyShift: { fr: "Vol ATM (pts)", en: "ATM vol (pts)" },
      skewShift: { fr: "Skew (pts / 10 %)", en: "Skew (pts / 10 %)" },
      backToMarket: { fr: "Revenir au marché", en: "Back to the market" },
      changed: { fr: "Marks du desk du {{expiry}} modifiés", en: "Desk marks of {{expiry}} changed" },
      history: { fr: "Historique des marks", en: "Marks history" },
      summary: { fr: "ATM {{atTheMoney}} pt · skew {{skew}} pt", en: "ATM {{atTheMoney}} pt · skew {{skew}} pt" },
      problems: {
        atTheMoneyShift: { fr: "vol ATM entre −30 et +30 pts", en: "ATM vol between −30 and +30 pts" },
        skewShift: { fr: "skew entre −20 et +20 pts", en: "skew between −20 and +20 pts" },
      },
      reason: { fr: "Motif (obligatoire au-delà de 2 pts)", en: "Reason (required beyond 2 pts)" },
      rejections: {
        ReasonRequired: {
          fr: "Un changement de plus de 2 pts demande un motif",
          en: "A change of more than 2 pts needs a reason",
        },
        ChangeTooLarge: {
          fr: "Un changement de plus de 10 pts se fait par étapes",
          en: "A change of more than 10 pts is made in steps",
        },
        ReasonTooLong: { fr: "Motif de 200 caractères au plus", en: "Reason of at most 200 characters" },
        OutOfRange: { fr: "Marks hors des bornes du desk", en: "Marks outside the desk bounds" },
      },
    },
  },
  palette: {
    title: { fr: "Palette de commandes", en: "Command palette" },
    hint: {
      fr: "Cmd+K ou Ctrl+K pour aller à une vue, une chaîne ou une action",
      en: "Cmd+K or Ctrl+K to go to a view, a chain or an action",
    },
    placeholder: { fr: "Aller à…", en: "Go to…" },
    nothing: { fr: "Aucune commande", en: "No command" },
    views: { fr: "Vues", en: "Views" },
    favourites: { fr: "Chaînes favorites", en: "Favourite chains" },
    expiries: { fr: "Échéances de {{underlying}}", en: "Expiries of {{underlying}}" },
    requests: { fr: "Demandes ouvertes", en: "Open requests" },
    underlyings: { fr: "Sous-jacents", en: "Underlyings" },
    actions: { fr: "Actions", en: "Actions" },
    showShortcuts: { fr: "Raccourcis clavier", en: "Keyboard shortcuts" },
    signOut: { fr: "Se déconnecter", en: "Sign out" },
    shortcuts: {
      title: { fr: "Raccourcis clavier", en: "Keyboard shortcuts" },
      hint: {
        fr: "G puis une lettre ouvre une vue ; les touches sont ignorées pendant une saisie.",
        en: "G then a letter opens a view; keys are ignored while typing.",
      },
      palette: { fr: "Palette de commandes", en: "Command palette" },
      sheet: { fr: "Cette fiche", en: "This sheet" },
      paletteKeys: { fr: "Cmd K ou Ctrl K", en: "Cmd K or Ctrl K" },
      nextRequest: { fr: "Demande suivante", en: "Next request" },
      previousRequest: { fr: "Demande précédente", en: "Previous request" },
      pullOrResume: { fr: "Retirer ou reprendre le prix", en: "Pull or resume the price" },
      price: { fr: "Saisir un prix", en: "Type a price" },
      reject: { fr: "Refuser avec un motif", en: "Reject with a reason" },
      skew: { fr: "Décaler le prix d'un tick", en: "Skew the price by a tick" },
    },
  },
} as const satisfies MessageTree;

export type CockpitMessages = InOneLanguage<typeof cockpitMessageTree>;

export const cockpitMessages: { fr: CockpitMessages; en: CockpitMessages } = {
  fr: inOneLanguage(cockpitMessageTree, "fr"),
  en: inOneLanguage(cockpitMessageTree, "en"),
};
