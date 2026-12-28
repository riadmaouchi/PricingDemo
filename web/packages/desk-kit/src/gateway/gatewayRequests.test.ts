import { afterEach, describe, expect, it, vi } from "vitest";
import { GatewayRequestError, readFromGateway, replaceOnGateway, submitToGateway } from "./gatewayRequests";

function answering(status: number, body: unknown = null) {
  const fetch = vi.fn(async () => new Response(body === null ? null : JSON.stringify(body), { status }));
  vi.stubGlobal("fetch", fetch);
  return fetch;
}

describe("gateway requests", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("read with the anti-forgery header and the session cookie, and return the answer", async () => {
    const fetch = answering(200, ["BTC", "ETH"]);

    expect(await readFromGateway<string[]>("/api/instruments/underlyings")).toEqual(["BTC", "ETH"]);
    expect(fetch).toHaveBeenCalledWith("/api/instruments/underlyings", {
      headers: { "X-CSRF": "1" },
      credentials: "same-origin",
    });
  });

  it("submit a JSON body with POST and return the answer", async () => {
    const fetch = answering(200, { reconciled: 3 });

    expect(await submitToGateway("/api/instruments/option-chains/reconciliations", { venue: "okx" })).toEqual({
      reconciled: 3,
    });
    expect(fetch).toHaveBeenCalledWith("/api/instruments/option-chains/reconciliations", {
      method: "POST",
      headers: { "X-CSRF": "1", "Content-Type": "application/json" },
      credentials: "same-origin",
      body: JSON.stringify({ venue: "okx" }),
    });
  });

  it("replace a resource with PUT and expect no answer", async () => {
    const fetch = answering(204);

    await replaceOnGateway("/bff/favourite-chains", []);

    expect(fetch).toHaveBeenCalledWith("/bff/favourite-chains", expect.objectContaining({ method: "PUT", body: "[]" }));
  });

  it("report the status and the path of a refused request", async () => {
    answering(503);

    const error = await readFromGateway("/api/positions/").catch((caught: unknown) => caught);

    expect(error).toBeInstanceOf(GatewayRequestError);
    expect(error).toMatchObject({
      status: 503,
      path: "/api/positions/",
      message: "Gateway request to /api/positions/ failed with status 503",
    });
    answering(401);
    await expect(submitToGateway("/api/x", {})).rejects.toMatchObject({ status: 401 });
    answering(400);
    await expect(replaceOnGateway("/bff/favourite-chains", [])).rejects.toMatchObject({ status: 400 });
  });

  it("tell why a change was refused, by its first error or by the title of a conflict", async () => {
    const refusedWith = async (status: number, problem: unknown) => {
      vi.stubGlobal(
        "fetch",
        vi.fn(async () => Response.json(problem, { status })),
      );
      return replaceOnGateway("/api/x", {}).catch((caught: GatewayRequestError) => caught.refusal);
    };

    expect(await refusedWith(400, { title: "Invalid", errors: { amount: ["amount is above zero"] } })).toBe(
      "amount is above zero",
    );
    expect(await refusedWith(409, { title: "NotEnoughTokens" })).toBe("NotEnoughTokens");
    expect(await refusedWith(409, {})).toBeNull();
    expect(await refusedWith(500, { title: "An error occurred" })).toBeNull();
  });
});
