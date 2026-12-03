import { parseHTML } from "k6/html";
import http, { type RefinedResponse, type ResponseType } from "k6/http";

export type DeskSession = { jar: ReturnType<typeof http.cookieJar>; username: string };

function formOf(
  response: RefinedResponse<ResponseType | undefined>,
): { action: string; fields: Record<string, string> } | null {
  const form = parseHTML(String(response.body)).find("form").first();
  const action = form.attr("action");
  if (!action) {
    return null;
  }
  const fields: Record<string, string> = {};
  form.find("input[name]").each((_, input) => {
    const name = input.getAttribute("name");
    if (name) {
      fields[name] = input.getAttribute("value") ?? "";
    }
  });
  return { action: action.replaceAll("&amp;", "&"), fields };
}

export function signIn(deskUrl: string, username: string, password: string): DeskSession | string {
  const jar = http.cookieJar();
  const loginPage = http.get(`${deskUrl}/bff/login?returnUrl=%2F`, { jar, tags: { name: "sign-in" } });
  const login = formOf(loginPage);
  if (!login) {
    return `no Keycloak form for ${username} (HTTP ${loginPage.status})`;
  }
  const answer = http.post(login.action, { username, password, credentialId: "" }, { jar, tags: { name: "sign-in" } });
  const callback = formOf(answer);
  if (!callback?.action.includes("/signin-oidc")) {
    return `Keycloak refused ${username} (HTTP ${answer.status})`;
  }
  const signedIn = http.post(callback.action, callback.fields, { jar, tags: { name: "sign-in" } });
  const user = http.get(`${deskUrl}/bff/user`, { jar, tags: { name: "sign-in" } });
  if (signedIn.status >= 400 || user.status !== 200) {
    return `the gateway did not open a session for ${username} (HTTP ${signedIn.status}, user ${user.status})`;
  }
  return { jar, username };
}

export function listedExpiriesOf(
  deskUrl: string,
  session: DeskSession,
  underlyingSymbol: string,
  count: number,
  today: string,
): string[] {
  const response = http.get(`${deskUrl}/api/instruments/underlyings/${underlyingSymbol}/expiries`, {
    jar: session.jar,
    headers: { "X-CSRF": "1" },
    tags: { name: "expiries" },
  });
  if (response.status !== 200) {
    return [];
  }
  return (response.json() as string[]).filter((expiry) => expiry > today).slice(0, count);
}
