import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const ownTokenAccountMessageTree = {
  ownTokens: {
    title: { fr: "Mon compte en jetons", en: "My token account" },
    simulated: {
      fr: "Jetons de démonstration : aucun argent réel.",
      en: "Demonstration tokens: no real money.",
    },
    unavailable: { fr: "Compte en jetons indisponible", en: "Token account unavailable" },
    balance: { fr: "Disponible", en: "Available" },
    pledged: { fr: "En garantie", en: "Pledged" },
    awaitingIssuance: { fr: "Dépôt en attente de jetons", en: "Deposit awaiting its tokens" },
    marginRequired: { fr: "Garantie demandée", en: "Collateral required" },
    margins: {
      unknown: { fr: "Pas mesurée pour le moment", en: "Not measured for now" },
      none: { fr: "Aucune option vendue à couvrir", en: "No option sold to cover" },
      awaitingSettlement: {
        fr: "Une vente attend son règlement, la garantie sera calculée ensuite",
        en: "A sale awaits its settlement, the collateral is measured after it",
      },
      covered: { fr: "Couverte par vos jetons", en: "Covered by your tokens" },
      missing: { fr: "Il manque {{missing}} jetons", en: "{{missing}} tokens are missing" },
    },
    notMeasured: { fr: "Non mesurée", en: "Not measured" },
    marginCall: {
      fr: "Votre garantie ne suffit plus : il manque {{missing}} jetons. Contactez le desk avant le {{due}}.",
      en: "Your collateral no longer covers your positions: {{missing}} tokens are missing. Contact the desk before {{due}}.",
    },
    frozen: {
      fr: "Votre compte est suspendu : aucun jeton n'entre ni ne sort. Contactez le desk.",
      en: "Your account is on hold: no token enters nor leaves it. Contact the desk.",
    },
    marginUnknown: {
      fr: "Le prix d'une option que vous avez vendue est inconnu : aucune garantie n'est libérée pour le moment.",
      en: "The price of an option you sold is unknown: no collateral is released for now.",
    },
    settlementsClosed: {
      fr: "Les règlements sont suspendus : la stablecoin de référence a perdu son cours.",
      en: "Settlements are held back: the reference stablecoin has lost its peg.",
    },
    settlements: { fr: "Règlement de mes trades", en: "Settlement of my trades" },
    settled: { fr: "Réglé", en: "Settled" },
    awaitingYourPayment: { fr: "Attend votre paiement", en: "Awaiting your payment" },
    awaitingTheDesk: { fr: "Attend le paiement du desk", en: "Awaiting the payment of the desk" },
    movements: { fr: "Derniers mouvements", en: "Latest movements" },
    kinds: {
      Deposit: { fr: "Dépôt de dollars", en: "Dollar deposit" },
      Issuance: { fr: "Jetons émis", en: "Tokens issued" },
      Received: { fr: "Jetons reçus", en: "Tokens received" },
      Sent: { fr: "Jetons payés", en: "Tokens paid" },
      Redemption: { fr: "Remboursement", en: "Redemption" },
      Pledge: { fr: "Mis en garantie", en: "Pledged" },
      PledgeRelease: { fr: "Garantie libérée", en: "Collateral released" },
    },
  },
} as const satisfies MessageTree;

type OwnTokenAccountMessages = InOneLanguage<typeof ownTokenAccountMessageTree>;

const ownTokenAccountMessages: { fr: OwnTokenAccountMessages; en: OwnTokenAccountMessages } = {
  fr: inOneLanguage(ownTokenAccountMessageTree, "fr"),
  en: inOneLanguage(ownTokenAccountMessageTree, "en"),
};

export function addOwnTokenAccountMessages() {
  i18next.addResourceBundle("fr", "translation", ownTokenAccountMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", ownTokenAccountMessages.en, true, false);
}
