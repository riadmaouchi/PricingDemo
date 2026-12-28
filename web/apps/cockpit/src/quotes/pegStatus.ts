import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import type { Refined } from "@pricing/desk-kit/wire/deskWire";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";

export type PegStatus = "Unknown" | "Held" | "Strained" | "Lost";

export type StablecoinPeg = Refined<Wire.StablecoinPegMessage, { Status: PegStatus }>;

const severityOf: Record<PegStatus, number> = { Unknown: 0, Held: 0, Strained: 1, Lost: 2 };

export async function describeStablecoinPegs(): Promise<StablecoinPeg[]> {
  return (await invokeOnOptionChainHub(
    await optionChainConnection.connected(),
    "DescribeStablecoinPegs",
  )) as StablecoinPeg[];
}

export function quotedPegsOf(pegs: readonly StablecoinPeg[]): StablecoinPeg[] {
  return pegs.filter((peg) => peg.Status !== "Unknown");
}

export function worstPegStatusOf(pegs: readonly StablecoinPeg[]): PegStatus {
  return pegs.reduce<PegStatus>(
    (worst, peg) => (severityOf[peg.Status] > severityOf[worst] ? peg.Status : worst),
    "Held",
  );
}

export function pegsWorseThan(known: ReadonlyMap<string, PegStatus>, pegs: readonly StablecoinPeg[]): StablecoinPeg[] {
  return pegs.filter((peg) => severityOf[peg.Status] > severityOf[known.get(peg.Token) ?? "Held"]);
}
