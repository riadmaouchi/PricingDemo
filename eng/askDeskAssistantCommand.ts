import { DeskHttpSession } from "./deskHttpSession.ts";
import { authorizationCodeOf, formAction, proofKey, resourceMetadataOf, serverSentData } from "./deskSignIn.ts";

const deskUrl = process.env.DESK_URL ?? "https://pricing.localtest.me:8443";
const trader = process.env.TRADER ?? "trader";
const traderPassword = process.env.TRADER_PASSWORD ?? "trader";
const [method = "tools/list", parameters = "{}"] = process.argv.slice(2);
const redirectUri = "http://127.0.0.1/desk-assistant";
const session = new DeskHttpSession();

try {
  const metadataUrl = resourceMetadataOf(session.call("-o", "/dev/null", "-D", "-", "-X", "POST", `${deskUrl}/mcp`).replaceAll("\r", ""));
  if (!metadataUrl) {
    throw new Error("the desk answered without resource metadata: is the model context endpoint deployed?");
  }
  const authority = (JSON.parse(session.call(metadataUrl)) as { authorization_servers: string[] }).authorization_servers[0];
  const configuration = JSON.parse(session.call(`${authority}/.well-known/openid-configuration`)) as { authorization_endpoint: string; token_endpoint: string };
  const { verifier, challenge } = proofKey();
  const authorize = new URL(configuration.authorization_endpoint);
  for (const [name, value] of Object.entries({ client_id: "desk-assistant", response_type: "code", redirect_uri: redirectUri, scope: "openid desk-model-context", code_challenge: challenge, code_challenge_method: "S256" })) {
    authorize.searchParams.set(name, value);
  }
  const loginPage = session.call("-L", authorize.toString());
  const location = session.call("-o", "/dev/null", "-w", "%{redirect_url}", "--data-urlencode", `username=${trader}`, "--data-urlencode", `password=${traderPassword}`, formAction(loginPage));
  const token = JSON.parse(
    session.call(
      "--data-urlencode", "grant_type=authorization_code", "--data-urlencode", "client_id=desk-assistant", "--data-urlencode", `code=${authorizationCodeOf(location)}`,
      "--data-urlencode", `redirect_uri=${redirectUri}`, "--data-urlencode", `code_verifier=${verifier}`, configuration.token_endpoint,
    ),
  ) as { access_token: string };
  const answer = session.call(
    "-X", "POST", `${deskUrl}/mcp`, "-H", `Authorization: Bearer ${token.access_token}`, "-H", "Content-Type: application/json", "-H", "Accept: application/json, text/event-stream",
    "--data", JSON.stringify({ jsonrpc: "2.0", id: 1, method, params: JSON.parse(parameters) }),
  );
  console.log(serverSentData(answer));
} finally {
  session.close();
}
