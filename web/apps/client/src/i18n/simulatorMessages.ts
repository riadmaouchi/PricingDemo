import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const simulatorMessageTree = {
  simulator: {
    title: { fr: "Simulateur", en: "Simulator" },
    options: { fr: "Options fictives", en: "Made-up options" },
    invitation: {
      fr: "Pour essayer une option sans la traiter, ouvrez son ticket et choisissez « Essayer dans mon portefeuille ».",
      en: 'To try an option without trading it, open its ticket and choose "Try in my portfolio".',
    },
    try: { fr: "Essayer dans mon portefeuille", en: "Try in my portfolio" },
    tryHint: { fr: "Sans rien envoyer ni payer.", en: "Nothing is sent nor paid." },
    tried: { fr: "À voir dans Portefeuille, Simulateur.", en: "See it in Portfolio, Simulator." },
    changeSide: { fr: "Changer de sens : {{option}}", en: "Change side: {{option}}" },
    contracts: { fr: "Quantité : {{option}}", en: "Quantity: {{option}}" },
    pays: { fr: "environ {{amount}} à payer", en: "about {{amount}} to pay" },
    receives: { fr: "environ {{amount}} à recevoir", en: "about {{amount}} to receive" },
    waiting: { fr: "en attente du marché", en: "waiting for the market" },
    ask: { fr: "Demander un prix", en: "Request a price" },
    remove: { fr: "Retirer : {{option}}", en: "Remove: {{option}}" },
    removeShort: { fr: "Retirer", en: "Remove" },
    comparison: {
      fr: "Risque de votre portefeuille, aujourd'hui et avec les options fictives",
      en: "Risk of your portfolio, today and with the made-up options",
    },
    measure: { fr: "Mesure", en: "Measure" },
    today: { fr: "Aujourd'hui", en: "Today" },
    withTheseOptions: { fr: "Avec ces options", en: "With these options" },
    worstLoss: { fr: "Pire perte sur un choc de 15 %", en: "Worst loss on a 15% shock" },
    margin: { fr: "Garantie demandée (estimée)", en: "Collateral required (estimate)" },
    aDayLater: { fr: "Demain, si rien ne bouge", en: "Tomorrow, if nothing moves" },
    ifThePriceMoves: { fr: "Si le prix bouge de {{move}} %", en: "If the price moves by {{move}}%" },
    hint: {
      fr: "Estimation aux prix du moment : spot jusqu'à 15 % et volatilité jusqu'à 10 points dans les deux sens, comme la garantie du desk. Rien n'est envoyé.",
      en: "Estimated on the prices of the moment: spot up to 15% and volatility up to 10 points either way, as the collateral of the desk. Nothing is sent.",
    },
  },
} as const satisfies MessageTree;

type SimulatorMessages = InOneLanguage<typeof simulatorMessageTree>;

const simulatorMessages: { fr: SimulatorMessages; en: SimulatorMessages } = {
  fr: inOneLanguage(simulatorMessageTree, "fr"),
  en: inOneLanguage(simulatorMessageTree, "en"),
};

export function addSimulatorMessages() {
  i18next.addResourceBundle("fr", "translation", simulatorMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", simulatorMessages.en, true, false);
}
