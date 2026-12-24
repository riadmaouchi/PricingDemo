# 0032 — Azure target: AKS declared like the workstation, managed data, feeders on premises

**Context.** Staging and production render but run nowhere (audit 2026-12-03, I9). The target is Azure, with the market data feeders kept on premises next to the venue links. The workstation already shows the delivery model: the cluster is declared with Cluster API, Argo CD renders the Helmfile, External Secrets generates the secrets in the cluster, and every replica is active. The user delegated the choices on 17 December 2026: the best of the leading platforms and of modern, resilient, fast architectures.

**Decision.**

| Concern | Choice | Why |
|---|---|---|
| Cluster | AKS declared with **Cluster API Provider Azure** (`AzureASOManagedCluster`, AKS managed control plane), Azure CNI overlay with Cilium dataplane, three availability zones, system pool plus a user pool per workload class (pricing, edge) | The workstation is already Cluster API: one declaration model from laptop to production. A managed control plane removes the work the workstation does on its own API server. Cilium gives the network policies the chart already writes. |
| Azure resources | **Azure Service Operator v2** manifests, delivered by Argo CD from `deploy/azure/` | Every resource is a Kubernetes object in git, rendered and checked like the chart (helm-unittest, Trivy config scan, two identical renders). No state file to keep, and drift is reconciled. |
| Messaging | **Event Hubs Premium**, through the Kafka endpoint the platform already speaks (decision 0014), zone redundant | Compaction for `LatestValueOnly` needs Premium. The transport passes the contract today. |
| PostgreSQL | **Azure Database for PostgreSQL Flexible Server**, zone-redundant high availability, PgBouncer built in, one server per environment with one database per service, private endpoint | The operator-run CloudNativePG stays on the workstation. In Azure, a managed server removes backup, failover and patching work while keeping schemas, roles and expand/contract migrations unchanged. |
| Valkey | **Azure Managed Redis** (Balanced), zone redundant, two instances: `orleans-clustering` and `desk-state` (persistence on), private endpoint | Keeps the separation decided for membership and durable desk state. Orleans and the journal already use the Redis protocol. |
| Secrets | **Key Vault** read by External Secrets through **workload identity** | No secret in git or in the chart, and nothing to rotate by hand. Generated passwords keep the `CreatedOnce` model. |
| Identity | **Entra ID** for traders (workforce tenant, desk roles as app roles) and **Entra External ID** for clients, both reached through standard OIDC by the gateway; Keycloak stays the development identity provider | One standard protocol: the gateway already does OIDC, so the change is configuration (authority, claims mapping of `desk_roles`). Conditional access, MFA and joiners and leavers come from the company directory. |
| Edge | **Azure Front Door Premium** with WAF and Private Link to the AKS Gateway API ingress (Envoy Gateway); `client.` and `desk.` hosts (decision 0030) | A global entry point with TLS, WAF rules and DDoS protection; nothing public on the cluster. |
| On-premises feeders | Feeder pairs stay on premises with the deduplicating edge on (decision 0013) and publish to Event Hubs over **ExpressRoute** (site-to-site VPN for staging) with a private endpoint | Venue latency stays on premises; one crossing of the link per round, already measured at half the messages. |
| Observability | **Azure Monitor managed Prometheus** and **Azure Managed Grafana** (the platform dashboards ConfigMap imported), Application Insights for traces through the OpenTelemetry collector, Log Analytics for logs | No monitoring stack to run in the cluster, and the alert rules of the chart are reused as Prometheus rule groups. |
| Images | GHCR as today, signed and attested; Kyverno verifies signatures in AKS | Unchanged supply chain. |
| Environments | `staging` in one region, three zones; `production` in two paired regions, active-active for stateless services, data services zone redundant in the primary region with geo-replicated backups | Every replica active, as the platform requires. Cross-region writes stay out of scope until a measured need. |

**Consequences.**
- `deploy/azure/` holds the Cluster API and Azure Service Operator manifests per environment, rendered and checked in CI like the rest. A first apply needs a subscription, an identity for the management cluster and the network ranges from the owner.
- The chart gains an `azure` profile: external PostgreSQL and Redis endpoints instead of CloudNativePG and in-cluster Valkey, Entra OIDC settings, Front Door health probes. The workstation profile is unchanged.
- Costs that need the owner's approval:
  - Event Hubs Premium (processing units);
  - zone-redundant Flexible Server;
  - two Managed Redis instances;
  - Front Door Premium;
  - ExpressRoute.

**Amended on 23 December 2026.** The maintainer asked to write the Azure target now, with variables for the identifiers, and to test it once a subscription exists.
- The resources are a chart, `deploy/helm/azure-foundations`, rather than plain manifests in `deploy/azure/`: names and sizes differ per environment, and the chart tooling (helm-unittest, kubeconform, Helmfile) already exists.
- The market history stays on CloudNativePG inside AKS with our TimescaleDB image. Its hypertables are compressed, a feature of the TimescaleDB community licence, and Flexible Server is reported to offer the Apache 2.0 edition only (a Microsoft Q&A answer of November 2025, to confirm on a real server). The four other databases go to Flexible Server.
- PostgreSQL is version 18, the newest the operator offers.
- The platform chart takes its PostgreSQL, Redis and Event Hubs from outside the cluster (`postgres.managedServer`, `connectionSecret`); Keycloak stays the identity provider until Entra ID is set up.
- The network, the AKS cluster and the identity of the operator are a second chart, `deploy/helm/azure-cluster`, applied from the management cluster: the foundations run inside AKS, so what AKS stands on cannot be theirs.
- One user node pool (`trading`) rather than one per workload class, until a measure shows that pricing and edge disturb each other.
- To check on the first cluster: the ambient mesh (`meshMutualTls`) next to the Cilium that AKS manages.
- Front Door has no health probe, unlike what was planned above: each host has a single origin, so a probe could send its traffic nowhere else and would only add load from every edge location.
- The identity of the cluster may manage the network of the whole resource group, not only of the virtual network: it creates the Private Link Service there.
- Grafana stays in the cluster: Azure Service Operator 2.23 declares no Azure Managed Grafana, and a resource created by hand would escape git. Prometheus stays with it, evaluates the alert rules of the chart unchanged, and writes its samples to the Azure Monitor workspace.
- The feeders on premises publish straight to Event Hubs, with the edge of decision 0013 off. The edge needs a broker on premises and something to relay it to Azure, and sharing feeds needs the instruments, a token and a Valkey: none is worth running before the link is measured. The cost is two copies of each change on the link instead of one; pricing already drops the second.
- The link is a VPN gateway with two active instances. Its connection and the description of the premises are created with `az`, since Azure Service Operator 2.23 offers neither. ExpressRoute is not written: its circuit is ordered from a provider first.
- Entra ID replaces Keycloak with `entraId: true`. The applications are registered by hand, once per tenant: they belong to the directory of the company and outlive the platform. Their secrets are the only ones typed by a person, into Key Vault.
