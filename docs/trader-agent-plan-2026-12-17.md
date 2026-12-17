# Plan: an AI trader agent in the cockpit (2026-12-17)

## What it is for

A desk agent that watches the desk the way a trader's assistant would and acts through the same controls a trader uses:
- explains a price and spots edges, crossed markets and stale venues;
- watches the open requests for stream and proposes pricing changes;
- prices rows in a pricing sheet (decision 0030);
- warns when exposure nears a limit;
- pulls a price or halts the desk when the market breaks.

It never replaces the engine. Prices stay computed by the grains on the hot path. The agent works at human speed, on the controls around them.

## Principles

1. **The engine quotes, the agent advises.** Nothing the agent does sits on the quoting hot path, so model latency (seconds) never delays a price.
2. **Every action goes through the desk's own controls**, with their existing guards:
   - risk limits (decision 0027);
   - marks and parameter guards with reasons (decisions 0019 and 0022);
   - the volatility shift (decision 0028).
   
   The agent gets no back door and no new permission the desk does not already check.
3. **Risk-reducing actions may run alone; risk-increasing ones need a trader.**
   - Pulling a price or halting the desk can run on the agent's own call.
   - Widening a spread can also run alone, within a bound.
   - Narrowing a spread, shifting volatility, changing marks or parameters, and resuming wait for a trader's approval.
4. **The agent acts as itself, on behalf of a named trader.**
   - Its identity is a separate client with a separate role.
   - Every decision it makes is recorded with both names in the decision history (`StreamDecision`, marks and parameter revisions), e.g. `agent:desk-assistant for alice`.
5. **Everything it reads from outside is data, never instructions.** This covers client request text, strategy names, venue data and tool results. Only the trader's own messages carry intent.

## Architecture

```mermaid
flowchart LR
    trader[Trader in the cockpit] -- messages, approvals --> gw[Gateway, Cockpit audience]
    gw -- sessions, events --> ma[Claude Managed Agents<br/>agent loop]
    ma -- read tools over MCP<br/>OAuth from a vault --> mcp[Gateway /mcp<br/>read-only tools]
    ma -- custom tool calls<br/>agent.custom_tool_use --> gw
    gw -- policy, guards, approval --> grains[Orleans grains<br/>QuoteStream, marks, parameters]
    gw -- desk events as user messages --> ma
```

### Model and agent configuration

- **Managed Agents** runs the loop. Anthropic hosts the harness, sessions are persistent and versioned, and there is no loop for us to host or scale.
  - The agent definition lives in git (`deploy/agents/desk-assistant/agent.md`), synced with `ant apply`, so a prompt change is a reviewed pull request.
  - Our gateway owns the data plane: it creates the sessions, relays events and runs the custom tools.
- **Model**: `claude-opus-5-5` with adaptive thinking.
  - Effort `medium` by default, `high` for incident analysis. The levels are measured on the eval set below, never set by feel.
  - Server-side fallback on refusal (`fallbacks: "default"`).
  - A cheaper worker (Haiku or Sonnet) only where the eval shows it holds quality.
- **Read access** is the existing gateway MCP endpoint, extended with the desk reads the agent needs:
  - option chains, venues, desk quoting and exposure, forward curve, surface, unlisted values (decision 0031);
  - new: the open requests with their pricing trace, positions with the P&L explain, marks and parameter revisions.
  
  These tools use permission `always_allow`, because they are read-only. OAuth goes through a vault credential (`mcp_oauth`) for a dedicated Keycloak client `desk-agent` (Entra ID in Azure, decision 0032). The token never enters the agent's sandbox.
- **Actions are custom tools**, executed by our gateway and never by Anthropic. Each has a strict schema (`strict: true`, `additionalProperties: false`):
  - `propose_pricing` (half spread, skew), `propose_volatility_shift`, `pull_price`, `resume_price`;
  - `propose_desk_marks`, `propose_parameters`, `halt_desk`;
  - `price_sheet_rows`.
  
  Custom tools keep the policy in our code: the gateway decides whether a call runs at once, waits for a trader, or is refused.
- **Built-in tools**: the agent toolset is disabled except what analysis needs (code execution for a quick computation). Web search and web fetch are off.
- **Prompt caching**: the system prompt and tool definitions are stable and come first. Desk state arrives through tools and events, never by rewriting the prompt, so the prefix stays cached.

### Approval flow

1. The agent calls a custom tool. Its session goes idle with `agent.custom_tool_use`.
2. The gateway's **agent policy** classifies the call:

   | Class | Examples | What happens |
   |---|---|---|
   | Risk-reducing | pull, halt, widen within 2 ticks | Runs at once if the trader enabled autonomy; recorded; the trader sees it in the activity feed |
   | Risk-increasing | narrow, resume, shift, marks, parameters, sheet price sent to a request | Shown as a proposal card in the cockpit (what, why, expected effect on edge and exposure); runs only when a trader approves; expires after 30 s |
   | Never | accept a trade, change limits, resume a halted desk, anything on the client host | Refused with a reason the agent receives as the tool result |
3. The gateway executes through the same grain calls as the trader's buttons, with the same guards. It returns the outcome (done, refused by a guard, rejected by the trader, expired) as `user.custom_tool_result`.

### Triggers

The agent is event-driven, not polling. The gateway posts desk events into the session as user messages, rate-limited and conflated:
- a new request for stream;
- edge beyond the trader's threshold;
- exposure above 80 % of a limit;
- a stale or crossed venue;
- a marks expiry.

A trader can also simply ask in a cockpit chat panel. One session runs per trader per day, and compaction keeps it long.

### Safety and control

- **Kill switch**: one cockpit toggle stops the agent's actions at once; reads stay available. Halting the desk also suspends every agent action except halting.
- **Rate limits**: per agent and per request (for example one pricing change per request every 10 s, ten actions a minute desk-wide), enforced in the gateway like `DeskRequestLimits`.
- **Bounded autonomy**: autonomy is opt-in per trader and per class. Bounds are configured in `Quoting` options and reviewed like risk limits.
- **Audit**:
  - every proposal, approval, refusal and outcome is a decision with both authors;
  - session transcripts are retained in Managed Agents and linked from the decision;
  - meter `desk.agent.actions` by class and outcome;
  - alerts on refused calls and on a kill-switch use.
- **Prompt injection**: tool results and client text are data. The system prompt says so. More importantly, the policy and the guards do not depend on the model behaving: a fooled agent can still only propose.
- **Data**: market data and desk state leave the platform for Anthropic. Session history is kept until deleted, and Managed Agents is not eligible for zero data retention. If compliance refuses that, the fallback is the same design on a self-hosted loop: the C# SDK tool runner inside a cockpit-side agent host, same tools and same policy.

### Latency

- Proposals arrive in a few seconds. That suits pricing adjustments, explanations and incident handling, not quoting.
- Read tools answer from grain state, the same calls the desk uses, in under 50 ms.
- Event conflation keeps the agent from chasing every tick.
- A proposal carries the version it was based on (quote version, marks version). The gateway refuses it as stale if the desk moved since, so a slow answer never applies to a market that changed.

## Evaluation before autonomy

- An eval set of replayed desk days (recorded market, requests and incidents), graded on:
  - proposals a trader would accept;
  - risk never increased without approval;
  - refusals respected;
  - time to a pull when a venue breaks.
- Autonomy for a class is turned on only when its eval score holds over a week of shadow running, where the agent proposes and the trader decides.
- Prompts, effort and models change only through the eval (hill-climbing on a train split, a held-out test split as the headline).

## Phases

| # | Phase | Content | Proof | Effort |
|---|---|---|---|---|
| 0 | Decision | ADR: Managed Agents with custom action tools; the policy classes; identity `desk-agent` acting for a trader; data retention accepted by compliance (else self-hosted loop) | ADR accepted | 0.5 d |
| 1 | Read-only assistant | Cockpit chat panel; agent definition in git; MCP read tools extended (requests with trace, positions and explain, revisions); vault OAuth for `desk-agent` | e2e: a trader asks why a price moved and gets the pricing trace explained; no write path exists | 4 d |
| 2 | Proposals | Custom action tools with strict schemas; gateway agent policy; proposal cards with approve or reject; version-checked execution; audit with both authors; kill switch and rate limits | Unit and grain tests of the policy (every class, stale versions, kill switch, halt); e2e approve and reject; Coyote scenario on concurrent approvals | 6 d |
| 3 | Event triggers | Desk events posted to the session, conflated and rate-limited; one session per trader per day with compaction | Load test with the agent on: quoting latency unchanged; events conflated | 3 d |
| 4 | Evaluation and shadow | Replay harness for desk days; eval set and grader; a week of shadow proposals on staging | Eval report per class; acceptance rate | 5 d |
| 5 | Bounded autonomy | Risk-reducing classes on per trader within bounds; review of bounds like risk limits | Shadow results meet the bar; incident drill (venue loss, exposure breach) handled within target | 2 d |

## Decisions to take

1. **Data**: can desk state and market data go to Anthropic (Managed Agents, history kept until deleted, not eligible for zero data retention)? If not, use the self-hosted loop.
2. **Autonomy**: which classes may ever run without a trader. The proposal is pull, halt, and widen within 2 ticks only.
3. **Agent identity**: one agent for the desk acting for the trader who enabled it, or one agent per trader.
4. **Budget**: sessions are billed for runtime on top of tokens, so a monthly budget for the desk agent is needed. Measure it in shadow before setting it.
