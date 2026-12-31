export type AmountSign = "positive" | "negative" | "flat";

export function signOf(amount: number): AmountSign {
  if (amount > 0) {
    return "positive";
  }
  return amount < 0 ? "negative" : "flat";
}
