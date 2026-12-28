# Setting up Azure

Where each identifier and each key goes, in the order to do it. What every setting does is in [Configuration](configuration.md#azure-foundations); why Azure is built this way is in [decision 0032](decisions/0032-azure-target-aks-declared-like-the-workstation.md).

**Never tried yet.** Everything here is rendered and checked in CI, and has never been applied to a subscription. Expect to correct a step on the first run, and check the prices first: Event Hubs Premium, the zone-redundant PostgreSQL server, the two Managed Redis, Front Door Premium and the VPN gateway are billed as long as they exist.

## Three places, never mixed

| What | Where | Who writes it |
|---|---|---|
| Identifiers (tenant, subscription, application ids, region). None is a secret | `.local/azure.env`, ignored by git, read when Helmfile renders | You |
| Keys given by someone else (Entra ID applications, Foundry) | Azure Key Vault, under the exact names [below](#5-fill-the-key-vault) | You, once |
| Keys of the platform's own resources (Event Hubs, Redis, PostgreSQL, sign-in between services) | Kubernetes secrets | The platform: nothing to do |

A key never goes into a values file, into `.local/azure.env` nor into git.

## Names used everywhere

`NAME` is `pricing-<first 5 letters of the environment>-<AZURE_NAME_SUFFIX>`: with the suffix `ab12`, staging is `pricing-stagi-ab12`. It names the resource group, the cluster and the Key Vault (`https://<NAME>.vault.azure.net`).

## 1. Write the identifiers

Create `.local/azure.env`. A missing variable stops the render and is named in the error.

```bash
# subscription
AZURE_SUBSCRIPTION_ID=
AZURE_TENANT_ID=
AZURE_LOCATION=francecentral
AZURE_NAME_SUFFIX=ab12

# cluster
AZURE_KUBERNETES_VERSION=v1.x.y
AZURE_API_SERVER_AUTHORIZED_RANGES=203.0.113.10/32
AZURE_ADMINISTRATORS_GROUP_ID=

# known once the cluster exists (step 3)
AZURE_CLIENT_ID=
AZURE_CLUSTER_OIDC_ISSUER=

# sign-in with Entra ID (step 4)
ENTRA_DESK_APPLICATION_ID=
ENTRA_PRICING_ENGINE_APPLICATION_ID=
ENTRA_QUOTING_BACKTESTER_APPLICATION_ID=
ENTRA_TOKEN_LEDGER_APPLICATION_ID=
ENTRA_CLIENTS_TENANT_ID=
ENTRA_CLIENTS_TENANT_NAME=
ENTRA_CLIENTS_APPLICATION_ID=
ENTRA_CLIENTS_ISSUER=

# desk assistant (step 6)
FOUNDRY_RESOURCE=
FOUNDRY_CLIENT_ID=

# monitoring, known after the first deployment (step 8)
AZURE_METRICS_INGESTION_URL=
AZURE_METRICS_WRITER_CLIENT_ID=
```

Load it in every shell that runs one of the commands below:

```bash
set -a; source .local/azure.env; set +a
NAME="pricing-stagi-$AZURE_NAME_SUFFIX"
```

| To find | Command |
|---|---|
| `AZURE_SUBSCRIPTION_ID`, `AZURE_TENANT_ID` | `az account show --query "{subscription:id, tenant:tenantId}"` |
| `AZURE_KUBERNETES_VERSION` | `az aks get-versions --location "$AZURE_LOCATION" --output table`, written with a leading `v` |
| `AZURE_ADMINISTRATORS_GROUP_ID` | `az ad group show --group "<group>" --query id` |

## 2. Choose what to turn on

In `deploy/environments/staging.yaml`, start with the first line alone and add the others one at a time:

```yaml
azureFoundations: true
azureMonitoring: true
azureFrontDoor: true
entraId: true
azurePremisesLink: true
components:
  traderAgent: true
```

| Switch | Needs |
|---|---|
| `azureFoundations` | Steps 1 and 3 |
| `entraId` | Steps 4 and 5; without it Keycloak stays the identity provider |
| `components.traderAgent` | Step 6 |
| `azureFrontDoor` | [Three manual steps](configuration.md#front-door) and a certificate from a public authority |
| `azureMonitoring` | Step 8 |
| `azurePremisesLink` | [The VPN device of the premises](configuration.md#feeders-on-premises) |

`components` already exists in that file: add `traderAgent` to it.

## 3. Create the cluster

From a management cluster (`clusterctl init --infrastructure azure`), the Azure operator needs a service principal allowed to create the resource group and to assign roles. Write `AZURE_SUBSCRIPTION_ID`, `AZURE_TENANT_ID`, `AZURE_CLIENT_ID` and `AZURE_CLIENT_SECRET` of that principal in `.local/aso-credential.env`; this `AZURE_CLIENT_ID` is not the one of step 1.

```bash
kubectl create namespace pricing-clusters
kubectl create secret generic aso-credential --namespace pricing-clusters --from-env-file=.local/aso-credential.env
helmfile --file deploy/azure-cluster.helmfile.yaml.gotmpl --environment staging apply
```

Delete `.local/aso-credential.env` afterwards. Once the cluster runs, read the two variables left empty and write them in `.local/azure.env`:

```bash
kubectl get configmap "$NAME-platform-operator" --namespace pricing-clusters --output jsonpath='{.data.client-id}'
kubectl get configmap "$NAME-oidc-issuer" --namespace pricing-clusters --output jsonpath='{.data.issuer}'
```

The first is `AZURE_CLIENT_ID`, the second `AZURE_CLUSTER_OIDC_ISSUER`. Then point `kubectl` at the new cluster (`az aks get-credentials --resource-group "$NAME" --name "$NAME"`) and create what the platform stands on, the Key Vault among it:

```bash
helmfile --file deploy/helmfile.yaml.gotmpl --environment staging --selector name=azure-foundations apply --include-transitive-needs
```

## 4. Register the applications in Entra ID

By hand, once per tenant: [what each application declares](configuration.md#sign-in-with-entra-id) (redirect address, roles, scopes). Write their ids in `.local/azure.env`, and keep the client secret of each for the next step.

Give the traders the app role `trader`, and a client the app role `client`: someone without a role signs in and sees nothing.

## 5. Fill the Key Vault

| Secret name | Content | Needed with |
|---|---|---|
| `entra-desk-client-secret` | Client secret of the desk application | `entraId` |
| `entra-pricing-engine-client-secret` | Client secret of the pricing engine application | `entraId` |
| `entra-quoting-backtester-client-secret` | Client secret of the backtester application | `entraId` |
| `entra-token-ledger-client-secret` | Client secret of the token ledger application | `entraId` |
| `entra-clients-client-secret` | Client secret of the clients application | `entraId` with the client site |
| `entra-market-data-feeder-client-secret` | Client secret of the feeder application | `entraId` with feeders that share their feeds |
| `foundry-api-key` | Key of the Foundry resource | `components.traderAgent` without a managed identity |
| `fred-api-key` | Free key of FRED, for the dates of inflation and employment | Optional: write it, then set `FRED_KEY_VAULT_SECRET=fred-api-key` in `.local/azure.env` |

Give yourself the right to write in the vault (the platform may only read it):

```bash
az role assignment create --role "Key Vault Secrets Officer" \
  --assignee "$(az ad signed-in-user show --query id --output tsv)" \
  --scope "$(az keyvault show --name "$NAME" --query id --output tsv)"
```

The vault answers only inside the private network, so write from a temporary pod of the cluster:

```bash
kubectl run vault-writer --namespace default --rm --stdin --tty --restart=Never --image=mcr.microsoft.com/azure-cli -- bash
```

In that pod, sign in and write each secret; `read -rs` keeps the value out of the screen and of the history:

```bash
az login --use-device-code
VAULT=pricing-stagi-ab12
read -rs VALUE && az keyvault secret set --vault-name "$VAULT" --name entra-desk-client-secret --value "$VALUE" --output none
```

External Secrets copies them into the cluster through the store `azure-key-vault`, at once for a new secret and every hour after that. To check, without showing any value:

```bash
kubectl get secretstore,externalsecret --namespace pricing
```

Each line must read `Ready: True`. `SecretSyncedError` names the secret missing from the vault.

## 6. Prepare Foundry for the desk assistant

Skip this step to leave the assistant off. It bills every question; before the first one, confirm the data processing terms of the deployment ([plan of the assistant](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/trader-agent-plan-2026-12-17.md)).

1. Create a Microsoft Foundry resource and write its name in `FOUNDRY_RESOURCE` (`https://<name>.services.ai.azure.com`).
2. Deploy two Claude models **hosted on Azure**, named exactly `claude-opus-5-5` and `claude-opus-4-8` (the second answers when the first declines). Other names go in the chart values `traderAgent.model` and `traderAgent.refusalFallbackModel`.
3. Choose one way to sign in:

| Way | What to do |
|---|---|
| Key | Write it in the vault as `foundry-api-key` and leave `FOUNDRY_CLIENT_ID` empty |
| Managed identity, no key to keep | Run the commands below and write the client id in `FOUNDRY_CLIENT_ID` |

```bash
az identity create --resource-group "$NAME" --name "$NAME-trader-agent"
az identity federated-credential create --resource-group "$NAME" --identity-name "$NAME-trader-agent" --name trader-agent \
  --issuer "$AZURE_CLUSTER_OIDC_ISSUER" --subject system:serviceaccount:pricing:trader-agent-api --audiences api://AzureADTokenExchange
az role assignment create --role "Cognitive Services User" --assignee-principal-type ServicePrincipal \
  --assignee-object-id "$(az identity show --resource-group "$NAME" --name "$NAME-trader-agent" --query principalId --output tsv)" \
  --scope "$(az cognitiveservices account list --query "[?name=='$FOUNDRY_RESOURCE'].id" --output tsv)"
az identity show --resource-group "$NAME" --name "$NAME-trader-agent" --query clientId --output tsv
```

[Owner and Contributor do not allow a call with an identity](https://learn.microsoft.com/azure/foundry/foundry-models/how-to/configure-entra-id): the role on the Foundry resource is needed even for an administrator.

Without a Key Vault (another cluster, a test), create the secret by hand and name it in `FOUNDRY_CREDENTIALS_SECRET`; its key is `api-key`.

### Ask the evaluation questions first

Before a trader sees the assistant, ask the deployment the 16 questions of `tests/TraderAgent.Evaluation.Tests`. **This is billed.** It never runs in CI nor with the other tests, and refuses to start without the most tokens it may spend; it starts no call beyond that number, the last one started may go over it.

```bash
export TRADER_AGENT_EVALUATION_RESOURCE=<name of the Foundry resource>
export TRADER_AGENT_EVALUATION_MOST_TOKENS=<most tokens to spend>
export TRADER_AGENT_EVALUATION_REPORT=$PWD/.local/assistant-evaluation.md
dotnet test tests/TraderAgent.Evaluation.Tests -- --explicit only
```

`TRADER_AGENT_EVALUATION_API_KEY` signs in with a key instead of your Azure identity, `TRADER_AGENT_EVALUATION_MODEL` names another deployment, and `TRADER_AGENT_EVALUATION_ANSWERS_PER_SITUATION` repeats each question, since a model does not answer twice the same way. The report gives the share of each quality met, the situations held out apart, the tokens per answer and what each wrong answer missed. The run fails only when the model did not answer or the tokens ran out: a missed expectation is a result to read.

## 7. Check, then deploy

Render first: nothing is sent to Azure, and any missing variable is named.

```bash
helmfile --file deploy/helmfile.yaml.gotmpl --environment staging template > .local/azure-render.yaml
```

Staging and production are delivered by Argo CD from rendered manifests: render in a shell that has loaded `.local/azure.env`. Then follow [Operations](operations.md) to read the state of the platform.

## 8. After the first deployment

With `azureMonitoring`, read the values Azure has just given, [build the ingestion address](configuration.md#azure-monitoring), write both `AZURE_METRICS_*` variables and deploy again:

```bash
kubectl get configmap azure-metrics-endpoint azure-metrics-rule azure-metrics-writer --namespace monitoring --output yaml
```

## Replacing a key

1. Create the new key at its source (Entra ID and Foundry both keep two at once).
2. Write it in the vault under the same name (step 5).
3. Wait for the hourly copy, or force it: `kubectl annotate externalsecret <name> --namespace pricing force-sync="$(date +%s)" --overwrite`.
4. Restart the service that reads it: `kubectl rollout restart deployment/<service> --namespace pricing`.
5. Delete the old key.

| Key | Kubernetes secret (`externalsecret`) | Service to restart |
|---|---|---|
| `entra-desk-client-secret` | `pricing-platform-oidc-clients` | `gateway` |
| `entra-pricing-engine-client-secret` | `pricing-platform-oidc-clients` | `pricing-silo` |
| `entra-quoting-backtester-client-secret` | `pricing-platform-quoting-backtester-identity` | `quoting-backtester` |
| `entra-token-ledger-client-secret` | `pricing-platform-token-ledger-identity` | `token-ledger-api` |
| `entra-clients-client-secret` | `pricing-platform-client-site-identity` | `gateway-client` |
| `entra-market-data-feeder-client-secret` | `pricing-platform-market-data-feeder-identity` | `market-data-feeder` (a StatefulSet) |
| `foundry-api-key` | `pricing-platform-trader-agent-foundry` | `trader-agent-api` |
| `fred-api-key` | `pricing-platform-market-news-fred` | `market-news-api` |

## When it does not work

| Symptom | Look at |
|---|---|
| The render stops on ``required env var `…` is not set`` | That line of `.local/azure.env`, and whether this shell loaded it |
| `Forbidden` when writing in the vault from your machine | The vault is closed to the internet: write from the cluster (step 5) |
| `externalsecret` not ready | Its name in the vault, letter for letter; then `kubectl describe externalsecret <name> --namespace pricing` |
| Every sign-in is refused | A scope missing from the desk application, `market-history.read`, `trader-agent.ask`, `market-news.read`, `token-ledger.read`, `token-ledger.move` and `backtests.run` among them |
| The cockpit does not show the assistant | `components.traderAgent`, the `trader` role of the person, then the logs of `trader-agent-api` |
| The assistant answers "The model does not answer." | The logs of `trader-agent-api`: a 401 is the key, a 403 the role, a 404 the name of the deployment |
