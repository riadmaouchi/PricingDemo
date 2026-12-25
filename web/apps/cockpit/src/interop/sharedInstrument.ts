import type { Instrument } from "@finos/fdc3-context";
import type { Context } from "@finos/fdc3-standard";
import { underlyingSuggestionsPath } from "@pricing/desk-kit/chains/UnderlyingPicker";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";

export const instrumentContext = "fdc3.instrument";

const tickerForm = /^[A-Z0-9][A-Z0-9._-]{0,19}$/;

export function instrumentOf(underlyingSymbol: string): Instrument {
  return { type: instrumentContext, name: underlyingSymbol, id: { ticker: underlyingSymbol } };
}

export function tickerOf(context: Context): string | null {
  const ticker: unknown = context.type === instrumentContext ? (context as Partial<Instrument>).id?.ticker : null;
  const symbol = typeof ticker === "string" ? ticker.trim().toUpperCase() : "";
  return tickerForm.test(symbol) ? symbol : null;
}

export async function listedUnderlyingOf(context: Context): Promise<string | null> {
  const ticker = tickerOf(context);
  if (ticker === null) {
    return null;
  }
  const listed = await readFromGateway<string[]>(underlyingSuggestionsPath(ticker));
  return listed.includes(ticker) ? ticker : null;
}
