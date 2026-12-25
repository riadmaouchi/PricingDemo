# 0062. The desk groups its analysis with TanStack Table, not Perspective

Status: accepted (25 December 2026)

## Context

The libraries plan proposed Perspective (FINOS) for pivots over positions, mark-outs and request history. A trial of version 5.13.1 in Chromium, under the content security policy the desk is served with, gave:

- The policy refuses it as it stands. The engine needs `'wasm-unsafe-eval'` and a worker started from a `blob:` address. The viewer also loads a script from a `blob:` address, so `script-src` would have to allow `blob:`, and any injected code could then run through one.
- Its WebAssembly weighs about 5.4 MB compressed, for tables of a few hundred rows.
- It does work isolated from the desk: in a frame served from a host of its own, with its own policy, it drew its table in Chromium and WebKit while the page of the desk allowed no new script: its policy only had to name that host as a frame it may show. From that frame the page of the desk was out of reach, no session cookie was sent, and the gateway API and the Internet were refused. In a sandboxed frame without a host of its own it worked in WebKit only.

AG Grid groups rows only in its Enterprise edition, whose licence the desk does not have.

## Decision

The request analysis of the cockpit groups, adds up and sorts with TanStack Table 9 (MIT), rendered with the tables of the kit. Only the features it uses are registered, and the chunk is loaded when the trader opens the analysis: 17.5 KB compressed.

It reads the settled requests the request history already serves, at most 500 at once, and says when a period holds more.

## Consequences

- The content security policy and the startup budgets do not change.
- The grouping runs in the browser on what one reading returns. Analysis over months would be grouped by the request history itself.
- The request history keeps the identifier of a client, not its name: the analysis shows its first eight characters, as the inbox does for a client without a name.
- The same table can group the positions of the desk later.
- Perspective stays open for free exploration and charts, only in that isolated frame: it costs one more host to serve, certify and route in every environment, and one line in the policy of the desk (`frame-src`), which names that host and allows no script.
