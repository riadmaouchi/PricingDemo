# 0051 — Views and chains have addresses, through wouter

**Context.** The cockpit and the client site kept the view, the section and the chain on screen in component state: a trader could not send a colleague the chain of 25 December, a reload went back to the last view remembered in the browser, and the back button left the desk. Locally the client site was reached at `/client.html`. The maintainer asked for clean addresses, made with a library rather than code of our own (22 December 2026).

**Decision.**
- Every view of the cockpit has an address (`/requests`, `/positions`, `/sheets`, `/parameters`, `/markets`, `/referential`, `/workspaces`), and the chain is named by its underlying and expiry (`/chain/BTC/2026-12-25`); every section of the client site too (`/markets`, `/portfolio`, `/workspaces`, `/activity`, `/trade/BTC/2026-12-25`). An address the desk does not know opens the first view (the last one chosen, or the inbox of a trader) and the address follows.
- Routing is wouter 3, its patterns read by `regexparam`; each application maps addresses both ways in one pure module (`deskPaths.ts`, `clientPaths.ts`, tested), and `useChainInTheAddress` (desk kit) keeps the chain on screen and the address in step: an address the browser brings (a link, the back button) moves the chain, a chain the trader picks moves the address, and a navigation the desk started itself is never read back as one from outside, so a click is not undone by the address of the automatic nearest expiry still arriving.
- React Router 8 was tried first: 13 KB gzip at the start of every page for the same use, with the machinery of its data routers; wouter costs 2.4 KB.
- nginx already served each page on every path of its host; the local client site does the same (`DESK_PAGE=client`, set by the Aspire host), so `/client.html` is gone from addresses and tests.

**Consequences.**
- Links to a chain or a view can be shared, reloaded and bookmarked, and back and forward move between them.
- A request, a workspace or a pricing sheet named in the address (`/requests/<id>`) is the next step, on the same modules.
- The cockpit start budget moves from 163 to 167 KB for the router (`docs/benchmarks.md`).
