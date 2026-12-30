import { useCallback, useEffect, useRef, useState } from "react";

export function useAnimationFrameState<TValue>(initialValue: TValue) {
  const [value, setValue] = useState(initialValue);
  const pendingValue = useRef(initialValue);
  const scheduledFrame = useRef<number | null>(null);

  const scheduleValue = useCallback((nextValue: TValue) => {
    pendingValue.current = nextValue;
    if (scheduledFrame.current !== null) {
      return;
    }
    scheduledFrame.current = requestAnimationFrame(() => {
      scheduledFrame.current = null;
      setValue(pendingValue.current);
    });
  }, []);

  useEffect(
    () => () => {
      if (scheduledFrame.current !== null) {
        cancelAnimationFrame(scheduledFrame.current);
        scheduledFrame.current = null;
      }
    },
    [],
  );

  return [value, scheduleValue] as const;
}
