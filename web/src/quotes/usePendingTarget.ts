import { useCallback, useEffect, useState } from "react";

export type PendingTarget<Value> = {
  shown: Value;
  isPending: boolean;
  aimAt: <Result>(target: Value, sending: Promise<Result>) => Promise<Result>;
};

export function usePendingTarget<Value>(
  confirmed: Value,
  isSame: (left: Value, right: Value) => boolean = Object.is,
): PendingTarget<Value> {
  const [target, setTarget] = useState<{ value: Value } | null>(null);
  useEffect(() => {
    setTarget((pending) => (pending !== null && isSame(pending.value, confirmed) ? null : pending));
  }, [confirmed, isSame]);
  const aimAt = useCallback(<Result>(value: Value, sending: Promise<Result>) => {
    const aimed = { value };
    setTarget(aimed);
    return sending.catch((error: unknown) => {
      setTarget((pending) => (pending === aimed ? null : pending));
      throw error;
    });
  }, []);
  return { shown: target === null ? confirmed : target.value, isPending: target !== null, aimAt };
}
