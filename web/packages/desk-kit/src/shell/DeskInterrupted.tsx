import type { ReactNode } from "react";
import { ErrorBoundary, type FallbackProps } from "react-error-boundary";
import { useTranslation } from "react-i18next";
import { useDeskClock } from "./deskClock";
import { isMissingDeskFile, reloadForMissingFile } from "./missingDeskFiles";

const reloadPage = () => window.location.reload();

function DeskInterrupted({ error, reload }: Readonly<Pick<FallbackProps, "error"> & { reload: () => void }>) {
  const { t } = useTranslation();
  const reason = isMissingDeskFile(error) ? "missingFile" : "unexpected";
  return (
    <main className="splash">
      <div className="sign-in-card" role="alert">
        <span className="brand-mark brand-mark--large" aria-hidden="true" />
        <h1>{t(`interrupted.${reason}.title`)}</h1>
        <p>{t(`interrupted.${reason}.hint`)}</p>
        <button type="button" className="primary-button" onClick={reload}>
          {t("interrupted.reload")}
        </button>
      </div>
    </main>
  );
}

export function InterruptionBoundary({
  children,
  reload = reloadPage,
  onInterruption,
}: Readonly<{ children: ReactNode; reload?: () => void; onInterruption?: (error: unknown) => void }>) {
  const clock = useDeskClock();
  return (
    <ErrorBoundary
      fallbackRender={({ error }) => <DeskInterrupted error={error} reload={reload} />}
      onError={(error) => {
        onInterruption?.(error);
        if (isMissingDeskFile(error)) {
          void reloadForMissingFile(clock.now(), reload);
        }
      }}
    >
      {children}
    </ErrorBoundary>
  );
}
