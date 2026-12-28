import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import type { OwnRequest, OwnRequestLeg } from "./OwnTrades";

export type ConfirmedSide = "Buy" | "Sell";

export type ConfirmedLeg = Pick<OwnRequestLeg, "underlyingSymbol" | "expiryDate" | "strike"> & {
  side: ConfirmedSide;
  contracts: number;
  right: "Call" | "Put";
};

export type TradeConfirmation = {
  tradeId: string;
  requestId: string;
  tradedAt: string;
  strategyName: string;
  side: ConfirmedSide;
  quantity: number;
  price: number;
  legs: ConfirmedLeg[];
  premiumPaid: number;
};

export type ConfirmationRow = readonly [label: string, value: string];

export type ConfirmationText = {
  language: string;
  title: string;
  rows: readonly ConfirmationRow[];
  notes: readonly string[];
};

const sideOf = (isBuying: boolean): ConfirmedSide => (isBuying ? "Buy" : "Sell");

export function tradeConfirmationOf(request: OwnRequest): TradeConfirmation | null {
  const { tradeId, tradedAt, tradePrice, tradeSide, quantity } = request;
  if (request.outcome !== "Traded" || !tradeId || !tradedAt || tradePrice === null || !tradeSide) {
    return null;
  }
  const buysThePackage = tradeSide !== "Sell";
  const premium = tradePrice * unitsOf(request.underlyingSymbol, quantity);
  return {
    tradeId,
    requestId: request.requestId,
    tradedAt,
    strategyName: request.strategyName,
    side: sideOf(buysThePackage),
    quantity,
    price: tradePrice,
    legs: request.legs.map((leg) => ({
      side: sideOf(buysThePackage === (leg.direction !== "Sell")),
      contracts: leg.ratio * quantity,
      underlyingSymbol: leg.underlyingSymbol,
      expiryDate: leg.expiryDate,
      strike: leg.strike,
      right: leg.right === "Put" ? "Put" : "Call",
    })),
    premiumPaid: buysThePackage ? premium : -premium,
  };
}

export function utcInstantOf(instant: string): string {
  return `${new Date(instant).toISOString().slice(0, 19).replace("T", " ")} UTC`;
}

export function confirmationFileNameOf({ tradedAt, tradeId }: TradeConfirmation): string {
  return `trade-confirmation-${new Date(tradedAt).toISOString().slice(0, 10)}-${tradeId}.html`;
}

const pageStyle = [
  "body { max-width: 42rem; margin: 3rem auto; padding: 0 1rem; font: 1rem/1.5 system-ui, sans-serif; }",
  "table { width: 100%; border-collapse: collapse; }",
  "th, td { padding: 0.5rem 0; border-bottom: 1px solid; text-align: left; vertical-align: top; }",
  "th { width: 40%; font-weight: 600; }",
].join("\n");

export function confirmationPageOf({ language, title, rows, notes }: ConfirmationText): string {
  const page = document.implementation.createHTMLDocument(title);
  const elementOf = (name: string, text = "") => {
    const element = page.createElement(name);
    element.textContent = text;
    return element;
  };
  page.documentElement.lang = language;
  const charset = page.createElement("meta");
  charset.setAttribute("charset", "utf-8");
  page.head.prepend(charset);
  page.head.append(elementOf("style", pageStyle));
  const lines = page.createElement("tbody");
  for (const [label, value] of rows) {
    const line = page.createElement("tr");
    const heading = elementOf("th", label);
    heading.setAttribute("scope", "row");
    line.append(heading, elementOf("td", value));
    lines.append(line);
  }
  const table = page.createElement("table");
  table.append(lines);
  page.body.append(elementOf("h1", title), table, ...notes.map((note) => elementOf("p", note)));
  return `<!doctype html>\n${page.documentElement.outerHTML}\n`;
}
