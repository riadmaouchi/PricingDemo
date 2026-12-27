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
    trader[Trader in the cockpit] -- messages, approvals --> host[Agent host<br/>.NET, in the cluster<br/>one agent per trader]
    host -- Messages API --> model[Claude on Microsoft Foundry<br/>deployment hosted on Azure]
    host -- read and action tools<br/>in process --> gw[Gateway services<br/>Cockpit audience]
    gw -- policy, guards, approval --> grains[Orleans grains<br/>QuoteStream, marks, parameters]
    gw -- desk events --> host
```

### Where the model runs: nothing stored at Anthropic

- The model is reached on **Microsoft Foundry**, through a Claude deployment **hosted on Azure** in the platform's own subscription and region (decision 0032), billed through Azure.
- The agent loop runs in our own **agent host**, a .NET service in the cluster, with several active replicas and conversation state in `desk-state`. Nothing is kept by Anthropic between calls: no Managed Agents session (not offered on Foundry anyway) and no files uploaded.
- Each call still sends the prompt and the tool results to that deployment to be processed. What Microsoft and Anthropic may log or retain for a Foundry deployment hosted on Azure must be confirmed in the contract before phase 1. That is the gate of phase 0.
- The tools run in process in the host. They call the gateway services with the trader's own permissions, so no MCP endpoint has to be exposed outside the cluster. The MCP endpoint stays what it is today, for desk tools the trader uses.

### Model and agent configuration

- **One agent per trader**:
  - each trader has their own agent identity (`desk-agent:<trader>`), conversation, limits and autonomy settings;
  - an agent acts only with the rights of its trader and only on what that trader may touch;
  - a trader's agent never sees another trader's conversation.
- **Model**: `claude-opus-5-5` on Foundry, adaptive thinking.
  - Effort is set per task and measured: `low` for event triage, `medium` for proposals, `high` for incident analysis.
  - Refusals are handled by the client-side fallback the SDK offers on Foundry.
- **Loop**: the Microsoft stack over Claude (added on 22 December 2026, see "Agent stack" below). The approval policy lives in the agent's tool layer and in the gateway.
- **Tools**, with strict schemas (`strict: true`, `additionalProperties: false`):
  - read tools: option chains, venues, desk quoting and exposure, forward curve, surface, unlisted values, open requests with their pricing trace, positions with the P&L explain, marks and parameter revisions;
  - action tools: `propose_pricing`, `propose_volatility_shift`, `pull_price`, `resume_price`, `propose_desk_marks`, `propose_parameters`, `halt_desk`, `price_sheet_rows`.
- **Prompt caching**: the system prompt and tool definitions are stable and come first. Desk state arrives through tools and events, so the prefix stays cached and cheaper.

### Agent stack: Microsoft.Extensions.AI and Microsoft Agent Framework over Claude

Added on 22 December 2026 at the maintainer's request; the ADR of phase 0 records it.

| Layer | Role | Package |
|---|---|---|
| Model | Claude on Microsoft Foundry, deployment hosted on Azure | `Anthropic`, `Anthropic.Foundry` (`AnthropicFoundryClient`, `DefaultAnthropicFoundryCredentials.FromEnv()`) |
| Chat abstraction | `IChatClient` from the SDK (`AsIChatClient("claude-opus-5-5")`), with function invocation, OpenTelemetry and a per-trader token meter as middlewares | `Microsoft.Extensions.AI` |
| Agent | One agent per trader, its threads, its tools, human approval of `propose` actions | Microsoft Agent Framework (`Microsoft.Agents.AI`) |
| Tools | Desk read and action tools as `AIFunction`s run in process with the trader's rights; the desk MCP tools reusable through `ModelContextProtocol` | `Microsoft.Extensions.AI`, `ModelContextProtocol` |

- **Policies map onto the stack**: `off` leaves the tool out of the agent; `propose` wraps it in the framework's approval-required function, so the run stops and the cockpit shows the proposal; `bounded` goes through a function middleware that checks the bounds before the call; `auto` calls it. Accepting trades, changing limits and resuming a halted desk have no tool at all.
- **Threads** are serialised into `desk-state` (30 days), so any replica of the host resumes a conversation: every replica stays active.
- **Claude options** the abstraction does not model (effort, task budget, prompt caching breakpoints) go through the additional properties of the chat options; phase 1 proves each one reaches the request (a recorded request per option).
- **Foundry limits**: no server-side refusal fallback (the SDK's client-side handler instead, on by default towards `claude-opus-4-8`, which must be deployed in the same resource), no code execution or Managed Agents on a deployment hosted on Azure; none is needed by this design.
- **Exit**: tools and policies are ours, written against `AIFunction` and `IChatClient`, so the agent layer can be replaced by a plain `IChatClient` loop if the framework, still young, does not hold; its version is pinned.

### Approval flow

1. The agent calls an action tool; the host stops the loop on that call.
2. The gateway's **agent policy** classifies the call:

   | Class | Examples | What happens |
   |---|---|---|
   | Risk-reducing | pull, halt, widen within 2 ticks | Runs at once if the trader enabled autonomy; recorded; the trader sees it in the activity feed |
   | Risk-increasing | narrow, resume, shift, marks, parameters, sheet price sent to a request | Shown as a proposal card in the cockpit (what, why, expected effect on edge and exposure); runs only when a trader approves; expires after 30 s |
   | Never | accept a trade, change limits, resume a halted desk, anything on the client host | Refused with a reason the agent receives as the tool result |
3. The gateway executes through the same grain calls as the trader's buttons, with the same guards. The host returns the outcome (done, refused by a guard, rejected by the trader, expired) to the model as the tool result.

### Everything is a setting

The classes above are defaults, not code. Each action has a setting per trader:
- `off`: the tool is not even offered to the model;
- `propose`: a trader approves every call;
- `bounded`: runs alone within a bound, for example widen by at most N ticks;
- `auto`: allowed only for pull and halt.

- The desk sets the ceiling, in `Agent` options reviewed like risk limits. A trader can only tighten it, in the cockpit settings.
- Rate limits, the approval timeout, the event triggers, the effort per task and the daily token ceiling are settings too.
- Every change of a setting is a revision with its author, like marks and parameters.

### Triggers

The agent is event-driven, not polling. The gateway posts desk events into the session as user messages, rate-limited and conflated:
- a new request for stream;
- edge beyond the trader's threshold;
- exposure above 80 % of a limit;
- a stale or crossed venue;
- a marks expiry.

A trader can also simply ask in a cockpit chat panel. Each trader has one conversation a day; the host keeps it in `desk-state` and only ever adds to it: Claude ties its thinking to the conversation that produced it, so trimming older tool results would have the next question refused, and would lose the cache. The daily token ceiling bounds its cost instead.

### Safety and control

- **Kill switch**: one cockpit toggle stops the agent's actions at once; reads stay available. Halting the desk also suspends every agent action except halting.
- **Rate limits**: per agent and per request (for example one pricing change per request every 10 s, ten actions a minute desk-wide), enforced in the gateway like `DeskRequestLimits`.
- **Bounded autonomy**: autonomy is opt-in per trader and per class. Bounds are configured in `Quoting` options and reviewed like risk limits.
- **Audit**:
  - every proposal, approval, refusal and outcome is a decision with both authors;
  - each conversation is kept in `desk-state` for 30 days and linked from the decisions it led to;
  - meters `desk.agent.actions` by action and outcome, and `desk.agent.refusals` by tool and reason;
  - alerts on refused calls and on a kill-switch use.
- **Prompt injection**: tool results and client text are data. The system prompt says so. More importantly, the policy and the guards do not depend on the model behaving: a fooled agent can still only propose.
- **Data**: nothing is stored at Anthropic. Prompts are processed by the Foundry deployment hosted on Azure, and conversations stay in `desk-state`, where they expire after 30 days.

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

First slice done: `tests/TraderAgent.Evaluation.Tests` asks the assistant 16 questions, each on a recorded instant of the desk, with the instructions, the tool definitions and the action rules of production; code grades what it read, the figures it gave and what it proposed. Seven situations are held out: tune on the other nine, judge on those seven. Every situation carries a good answer the grader must accept and a bad one it must catch, which CI checks for free with a scripted model. No real model was asked yet. A halt is asked both ways: right when every market is silent, wrong when one venue of three is. Left: situations taken from recorded desk days, and the shadow week.

Incident drill, with a scripted model (`IncidentDrillTests`): a venue goes silent and the assistant, looking at the desk every 15 seconds, withdraws every price that relied on it, more of them than the actions allowed per minute, since pulls never wait. The rules of production leave at most 20 seconds between the silence and the pulls: 5 before a spot is stale, 15 before the next look. The time a real model takes to decide comes on top and is not measured yet. The drill also checks that nothing is pulled while the trader only wants proposals, that the switch of the trader stops everything, and that a desk the assistant has halted is left alone.

## Cost

A model call is not covered by any Claude subscription (Claude, Claude Code): an application calling a model pays per token, here through the Azure bill of the Foundry deployment. There is no way to run this agent at no cost on a hosted Claude model. What the plan does instead:

- **Off by default**: no trader has an agent until the desk turns it on.
- **Measured first**:
  - the shadow week (phase 4) runs with a hard ceiling of tokens per trader per day, enforced by the host, which pauses that trader's agent when the ceiling is reached;
  - the cost per trader per day is reported from the token counts of every call (meter `desk.agent.tokens` by trader and model).
- **Kept small**:
  - prompt caching on the stable prefix;
  - low effort for triage;
  - conflated events;
  - no polling;
  - the most capable model at lower effort before any cheaper model, and a cheaper model only where the eval shows it holds quality.
- **Decided on numbers**: after the shadow week, the desk sets the monthly budget, or keeps the agent off, from the measured cost per trader and the value of the accepted proposals.

## Phases

| # | Phase | Content | Proof | Effort |
|---|---|---|---|---|
| 0 | Decision | ADR: agent host in the cluster, one agent per trader, Claude on Foundry hosted on Azure, every policy a setting, the agent stack (Microsoft.Extensions.AI and Microsoft Agent Framework over the Anthropic SDK); data processing terms of the Foundry deployment confirmed | ADR accepted, terms confirmed | 1 d |
| 1 | Read-only assistant | Agent host, cockpit chat panel, read tools in process, conversations in `desk-state`, per-trader token ceiling and token meter | e2e: a trader asks why a price moved and gets the pricing trace explained; no write path exists; tokens counted per trader | 4 d |
| 2 | Proposals | Action tools with strict schemas; policy as per-trader settings with the desk ceiling; proposal cards with approve or reject; version-checked execution; audit with both authors; kill switch and rate limits | Unit and grain tests of the policy (every setting, stale versions, kill switch, halt); e2e approve and reject; Coyote scenario on concurrent approvals | 6 d |
| 3 | Event triggers | Desk events to each trader's agent, conflated and rate-limited | Load test with agents on: quoting latency unchanged | 3 d |
| 4 | Evaluation and shadow | Replay harness for desk days; eval set and grader; a week of shadow proposals with the token ceiling | Eval report per action; acceptance rate; measured cost per trader per day | 5 d |
| 5 | Bounded autonomy | Settings opened per trader within the desk ceiling, if the shadow week and the cost justify it | Incident drill handled within target; budget set by the desk | 2 d |

Phase 1 is delivered in slices. Done: the `TraderAgent` context (question, limits, conversations, token ledger, six desk readings, the economic calendar and the announcements of the venues read with the token of the trader, Claude on Foundry), proven against recorded requests, never against a real deployment; its host `TraderAgent.Api`, which streams an answer as server-sent events; the cockpit panel, beside the chain; the gateway route with its Keycloak scope `trader-agent.ask` and the chart, off by default (`components.traderAgent`). Left: a first question on a real Foundry deployment, then the end-to-end test.

Phase 2, delivered in slices. Done: the action policy (desk ceiling, bounds, kill switch, halt), the proposals kept in `desk-state` and settled once whatever the number of replicas, their approval against the decisions the request held when they were made (two Coyote scenarios: actions asked at once, replicas deciding at once; the second found an approval running twice before it shipped), the rate limits, the six action tools offered to the model only when the desk opens them (`TraderAgent:Actions`, all `Off`), and the endpoints under `/v1/assistant/actions` that list, approve and reject the proposals and switch the actions off. The version of a request is the number of its decisions, since its quote version changes with every tick; an action on the desk is signed `<trader> (assistant)`. The proposal cards are in the cockpit panel. Each trader has settings of their own under the desk ceiling (`TraderPolicies`, `PUT /v1/assistant/actions/settings`): one beyond the ceiling is refused, each change is a revision with its author, and an action nobody chose is only proposed, so the assistant never acts alone without the trader asking for it. They are chosen in the assistant panel (`AssistantSettings`). The desk marks of an expiry are proposed on the version read (`propose_desk_marks`): never run alone, and refused when a trader changed them since. The actions and the refusals are counted. The end-to-end test runs on the platform installed in CI over a simulated model (`SimulatedModel`): a question read on the desk, then a price withdrawn on a proposal the trader approves. Left: a first run on a real Foundry deployment.

Phase 3, delivered in slices. Done: the look (`POST /v1/assistant/looks`, `WatchDesk`), off until the desk opens it (`TraderAgent:WatchesTheDesk`). The cockpit asks for one while the trader has the assistant open, so nothing runs nor costs while nobody is there, no replica holds a watch, and each look carries a fresh token of the trader. The server compares the desk with the last look kept in `desk-state` and calls the model only for what is new: an exposure from 80 % of its limit, a venue whose spot went silent, a request opened, desk marks half an hour from going back to the market, and on the open chain and the favourite ones the best market crossed between venues and the best edge beyond the signal threshold of the trader. The engine tells those two for a chain somebody watches only; each is one event per chain, and what a chain already offers when the trader starts to follow it is only learned. Events of one look are told in one question; one event is told once per trader whatever the replica or the tab that saw it, a subject rests 15 minutes, an hour holds 20 answers, and an event met while the trader is being answered waits for the next look. The first look of a session only learns what already holds. The cockpit offers it as "Tell me" in the assistant panel, off until the trader ticks it, and looks only while the trader is present (tab visible, used within the last minute) and has tokens left; a question of the trader goes before a look that has seen nothing yet. The load test is written (`mise run desk:load-assistant`). Left: its figures from a run on the platform.

Phase 4, measures of the shadow week done: each trader reviews what became of the proposals and the tokens spent each day, exactly, over at most 30 days (`GET /v1/assistant/actions/review`, "Review of the last 7 days" in the panel), read from the proposals kept in `desk-state` and not from the counters. The shadow week itself is the assistant with every action on `Propose`: nothing else to turn on.

## Decisions taken (17 December 2026)

1. **No data at Anthropic**: the loop runs in our own agent host. The model is reached on a Claude deployment of Microsoft Foundry hosted on Azure, and no Managed Agents session is used. The processing terms of that deployment are confirmed before phase 1.
2. **Everything configurable**: each action is `off`, `propose`, `bounded` or `auto` per trader, within a ceiling set by the desk.
3. **One agent per trader**, acting only with that trader's rights.
4. **Cost**: there is no free path with a hosted model. The agent stays off until a shadow week has measured the cost per trader, under a hard token ceiling, and the desk decides the budget.
