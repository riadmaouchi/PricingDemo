# 0033 — One trader agent per trader, run in our own host

**Context.** The plan of 17 December 2026 ([trader-agent-plan-2026-12-17](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/trader-agent-plan-2026-12-17.md)) proposes an AI agent in the cockpit. It reads the desk and acts through the same controls as a trader. The owner decided its four open questions the same day.

**Decision.**
- **No data stored at Anthropic.**
  - The agent loop runs in our own .NET agent host in the cluster, with several active replicas and conversations in `desk-state` for 30 days.
  - The model is a Claude deployment of Microsoft Foundry hosted on Azure, in the platform's subscription and region (decision 0032).
  - Managed Agents is not used.
  - The data processing terms of that deployment are confirmed before the first call.
- **One agent per trader.** Each agent has its own identity, conversation, limits and settings, and acts only with its trader's rights.
- **Every policy is a setting.** Each action is `off`, `propose`, `bounded` or `auto` per trader, within a ceiling set by the desk:
  - `auto` is reserved for pulling a price and halting the desk;
  - accepting trades, changing limits and resuming a halted desk are never offered to the agent.
  
  Rate limits, the approval timeout, triggers, the effort per task and the daily token ceiling are settings too, revised with their author.
- **The engine quotes, the agent advises.** The agent is never on the quoting hot path. Its actions are:
  - checked against the version they were based on;
  - audited with both authors;
  - limited in rate;
  - behind a kill switch.
- **Cost is measured before it is spent.** No hosted model is free, and no Claude subscription covers application calls. The agent stays off until a shadow week has measured the cost per trader under a hard token ceiling; the desk then sets the budget.

**Consequences.**
- A new service (the agent host) with its own composition tests, Coyote scenario on concurrent approvals, and helm-unittest cases.
- Calls are billed through Azure per token.
- The tools run in process with the trader's permissions, so no MCP endpoint is exposed outside the cluster.
