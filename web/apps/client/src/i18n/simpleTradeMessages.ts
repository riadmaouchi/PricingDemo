import { type InOneLanguage, inOneLanguage, type MessageTree } from "@pricing/desk-kit/i18n/messages";
import i18next from "i18next";

const simpleTradeMessageTree = {
  simpleTrade: {
    title: { fr: "Négocier une idée", en: "Trade an idea" },
    question: {
      fr: "Où voyez-vous {{underlying}} le {{expiry}} ?",
      en: "Where do you see {{underlying}} on {{expiry}}?",
    },
    view: { fr: "Votre idée", en: "Your idea" },
    views: {
      up: { fr: "Ça monte", en: "It rises" },
      down: { fr: "Ça baisse", en: "It falls" },
      move: { fr: "Ça va bouger", en: "It moves" },
    },
    budget: { fr: "Budget en dollars", en: "Budget in dollars" },
    chart: { fr: "Prix passé et prix attendu", en: "Past price and expected price" },
    target: { fr: "Prix que vous attendez à l'échéance", en: "Price you expect at expiry" },
    aDayAgo: { fr: "il y a 24 h", en: "24 h ago" },
    now: { fr: "maintenant, {{price}}", en: "now, {{price}}" },
    legend: {
      fr: "Faites glisser le prix attendu, ou utilisez les flèches du clavier. La zone colorée est celle où le marché voit le prix deux fois sur trois ; à droite, le gain et la perte à l'échéance.",
      en: "Drag the price you expect, or use the arrow keys. The shaded range is where the market sees the price two times out of three; on the right, the gain and the loss at expiry.",
    },
    legendOfTheChain: {
      fr: "La zone colorée est celle où le marché voit le prix deux fois sur trois ; à droite, le gain et la perte à l'échéance de l'option choisie, pour un acheteur ou un vendeur selon votre sens.",
      en: "The shaded range is where the market sees the price two times out of three; on the right, the gain and the loss at expiry of the option chosen, bought or sold as you picked it.",
    },
    ideas: { fr: "Façons de négocier cette idée", en: "Ways to trade this idea" },
    noIdea: {
      fr: "Aucune option de cette échéance n'a de prix pour cette idée en ce moment.",
      en: "No option of this expiry has a price for this idea right now.",
    },
    noAdvice: {
      fr: "Estimations aux prix du moment, sans conseil : le prix ferme vient avec votre demande, et vous pouvez perdre tout ce que vous payez.",
      en: "Estimated on the prices of the moment, without advice: the firm price comes with your request, and you can lose all you pay.",
    },
    names: {
      call: { fr: "Suivre toute la hausse", en: "Follow the whole rise" },
      callSpread: { fr: "Viser ce prix, moins cher", en: "Aim at this price, for less" },
      farCall: { fr: "Miser sur une forte hausse", en: "Bet on a strong rise" },
      put: { fr: "Suivre toute la baisse", en: "Follow the whole fall" },
      putSpread: { fr: "Viser ce prix, moins cher", en: "Aim at this price, for less" },
      farPut: { fr: "Miser sur une forte baisse", en: "Bet on a strong fall" },
      straddle: { fr: "Gagner dans les deux sens", en: "Profit either way" },
      strangle: { fr: "Miser sur un grand mouvement", en: "Bet on a large move" },
    },
    explained: {
      call: {
        fr: "Un call {{first}} : plus le prix monte, plus vous gagnez, sans plafond.",
        en: "A {{first}} call: the more the price rises, the more you gain, without a cap.",
      },
      callSpread: {
        fr: "Un call {{first}} acheté, un call {{second}} vendu : vous payez moins, le gain s'arrête à {{second}}.",
        en: "A {{first}} call bought, a {{second}} call sold: you pay less, the gain stops at {{second}}.",
      },
      farCall: {
        fr: "Un call {{first}} : moins cher à l'unité, il ne vaut rien si le prix finit sous {{first}}.",
        en: "A {{first}} call: cheaper each, worth nothing if the price ends below {{first}}.",
      },
      put: {
        fr: "Un put {{first}} : plus le prix baisse, plus vous gagnez.",
        en: "A {{first}} put: the more the price falls, the more you gain.",
      },
      putSpread: {
        fr: "Un put {{first}} acheté, un put {{second}} vendu : vous payez moins, le gain s'arrête à {{second}}.",
        en: "A {{first}} put bought, a {{second}} put sold: you pay less, the gain stops at {{second}}.",
      },
      farPut: {
        fr: "Un put {{first}} : moins cher à l'unité, il ne vaut rien si le prix finit au-dessus de {{first}}.",
        en: "A {{first}} put: cheaper each, worth nothing if the price ends above {{first}}.",
      },
      straddle: {
        fr: "Un call et un put {{first}} : vous gagnez si le prix s'éloigne assez, à la hausse ou à la baisse.",
        en: "A {{first}} call and put: you gain if the price goes far enough, up or down.",
      },
      strangle: {
        fr: "Un put {{first}} et un call {{second}} : moins cher à l'unité, il faut un mouvement plus grand.",
        en: "A {{first}} put and a {{second}} call: cheaper each, a larger move is needed.",
      },
    },
    pays: { fr: "Environ {{amount}} à payer", en: "About {{amount}} to pay" },
    contracts_one: { fr: "pour {{contracts}} contrat", en: "for {{contracts}} contract" },
    contracts_other: { fr: "pour {{contracts}} contrats", en: "for {{contracts}} contracts" },
    budgetTooSmall: {
      fr: "Il faut un budget d'environ {{amount}} au moins.",
      en: "It takes a budget of about {{amount}} at least.",
    },
    figures: {
      gain: { fr: "Au prix attendu", en: "At the price expected" },
      mostLoss: { fr: "Perte possible", en: "Possible loss" },
      breakeven: { fr: "Point mort", en: "Breakeven" },
      chance: { fr: "Chances de gain", en: "Chance of profit" },
    },
    howToStart: {
      fr: "Visez un prix, puis demandez le prix d'une des façons proposées : le ticket dit ce que vous payez et ce que vous risquez.",
      en: "Aim at a price, then request the price of one of the ways offered: the ticket tells what you pay and what you risk.",
    },
    draw: { fr: "Voir sur la courbe", en: "Show on the chart" },
    drawNamed: { fr: "Voir sur la courbe : {{idea}}", en: "Show on the chart: {{idea}}" },
    ask: { fr: "Demander un prix", en: "Request a price" },
    askNamed: { fr: "Demander un prix : {{idea}}", en: "Request a price: {{idea}}" },
  },
} as const satisfies MessageTree;

type SimpleTradeMessages = InOneLanguage<typeof simpleTradeMessageTree>;

const simpleTradeMessages: { fr: SimpleTradeMessages; en: SimpleTradeMessages } = {
  fr: inOneLanguage(simpleTradeMessageTree, "fr"),
  en: inOneLanguage(simpleTradeMessageTree, "en"),
};

export function addSimpleTradeMessages() {
  i18next.addResourceBundle("fr", "translation", simpleTradeMessages.fr, true, false);
  i18next.addResourceBundle("en", "translation", simpleTradeMessages.en, true, false);
}
