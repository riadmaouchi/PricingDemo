import { useTranslation } from "react-i18next";
import { signInLocation } from "../session/useSignedInTrader";

export function SignIn() {
  const { t } = useTranslation();
  return (
    <main className="splash">
      <div className="sign-in-card">
        <span className="brand-mark brand-mark--large" aria-hidden="true" />
        <h1>{t("brand")}</h1>
        <p>{t("signIn.pitch")}</p>
        <a className="primary-button" href={signInLocation(window.location.pathname)}>
          {t("signIn.action")}
        </a>
      </div>
    </main>
  );
}
