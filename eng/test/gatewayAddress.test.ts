import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { gatewaysWithoutAddress } from "../gatewayAddress.ts";

describe("gateway address", () => {
  it("names the gateways Envoy left without an address, and only those", () => {
    const gateways = {
      items: [
        {
          metadata: { name: "pricing-platform", namespace: "pricing" },
          status: { conditions: [{ type: "Programmed", status: "False", reason: "AddressNotAssigned" }] },
        },
        {
          metadata: { name: "healthy", namespace: "pricing" },
          status: { conditions: [{ type: "Programmed", status: "True", reason: "Programmed" }] },
        },
        {
          metadata: { name: "pending", namespace: "pricing" },
          status: { conditions: [{ type: "Programmed", status: "False", reason: "Pending" }] },
        },
        { metadata: { name: "accepted-only" }, status: { conditions: [{ type: "Accepted", status: "False", reason: "AddressNotAssigned" }] } },
        { metadata: { name: "fresh" } },
        { metadata: { name: "unnamespaced" }, status: { conditions: [{ type: "Programmed", status: "False", reason: "AddressNotAssigned" }] } },
      ],
    };

    assert.deepEqual(gatewaysWithoutAddress(gateways), ["pricing/pricing-platform", "default/unnamespaced"]);
    assert.deepEqual(gatewaysWithoutAddress({ items: [] }), []);
  });
});
