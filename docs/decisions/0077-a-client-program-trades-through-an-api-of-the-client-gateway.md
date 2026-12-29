# 0077 — A client program trades through an API of the client gateway

**Context.** A client could only trade from the site. The hubs of the site are made for a browser: a session cookie, SignalR with MessagePack, messages that change with the screens. A program needs a documented contract that stays stable, an identity of its own, and an answer to the question every program meets: did my request go through before the connection dropped?

**Decision.** The client gateway serves a REST API under `/v1`, off until `ClientSite:OffersApi` is on. No new service: the gateway already reaches the pricing engine, holds the limits per client and has the network policies.

- **Identity.** Tokens are issued for this API only (audience `pricing-client-api`), with the scope `quote-requests.trade` and the role `client`. The client is the `sub` of the token, so the rules, limits and history of the desk apply as they do on the site. A session cookie opens nothing here.
- **Asking twice opens once.** The program chooses the identifier of its request and sends it with `PUT`. The same request sent again is returned; the same identifier with other terms is refused.
- **Prices are server-sent events**, plain HTTP that every language reads, each event being the whole request. The stream ends when the token that opened it expires.
- **A price is traded as it was seen.** The version, the side and the price are required; the desk trades at that price or a better one, or refuses with a reason (last look, limits).
- **The answer is a contract of its own** (`ClientQuoteRequest`), not the message of the site: it holds nothing about how the desk priced, and a change of a screen never changes it. The document is generated at build (`api/client-api.json`), linted and checked for breaking changes like every other.
- **The sandbox is an environment, not a mode.** Clients try the API on the whole platform installed apart (`sandbox`: the release of staging on the simulated market, its own cluster and its own Keycloak). A sandbox flag on the real desk would put invented trades next to real limits and positions.

**Consequences.** The sandbox costs a cluster. Packages and client parent orders came with [decision 0096](0096-programs-trade-packages-and-have-orders-worked-over-time.md). The trades of a program belong to its own identity: a person of the same firm does not see them on the site. It works with Keycloak; with Entra ID for clients the application of the API is still to be declared, so the switch stays off there.
