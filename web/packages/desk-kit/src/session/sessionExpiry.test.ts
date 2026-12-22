import { describe, expect, it } from "vitest";
import { GatewayRequestError } from "../gateway/gatewayRequests";
import { deskQueryClient, isSessionOver, shouldRetry, signedInTraderQueryKey } from "./sessionExpiry";

describe("an expired desk session", () => {
  it("is told by a 401 from the gateway and by nothing else", () => {
    expect(isSessionOver(new GatewayRequestError(401, "/api/instruments/underlyings"))).toBe(true);
    expect(isSessionOver(new GatewayRequestError(503, "/api/instruments/underlyings"))).toBe(false);
    expect(isSessionOver(new Error("network"))).toBe(false);
  });

  it("is not retried, while other failures are retried twice", () => {
    expect(shouldRetry(0, new GatewayRequestError(401, "/api/positions/"))).toBe(false);
    expect(shouldRetry(0, new GatewayRequestError(503, "/api/positions/"))).toBe(true);
    expect(shouldRetry(1, new Error("network"))).toBe(true);
    expect(shouldRetry(2, new Error("network"))).toBe(false);
  });

  it("signs the trader out of the desk so the sign-in page is shown", async () => {
    const client = deskQueryClient();
    client.setQueryData(signedInTraderQueryKey, { subject: "trader-1", displayName: "Trader" });

    await client
      .fetchQuery({
        queryKey: ["expiries", "BTC"],
        queryFn: () => Promise.reject(new GatewayRequestError(401, "/api/instruments/underlyings/BTC/expiries")),
      })
      .catch(() => {});

    expect(client.getQueryData(signedInTraderQueryKey)).toBeNull();
  });

  it("keeps the trader signed in when an api is only unavailable", async () => {
    const client = deskQueryClient();
    client.setQueryData(signedInTraderQueryKey, { subject: "trader-1", displayName: "Trader" });

    await client
      .fetchQuery({
        queryKey: ["positions"],
        queryFn: () => Promise.reject(new GatewayRequestError(503, "/api/positions/")),
        retry: false,
      })
      .catch(() => {});

    expect(client.getQueryData(signedInTraderQueryKey)).toEqual({ subject: "trader-1", displayName: "Trader" });
  });
});
