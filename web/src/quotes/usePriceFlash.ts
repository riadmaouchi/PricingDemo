import { useEffect, useRef, useState } from "react";

export type PriceFlash = "up" | "down" | null;

export const priceFlashDurationInMilliseconds = 600;

export function flashOf(previous: number, next: number): PriceFlash {
  if (Number.isNaN(previous) || Number.isNaN(next) || previous === next) {
    return null;
  }
  return next > previous ? "up" : "down";
}

export function usePriceFlash(price: number): PriceFlash {
  const previous = useRef(price);
  const [flash, setFlash] = useState<PriceFlash>(null);
  useEffect(() => {
    const direction = flashOf(previous.current, price);
    previous.current = price;
    if (direction === null) {
      return;
    }
    setFlash(direction);
    const timer = window.setTimeout(() => setFlash(null), priceFlashDurationInMilliseconds);
    return () => window.clearTimeout(timer);
  }, [price]);
  return flash;
}
