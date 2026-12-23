import { type RefObject, useCallback, useEffect, useState } from "react";

export function useFullScreen(target: RefObject<HTMLElement | null>) {
  const [isFullScreen, setIsFullScreen] = useState(false);
  const canFullScreen =
    typeof document !== "undefined" &&
    document.fullscreenEnabled === true &&
    typeof HTMLElement.prototype.requestFullscreen === "function";

  useEffect(() => {
    const follow = () =>
      setIsFullScreen(document.fullscreenElement !== null && document.fullscreenElement === target.current);
    document.addEventListener("fullscreenchange", follow);
    return () => document.removeEventListener("fullscreenchange", follow);
  }, [target]);

  const toggle = useCallback(() => {
    if (document.fullscreenElement) {
      void document.exitFullscreen();
    } else {
      void target.current?.requestFullscreen();
    }
  }, [target]);

  return { canFullScreen, isFullScreen, toggle };
}
