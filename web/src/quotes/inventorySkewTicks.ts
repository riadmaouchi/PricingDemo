export const contractsPerSkewTick = 10;
export const mostInventorySkewInTicks = 3;

export function inventorySkewOf(deskNetQuantity: number): number {
  if (!Number.isFinite(deskNetQuantity) || deskNetQuantity === 0) {
    return 0;
  }
  const ticks = Math.min(mostInventorySkewInTicks, Math.ceil(Math.abs(deskNetQuantity) / contractsPerSkewTick));
  return deskNetQuantity > 0 ? -ticks : ticks;
}
