import { lazy, Suspense } from "react";
import { useTranslation } from "react-i18next";
import { useSignedInTrader } from "../session/useSignedInTrader";
import { useDeskTheme } from "../shell/deskTheme";
import { SignIn } from "../shell/SignIn";

const loadingClientDesk = import("./ClientDesk");
const ClientDesk = lazy(() => loadingClientDesk.then((module) => ({ default: module.ClientDesk })));

export function ClientShell() {
  const { t } = useTranslation();
  const client = useSignedInTrader();
  const { preference, theme, setPreference } = useDeskTheme("day");
  const splash = <main className="splash">{t("signIn.loading")}</main>;

  if (client.isLoading) {
    return splash;
  }
  if (!client.data) {
    return <SignIn />;
  }
  return (
    <Suspense fallback={splash}>
      <ClientDesk client={client.data} theme={theme} preference={preference} setPreference={setPreference} />
    </Suspense>
  );
}
