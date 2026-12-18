export type Translated = { readonly fr: string; readonly en: string };
export type MessageTree = { readonly [key: string]: Translated | MessageTree };
export type InOneLanguage<Tree> = {
  readonly [Key in keyof Tree]: Tree[Key] extends Translated ? string : InOneLanguage<Tree[Key]>;
};

const deskMessages = {
  brand: { fr: "Pricing Desk", en: "Pricing Desk" },
  signIn: {
    pitch: {
      fr: "Valeurs théoriques et grecques en temps réel, sur les chaînes d'options consolidées.",
      en: "Live theoretical values and greeks on consolidated option chains.",
    },
    action: { fr: "Se connecter", en: "Sign in" },
    loading: { fr: "Chargement…", en: "Loading…" },
  },
  topBar: {
    chainView: { fr: "Chaîne d'options", en: "Option chain" },
    referentialView: { fr: "Référentiel", en: "Referential" },
    quoteRequestsView: { fr: "Demandes de prix", en: "Requests for stream" },
    positionsView: { fr: "Positions", en: "Positions" },
    marketsView: { fr: "Marchés", en: "Markets" },
    tradesView: { fr: "Mes trades", en: "My trades" },
    parametersView: { fr: "Paramètres et marks", en: "Parameters and marks" },
    sheetsView: { fr: "Feuilles", en: "Sheets" },
    views: { fr: "Vue", en: "View" },
    signOut: { fr: "Déconnexion", en: "Sign out" },
    theme: { fr: "Thème", en: "Theme" },
    language: { fr: "Langue", en: "Language" },
  },
  themes: {
    terminal: { fr: "Terminal", en: "Terminal" },
    night: { fr: "Nuit", en: "Night" },
    day: { fr: "Jour", en: "Day" },
    system: { fr: "Système", en: "System" },
  },
  stream: {
    connecting: { fr: "Connexion", en: "Connecting" },
    streaming: { fr: "Temps réel", en: "Live" },
    reconnecting: { fr: "Reconnexion", en: "Reconnecting" },
    disconnected: { fr: "Hors ligne", en: "Offline" },
  },
  picker: {
    change: { fr: "Changer de sous-jacent", en: "Change underlying" },
    label: { fr: "Sous-jacent", en: "Underlying" },
    placeholder: { fr: "BTC, ETH, SOL…", en: "BTC, ETH, SOL…" },
    noMatch: {
      fr: "Aucun sous-jacent listé ne commence par « {{typed}} »",
      en: "No listed underlying starts with “{{typed}}”",
    },
  },
  expiries: {
    label: { fr: "Échéances", en: "Expiries" },
    group: { fr: "Échéance", en: "Expiry" },
    loading: { fr: "Chargement des échéances…", en: "Loading expiries…" },
    unavailable: {
      fr: "Référentiel indisponible, nouvel essai automatique.",
      en: "Referential unavailable, retrying automatically.",
    },
    none: { fr: "Aucune chaîne listée : synchronisez les chaînes.", en: "No listed chain: synchronize the chains." },
    daysLeft: { fr: "J-{{days}}", en: "D-{{days}}" },
    today: { fr: "Aujourd'hui", en: "Today" },
    expired: { fr: "Échue", en: "Expired" },
    expiredTitle: { fr: "Échues", en: "Expired" },
    expiredCount_one: { fr: "{{count}} échéance", en: "{{count}} expiry" },
    expiredCount_other: { fr: "{{count}} échéances", en: "{{count}} expiries" },
  },
  favourites: {
    title: { fr: "Favoris", en: "Favourites" },
    list: { fr: "Chaînes favorites", en: "Favourite chains" },
    hint: {
      fr: "Épinglez une chaîne avec l'étoile pour la retrouver ici.",
      en: "Pin a chain with the star to find it here.",
    },
    add: { fr: "Ajouter la chaîne aux favoris", en: "Add the chain to favourites" },
    remove: { fr: "Retirer la chaîne des favoris", en: "Remove the chain from favourites" },
    removeTab: { fr: "Retirer {{chain}} des favoris", en: "Remove {{chain}} from favourites" },
    shortcut: { fr: "{{chain}} — ⌘/Ctrl + {{position}}", en: "{{chain}} — ⌘/Ctrl + {{position}}" },
  },
  board: {
    connecting: { fr: "Connexion au moteur de pricing…", en: "Connecting to the pricing engine…" },
    pickExpiry: { fr: "Sélectionnez une échéance pour afficher la chaîne.", en: "Select an expiry to show the chain." },
    spot: { fr: "Spot composite", en: "Composite spot" },
    freshness: { fr: "Fraîcheur", en: "Freshness" },
    stale: { fr: "Obsolète · {{seconds}} s", en: "Stale · {{seconds}} s" },
    frozen: {
      fr: "Figé · aucune valorisation depuis {{seconds}} s",
      en: "Frozen · no valuation for {{seconds}} s",
    },
    fresh: { fr: "{{seconds}} s", en: "{{seconds}} s" },
    options: { fr: "Options", en: "Options" },
    modelVolatility: { fr: "Vol modèle", en: "Model vol" },
    forward: { fr: "Forward", en: "Forward" },
    forwardHelp: {
      fr: "Forward de l'échéance déduit de la parité call/put du marché (sinon du taux calibré)",
      en: "Expiry forward implied by the market put-call parity (otherwise by the calibrated rate)",
    },
    parameters: { fr: "Paramètres", en: "Parameters" },
    expired: { fr: "Chaîne échue", en: "Expired chain" },
    noValues: { fr: "Aucune valeur théorique pour le moment", en: "No theoretical value yet" },
  },
  grid: {
    calls: { fr: "CALLS", en: "CALLS" },
    puts: { fr: "PUTS", en: "PUTS" },
    strike: { fr: "Strike", en: "Strike" },
    theoretical: { fr: "Théorique", en: "Theoretical" },
  },
  measures: {
    TheoreticalValue: { fr: "Théorique", en: "Theoretical" },
    Delta: { fr: "Δ Delta", en: "Δ Delta" },
    Gamma: { fr: "Γ Gamma", en: "Γ Gamma" },
    Vega: { fr: "ν Vega 1 pt", en: "ν Vega 1 pt" },
    Theta: { fr: "Θ Theta 1 j", en: "Θ Theta 1 d" },
    Rho: { fr: "ρ Rho 1 pt", en: "ρ Rho 1 pt" },
    BidPrice: { fr: "Bid", en: "Bid" },
    AskPrice: { fr: "Ask", en: "Ask" },
    BidImpliedVolatility: { fr: "IV bid", en: "IV bid" },
    MidImpliedVolatility: { fr: "IV mid", en: "IV mid" },
    AskImpliedVolatility: { fr: "IV ask", en: "IV ask" },
    MarkImpliedVolatility: { fr: "IV mark", en: "IV mark" },
    FairVersusMid: { fr: "Théorique − mid", en: "Theoretical − mid" },
    TickSize: { fr: "Tick", en: "Tick" },
    ModelVolatility: { fr: "Vol modèle", en: "Model vol" },
    DeskFairValue: { fr: "Fair desk", en: "Desk fair" },
    DeskVolatility: { fr: "Vol desk", en: "Desk vol" },
    BidAmount: { fr: "Qté bid", en: "Bid size" },
    AskAmount: { fr: "Qté ask", en: "Ask size" },
    VersusMidInTicks: { fr: "Ticks", en: "Ticks" },
  },
  crossed: {
    title: { fr: "Arbitrages entre plateformes", en: "Cross-venue arbitrages" },
    net: { fr: "+{{net}} $ net", en: "+{{net}} $ net" },
    buyOn: { fr: "Acheter sur {{venue}}", en: "Buy on {{venue}}" },
    sellOn: { fr: "Vendre sur {{venue}}", en: "Sell on {{venue}}" },
    size: { fr: "× {{amount}}", en: "× {{amount}}" },
    arbitrage: {
      fr: "{{side}} croisé : ask {{buyVenue}} {{buyPrice}} < bid {{sellVenue}} {{sellPrice}}, {{net}} $ net après {{fees}} $ de frais",
      en: "{{side}} crossed: ask {{buyVenue}} {{buyPrice}} < bid {{sellVenue}} {{sellPrice}}, {{net}} $ net of {{fees}} $ fees",
    },
    withinFees: {
      fr: "{{side}} croisé : ask {{buyVenue}} {{buyPrice}} < bid {{sellVenue}} {{sellPrice}}, dans les frais ({{fees}} $)",
      en: "{{side}} crossed: ask {{buyVenue}} {{buyPrice}} < bid {{sellVenue}} {{sellPrice}}, within fees ({{fees}} $)",
    },
  },
  opportunities: {
    title: { fr: "Meilleures opportunités", en: "Best opportunities" },
    ticks: { fr: "{{ticks}} t", en: "{{ticks}} t" },
    noMarket: {
      fr: "Aucune option cotée avec une taille de tick connue.",
      en: "No quoted option with a known tick size.",
    },
    unreliable: {
      fr: "Spot périmé ou chaîne échue : pas d'opportunité.",
      en: "Stale spot or expired chain: no opportunity.",
    },
  },
  signal: {
    column: { fr: "Signal", en: "Signal" },
    buy: { fr: "Achat", en: "Buy" },
    sell: { fr: "Vente", en: "Sell" },
    threshold: { fr: "Signal à partir de", en: "Signal from" },
    thresholdHelp: {
      fr: "Écart minimal, en ticks au-delà du bid ou de l'ask, pour afficher un signal : il couvre frais et glissement. 0 = dès que le théorique sort de la fourchette.",
      en: "Minimum edge, in ticks beyond the bid or ask, before a signal shows: it covers fees and slippage. 0 = as soon as the theoretical value leaves the spread.",
    },
    ticks_zero: { fr: "0 tick (dès la sortie de la fourchette)", en: "0 tick (as soon as it leaves the spread)" },
    ticks_one: { fr: "{{count}} tick", en: "{{count}} tick" },
    ticks_other: { fr: "{{count}} ticks", en: "{{count}} ticks" },
    none: {
      fr: "Pas de signal : le théorique est dans le marché.",
      en: "No signal: the theoretical value is inside the market.",
    },
    noMarket: { fr: "Pas de marché exploitable pour cette option.", en: "No tradable market for this option." },
    columnHelp: {
      fr: "Côté du marché le plus proche du théorique et écart en ticks : positif = le théorique dépasse le prix exécutable (signal en couleur au-delà du seuil), négatif = ticks manquants.",
      en: "Side of the market closest to the theoretical value and gap in ticks: positive = the theoretical value beats the executable price (coloured signal beyond the threshold), negative = ticks still missing.",
    },
    buyDistance: {
      fr: "Achat à {{missing}} ticks du seuil : le théorique est {{edge}} ticks sous l'ask {{price}} ({{amount}} disponibles)",
      en: "Buy {{missing}} ticks from the threshold: theoretical is {{edge}} ticks below the ask {{price}} ({{amount}} available)",
    },
    sellDistance: {
      fr: "Vente à {{missing}} ticks du seuil : le théorique est {{edge}} ticks au-dessus du bid {{price}} ({{amount}} disponibles)",
      en: "Sell {{missing}} ticks from the threshold: theoretical is {{edge}} ticks above the bid {{price}} ({{amount}} available)",
    },
    buyDetail: {
      fr: "Acheter {{amount}} à {{price}} (+{{edge}} ticks sous le théorique)",
      en: "Buy {{amount}} at {{price}} (+{{edge}} ticks below theoretical)",
    },
    sellDetail: {
      fr: "Vendre {{amount}} à {{price}} (+{{edge}} ticks au-dessus du théorique)",
      en: "Sell {{amount}} at {{price}} (+{{edge}} ticks above theoretical)",
    },
    disclaimer: {
      fr: "Signal du modèle (smile calibré), pas un conseil",
      en: "Model signal (calibrated smile), not advice",
    },
  },
  layout: {
    toolbar: { fr: "Disposition de la chaîne", en: "Chain layout" },
    columns: { fr: "Colonnes", en: "Columns" },
    resetWidths: { fr: "Largeurs par défaut", en: "Default widths" },
    smile: { fr: "Smile", en: "Smile" },
    inspector: { fr: "Détail", en: "Detail" },
    sets: {
      signals: { fr: "Signal achat / vente", en: "Buy / sell signal" },
      quantities: { fr: "Quantités au meilleur prix", en: "Sizes at the best price" },
      impliedVolatilities: { fr: "Vols implicites bid / ask", en: "Bid / ask implied volatilities" },
      ticks: { fr: "Écart au mid en ticks", en: "Gap to mid in ticks" },
      delta: { fr: "Delta", en: "Delta" },
      greeks: { fr: "Gamma, vega, theta", en: "Gamma, vega, theta" },
      markVolatility: { fr: "Vol mark de la plateforme", en: "Venue mark volatility" },
      deskFair: { fr: "Fair et vol du desk", en: "Desk fair and volatility" },
    },
  },
  smile: {
    title: { fr: "Smile de volatilité — marché face au modèle", en: "Volatility smile — market versus model" },
    strike: { fr: "Strike", en: "Strike" },
    noMarket: {
      fr: "Pas encore de cotation de marché pour cette échéance.",
      en: "No market quote yet for this expiry.",
    },
  },
  position: {
    title: { fr: "Position dans le marché", en: "Position in the market" },
    ticks: { fr: "{{ticks}} ticks", en: "{{ticks}} ticks" },
    volatilityPoints: { fr: "{{points}} pts de vol", en: "{{points}} vol points" },
    aboveAsk: { fr: "Au-dessus de l'ask", en: "Above the ask" },
    belowBid: { fr: "Sous le bid", en: "Below the bid" },
    inside: { fr: "Dans la fourchette", en: "Inside the spread" },
    unknown: { fr: "Pas de marché des deux côtés", en: "No two-sided market" },
  },
  inspector: {
    tabs: { fr: "Vue de l'option", en: "Option view" },
    marketTab: { fr: "Marché", en: "Market" },
    greeksTab: { fr: "Grecs", en: "Greeks" },
    region: { fr: "Détail de l'option", en: "Option detail" },
    title: { fr: "Détail", en: "Detail" },
    hint: { fr: "Cliquez sur un strike pour voir ses valeurs.", en: "Click a strike to see its values." },
    measure: { fr: "Mesure", en: "Measure" },
    call: { fr: "Call", en: "Call" },
    put: { fr: "Put", en: "Put" },
    moneyness: {
      "in-the-money-call": { fr: "Call dans la monnaie", en: "Call in the money" },
      "at-the-money": { fr: "À la monnaie", en: "At the money" },
      "in-the-money-put": { fr: "Put dans la monnaie", en: "Put in the money" },
    },
  },
  statusBar: {
    sequence: { fr: "Séquence {{sequence}}", en: "Sequence {{sequence}}" },
    valuedAgo: { fr: "Valorisé il y a {{milliseconds}} ms", en: "Valued {{milliseconds}} ms ago" },
    parameters: { fr: "Paramètres v{{version}}", en: "Parameters v{{version}}" },
    deskVersion: { fr: "Desk {{version}}", en: "Desk {{version}}" },
    model: {
      fr: "Prix théoriques · Black-Scholes · Actual/365",
      en: "Theoretical prices · Black-Scholes · Actual/365",
    },
  },
  referential: {
    filter: { fr: "Filtrer par sous-jacent", en: "Filter by underlying" },
    all: { fr: "Tous", en: "All" },
    paging: {
      fr: "Chargement par blocs de 200 contrats au défilement (pagination par curseur).",
      en: "Loaded by blocks of 200 contracts while scrolling (cursor pagination).",
    },
    symbol: { fr: "Symbole", en: "Symbol" },
    underlying: { fr: "Sous-jacent", en: "Underlying" },
    expiry: { fr: "Échéance", en: "Expiry" },
    right: { fr: "Type", en: "Right" },
    strike: { fr: "Strike", en: "Strike" },
    expired: { fr: "Échu", en: "Expired" },
  },
  markets: {
    spotIndex: { fr: "Indice spot composite", en: "Composite spot index" },
    spotIndexHint: {
      fr: "Médiane des cotations fraîches, plateforme par plateforme ; le moteur valorise sur ce composite.",
      en: "Median of fresh quotes, venue by venue; the engine values on this composite.",
    },
    optionQuotes: { fr: "Cotations d'options", en: "Option quotes" },
    optionQuotesHint: {
      fr: "Carnets d'options suivis en temps réel ; une plateforme muette depuis 2 min est oubliée par le moteur.",
      en: "Option books followed in real time; a venue silent for 2 min is forgotten by the engine.",
    },
    unavailable: { fr: "Santé des plateformes indisponible pour le moment.", en: "Venue health unavailable for now." },
    venue: { fr: "Plateforme", en: "Venue" },
    spot: { fr: "Spot", en: "Spot" },
    gap: { fr: "Écart au composite", en: "Gap to composite" },
    age: { fr: "Âge", en: "Age" },
    status: { fr: "Statut", en: "Status" },
    quotedExpiries: { fr: "Échéances cotées", en: "Quoted expiries" },
    composite: { fr: "Composite", en: "Composite" },
    contributors_one: { fr: "médiane de {{count}} cotation fraîche", en: "median of {{count}} fresh quote" },
    contributors_other: { fr: "médiane de {{count}} cotations fraîches", en: "median of {{count}} fresh quotes" },
    noComposite: { fr: "aucune cotation fraîche", en: "no fresh quote" },
    basisPoints: { fr: "{{value}} pb", en: "{{value}} bp" },
    seconds: { fr: "{{seconds}} s", en: "{{seconds}} s" },
    spotState: {
      contributes: { fr: "Contribue", en: "Contributes" },
      stale: { fr: "Périmé", en: "Stale" },
      silent: { fr: "Muet", en: "Silent" },
    },
    optionsState: {
      fresh: { fr: "Fraîches", en: "Fresh" },
      stale: { fr: "Périmées", en: "Stale" },
      none: { fr: "Aucune", en: "None" },
    },
    coverage: {
      fr: "Spot {{fresh}}/{{total}} · Options {{optionsFresh}}/{{optionsTotal}}",
      en: "Spot {{fresh}}/{{total}} · Options {{optionsFresh}}/{{optionsTotal}}",
    },
    openMarkets: { fr: "Ouvrir la vue Marchés", en: "Open the markets view" },
    openSpotIndex: { fr: "Voir l'indice spot par plateforme", en: "See the spot index venue by venue" },
  },
  trades: {
    title: { fr: "Mes trades", en: "My trades" },
    loading: { fr: "Chargement de vos demandes…", en: "Loading your requests…" },
    empty: { fr: "Aucune demande réglée pour l'instant.", en: "No settled request yet." },
    unavailable: { fr: "Historique indisponible.", en: "History unavailable." },
    columns: {
      settledAt: { fr: "Réglée", en: "Settled" },
      instrument: { fr: "Instrument", en: "Instrument" },
      quantity: { fr: "Quantité", en: "Quantity" },
      outcome: { fr: "Résultat", en: "Outcome" },
      side: { fr: "Sens", en: "Side" },
      price: { fr: "Prix", en: "Price" },
    },
    outcomes: {
      Accepted: { fr: "Traité", en: "Traded" },
      Rejected: { fr: "Refusé par le desk", en: "Declined by the desk" },
      Cancelled: { fr: "Annulé", en: "Cancelled" },
      Expired: { fr: "Expiré", en: "Expired" },
      other: { fr: "Réglé", en: "Settled" },
    },
    sides: {
      Buy: { fr: "Achat", en: "Buy" },
      Sell: { fr: "Vente", en: "Sell" },
    },
    rights: {
      Call: { fr: "Call", en: "Call" },
      Put: { fr: "Put", en: "Put" },
    },
  },
  providers: {
    title: { fr: "Fournisseurs de données", en: "Market data providers" },
    synchronize: { fr: "Synchroniser", en: "Synchronize" },
    synchronizing: { fr: "Synchronisation…", en: "Synchronizing…" },
    synchronized: { fr: "Chaînes synchronisées", en: "Chains synchronized" },
    synchronizationFailed: {
      fr: "Synchronisation refusée ou indisponible",
      en: "Synchronization refused or unavailable",
    },
    calibrate: { fr: "Calibrer", en: "Calibrate" },
    calibrating: { fr: "Calibration…", en: "Calibrating…" },
    calibrated: {
      fr: "{{calibrated}}/{{total}} sous-jacents calibrés",
      en: "{{calibrated}}/{{total}} underlyings calibrated",
    },
    calibrationFailed: { fr: "Calibration refusée ou indisponible", en: "Calibration refused or unavailable" },
    reconciliation: {
      fr: "{{listed}} nouvelles · {{revised}} révisées · {{delisted}} délistages",
      en: "{{listed}} new · {{revised}} revised · {{delisted}} delistings",
    },
    unavailable: { fr: "indisponibles : {{venues}}", en: "unavailable: {{venues}}" },
    sections: {
      listings: {
        title: { fr: "Listings", en: "Listings" },
        description: {
          fr: "Chaînes, strikes, tick sizes et conditions de négociation par plateforme",
          en: "Chains, strikes, tick sizes and trading terms per venue",
        },
      },
      spot: {
        title: { fr: "Indice spot composite", en: "Composite spot index" },
        description: {
          fr: "Médiane des cotations fraîches, plateforme par plateforme",
          en: "Median of fresh quotes, venue by venue",
        },
      },
      volatility: {
        title: { fr: "Volatilité", en: "Volatility" },
        description: {
          fr: "DVOL pour BTC et ETH, sinon volatilité réalisée sur 30 jours",
          en: "DVOL for BTC and ETH, otherwise 30-day realized volatility",
        },
      },
      rates: {
        title: { fr: "Taux sans risque", en: "Risk-free rate" },
        description: { fr: "Bon du Trésor américain à 3 mois", en: "US 3-month Treasury bill" },
      },
    },
    status: {
      answered: { fr: "A répondu", en: "Answered" },
      unavailable: { fr: "Indisponible", en: "Unavailable" },
      unknown: { fr: "Pas encore interrogé", en: "Not queried yet" },
      streaming: { fr: "Contribue en continu", en: "Contributes continuously" },
      stale: { fr: "Ne cote plus", en: "No longer quoting" },
    },
    health: {
      spot: { fr: "spot il y a {{seconds}} s", en: "spot {{seconds}} s ago" },
      noSpot: { fr: "pas de spot", en: "no spot" },
      options: {
        fr: "options il y a {{seconds}} s ({{expiries}} échéances)",
        en: "options {{seconds}} s ago ({{expiries}} expiries)",
      },
      stale: { fr: "(périmées)", en: "(stale)" },
    },
    feeds: {
      dvol: { fr: "Indice DVOL", en: "DVOL index" },
      realizedVolatility: { fr: "Vol réalisée 30 j", en: "30-day realized vol" },
      treasuryBill: { fr: "DGS3MO", en: "DGS3MO" },
    },
    lastRun: { fr: "Dernière exécution {{time}}", en: "Last run {{time}}" },
    calibrationOf: {
      calibrated: { fr: "calibré", en: "calibrated" },
      missing: { fr: "donnée manquante : {{missing}}", en: "missing data: {{missing}}" },
      rejected: { fr: "refusé : {{rejection}}", en: "rejected: {{rejection}}" },
    },
  },
  quotes: {
    payoff: {
      title: { fr: "Gain à l'échéance", en: "Payoff at expiry" },
      chart: {
        fr: "Gain ou perte selon le prix du sous-jacent à l'échéance",
        en: "Profit or loss by the underlying price at expiry",
      },
      atThePrice: { fr: "À l'achat au prix de {{price}}", en: "Bought at {{price}}" },
      beforeThePrice: { fr: "Forme du gain, avant le prix", en: "Shape of the payoff, before the price" },
      maxGain: { fr: "Gain max", en: "Max gain" },
      maxLoss: { fr: "Perte max", en: "Max loss" },
      breakevens: { fr: "Points morts", en: "Breakevens" },
      unlimited: { fr: "Illimité", en: "Unlimited" },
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
      activity: { fr: "Retrouvez-le dans Activité.", en: "Find it in Activity." },
    },
    version: { fr: "Cotation n° {{version}}", en: "Quote #{{version}}" },
    cancel: { fr: "Annuler la demande", en: "Cancel the request" },
    newRequest: { fr: "Nouvelle demande", en: "New request" },
    traded: { fr: "{{side}} de {{quantity}} à {{price}}", en: "{{side}} of {{quantity}} at {{price}}" },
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

function isTranslated(node: Translated | MessageTree): node is Translated {
  return typeof node.fr === "string" && typeof node.en === "string";
}

export function inOneLanguage<Tree extends MessageTree>(tree: Tree, language: keyof Translated): InOneLanguage<Tree> {
  return Object.fromEntries(
    Object.entries(tree).map(([key, node]) => [
      key,
      isTranslated(node) ? node[language] : inOneLanguage(node, language),
    ]),
  ) as InOneLanguage<Tree>;
}

export const fr = inOneLanguage(deskMessages, "fr");

export type DeskMessages = typeof fr;

export const en: DeskMessages = inOneLanguage(deskMessages, "en");
