export const iterationsOfAChange = 300;

export function explorationStrategyOf(explorationIterations: number): "random" | "probabilistic" {
  return explorationIterations > iterationsOfAChange ? "probabilistic" : "random";
}
