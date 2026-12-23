import { antiForgeryHeaders } from "../gateway/gatewayRequests";

export async function signOut() {
  const response = await fetch("/bff/logout", {
    method: "POST",
    headers: antiForgeryHeaders,
    credentials: "same-origin",
    redirect: "manual",
  });
  window.location.assign(response.type === "opaqueredirect" ? "/" : response.url || "/");
}
