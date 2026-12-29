import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { parse } from "yaml";

const repository = new URL("../../", import.meta.url);
const read = (path: string) => readFileSync(new URL(path, repository), "utf8");

type ProxyRoute = { ClusterId: string; AuthorizationPolicy?: string };

const { ReverseProxy } = JSON.parse(read("src/Gateway/Gateway/appsettings.json")) as { ReverseProxy: { Routes: Record<string, ProxyRoute> } };
const { services } = parse(read("deploy/helm/pricing-platform/values.yaml")) as { services: Record<string, { name: string }> };
const networkPolicies = read("deploy/helm/pricing-platform/templates/network-policies.yaml").split("\n");

const routes = Object.entries(ReverseProxy.Routes);
const servedToClients = routes.filter(([, route]) => route.AuthorizationPolicy !== "desk-trader");

function whoReaches(cluster: string): string {
  const service = Object.keys(services).find((key) => services[key]?.name === cluster);
  return networkPolicies.find((line) => line.includes(`(dict "to" .Values.services.${service}.name `)) ?? "";
}

describe("network policies of the services behind the gateways", () => {
  it("let the gateway of the traders reach every service it proxies to", () => {
    assert.ok(routes.length > 0);
    for (const [name, route] of routes) {
      assert.match(whoReaches(route.ClusterId), /\$gateways|\.Values\.services\.gateway\.name/, `route ${name}`);
    }
  });

  it("let the gateway of the clients reach every service it proxies to for a client", () => {
    assert.ok(servedToClients.some(([name]) => name === "own-token-account"));
    for (const [name, route] of servedToClients) {
      assert.match(whoReaches(route.ClusterId), /\$gateways/, `route ${name}`);
    }
  });
});
