import i18next from "i18next";
import { type InOneLanguage, inOneLanguage, type MessageTree } from "../i18n/messages";

const workspaceMessageTree = {
  workspaces: {
    title: { fr: "Espaces de travail", en: "Workspaces" },
    list: { fr: "Mes espaces de travail", en: "My workspaces" },
    defaultName: { fr: "Espace {{count}}", en: "Workspace {{count}}" },
    startFrom: { fr: "Partir de", en: "Start from" },
    chooseModel: { fr: "un modèle…", en: "a model…" },
    firstName: { fr: "Mon espace", en: "My workspace" },
    create: { fr: "Nouvel espace", en: "New workspace" },
    rename: { fr: "Renommer", en: "Rename" },
    name: { fr: "Nom de l'espace", en: "Workspace name" },
    save: { fr: "Enregistrer", en: "Save" },
    delete: { fr: "Supprimer l'espace", en: "Delete the workspace" },
    reset: { fr: "Disposition de départ", en: "Starting layout" },
    fullScreen: { fr: "Plein écran", en: "Full screen" },
    leaveFullScreen: { fr: "Quitter le plein écran", en: "Leave full screen" },
    addWidget: { fr: "Ajouter", en: "Add" },
    chooseWidget: { fr: "un widget…", en: "a widget…" },
    smileWaiting: { fr: "Choisissez une échéance pour voir son smile.", en: "Choose an expiry to see its smile." },
    empty: {
      fr: "Cet espace est vide : ajoutez un widget, puis placez-le en le faisant glisser par son titre.",
      en: "This workspace is empty: add a widget, then place it by dragging its title.",
    },
    arrange: { fr: "Disposer {{widget}} au clavier", en: "Arrange {{widget}} with the keyboard" },
    moveLeft: { fr: "Déplacer {{widget}} à gauche", en: "Move {{widget}} left" },
    moveRight: { fr: "Déplacer {{widget}} à droite", en: "Move {{widget}} right" },
    moveUp: { fr: "Déplacer {{widget}} vers le haut", en: "Move {{widget}} up" },
    moveDown: { fr: "Déplacer {{widget}} vers le bas", en: "Move {{widget}} down" },
    narrower: { fr: "Rétrécir {{widget}}", en: "Make {{widget}} narrower" },
    wider: { fr: "Élargir {{widget}}", en: "Make {{widget}} wider" },
    shorter: { fr: "Raccourcir {{widget}}", en: "Make {{widget}} shorter" },
    taller: { fr: "Allonger {{widget}}", en: "Make {{widget}} taller" },
    remove: { fr: "Retirer {{widget}}", en: "Remove {{widget}}" },
    widgets: {
      chain: { fr: "Chaîne d'options", en: "Option chain" },
      smile: { fr: "Smile", en: "Smile" },
      sheets: { fr: "Feuilles", en: "Sheets" },
      quoteRequests: { fr: "Demandes de prix", en: "Requests for stream" },
      positions: { fr: "Positions", en: "Positions" },
      markets: { fr: "Marchés", en: "Markets" },
      ownTrades: { fr: "Mes trades", en: "My trades" },
      portfolio: { fr: "Portefeuille", en: "Portfolio" },
      openRequests: { fr: "Demandes à traiter", en: "Requests to answer" },
      ticket: { fr: "Ticket", en: "Ticket" },
      underlyingPositions: { fr: "Positions du sous-jacent", en: "Positions of the underlying" },
      greeks: { fr: "Grecques du livre", en: "Greeks of the book" },
      nearExpiries: { fr: "Échéances proches", en: "Near expiries" },
      result: { fr: "Résultat du livre", en: "Result of the book" },
      hedges: { fr: "Couvertures", en: "Hedges" },
      risk: { fr: "Risque du desk", en: "Desk risk" },
      alerts: { fr: "Alertes", en: "Alerts" },
    },
  },
} as const satisfies MessageTree;

type WorkspaceMessages = InOneLanguage<typeof workspaceMessageTree>;

export const workspaceMessages: { fr: WorkspaceMessages; en: WorkspaceMessages } = {
  fr: inOneLanguage(workspaceMessageTree, "fr"),
  en: inOneLanguage(workspaceMessageTree, "en"),
};

export function addWorkspaceMessages() {
  i18next.addResourceBundle("fr", "translation", workspaceMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", workspaceMessages.en, true, false);
}
