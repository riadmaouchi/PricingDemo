export type GatewayCondition = { type: string; status: string; reason?: string };

export type GatewayResource = {
  metadata: { name: string; namespace?: string };
  status?: { conditions?: GatewayCondition[] };
};

export function gatewaysWithoutAddress(gateways: { items: GatewayResource[] }): string[] {
  return gateways.items
    .filter((gateway) =>
      (gateway.status?.conditions ?? []).some(
        (condition) => condition.type === "Programmed" && condition.status === "False" && condition.reason === "AddressNotAssigned",
      ),
    )
    .map((gateway) => `${gateway.metadata.namespace ?? "default"}/${gateway.metadata.name}`);
}
