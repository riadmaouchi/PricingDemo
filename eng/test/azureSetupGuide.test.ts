import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { parse } from "yaml";

const repository = new URL("../../", import.meta.url);
const read = (path: string) => readFileSync(new URL(path, repository), "utf8");
const guide = read("docs/azure-setup.md");
const templates = [
  ...readdirSync(new URL("deploy/", repository)).filter((file) => file.endsWith(".gotmpl")).map((file) => `deploy/${file}`),
  ...readdirSync(new URL("deploy/observability/", repository)).filter((file) => file.endsWith(".gotmpl")).map((file) => `deploy/observability/${file}`),
];
const variables = new Set(templates.flatMap((file) => [...read(file).matchAll(/\b(?:requiredEnv|env) "((?:AZURE|ENTRA|FOUNDRY|FRED)_[A-Z_]+)"/g)].map((match) => match[1] ?? "")));
const values = parse(read("deploy/helm/pricing-platform/values.yaml")) as {
  identity: { entra: Record<string, unknown> };
  traderAgent: { apiKeyName: string; model: string; refusalFallbackModel: string };
};
const vaultSecrets = [
  ...Object.values(values.identity.entra).flatMap((application) =>
    typeof application === "object" && application !== null && "clientSecretName" in application ? [String(application.clientSecretName)] : [],
  ),
  values.traderAgent.apiKeyName,
];

describe("guide to set up Azure", () => {
  it("names every variable the deployment reads", () => {
    assert.ok(variables.size > 10, `only ${variables.size} variables found in ${templates.join(", ")}`);
    assert.deepEqual([...variables].filter((variable) => !guide.includes(variable)), []);
  });

  it("names every secret the platform reads in the Key Vault", () => {
    assert.ok(vaultSecrets.length >= 5, vaultSecrets.join(", "));
    assert.deepEqual(vaultSecrets.filter((secret) => !guide.includes(`| \`${secret}\` |`)), []);
  });

  it("names the Claude deployments the assistant asks", () => {
    assert.deepEqual([values.traderAgent.model, values.traderAgent.refusalFallbackModel].filter((model) => !guide.includes(`\`${model}\``)), []);
  });
});
