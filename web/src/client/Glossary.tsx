import { lazy, Suspense, useState } from "react";
import { GlossaryTrigger } from "./GlossaryTrigger";

const loadGlossaryPopover = () => import("./GlossaryPopover");
const GlossaryPopover = lazy(() => loadGlossaryPopover().then((module) => ({ default: module.GlossaryPopover })));

export function Glossary() {
  const [isWanted, setIsWanted] = useState(false);
  if (!isWanted) {
    return (
      <GlossaryTrigger
        onClick={() => setIsWanted(true)}
        onPointerEnter={() => void loadGlossaryPopover()}
        onFocus={() => void loadGlossaryPopover()}
      />
    );
  }
  return (
    <Suspense fallback={<GlossaryTrigger />}>
      <GlossaryPopover />
    </Suspense>
  );
}
