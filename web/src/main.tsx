import { lazy, Suspense } from "react";
import { App } from "./App";
import { cockpitMessages } from "./i18n/cockpitMessages";
import { startDesk } from "./shell/startDesk";

function deskRoot() {
  if (import.meta.env.DEV && window.location.pathname === "/kit") {
    const KitGallery = lazy(() => import("./gallery/KitGallery").then((module) => ({ default: module.KitGallery })));
    return (
      <Suspense fallback={null}>
        <KitGallery />
      </Suspense>
    );
  }
  return <App />;
}

startDesk(deskRoot(), cockpitMessages);
