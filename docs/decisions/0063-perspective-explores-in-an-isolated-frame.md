# 0063. Perspective explores freely in an isolated frame

Status: accepted (25 December 2026)

## Context

The request analysis of the cockpit ([decision 0062](0062-desk-analysis-groups-with-tanstack-table.md)) answers the usual questions with a table of 19 KB. Traders also want to move columns, filter, write a computed column and draw charts. Perspective (FINOS, Apache 2.0) does all of that, but it needs `blob:` scripts and WebAssembly, which the content security policy of the desk refuses and must keep refusing: the desk holds the session.

## Decision

Both stay. The table is in the page of the cockpit. Perspective runs in a page of its own, `exploration.html`, on a host of its own, `explore.<publicHost>`, shown by the cockpit in a frame when the trader asks for it.

- **The desk** changes one directive: `frame-src https://explore.<host>`, and `'none'` on the client site. `script-src` is unchanged. The frame may not navigate the desk nor open windows (`sandbox="allow-scripts allow-same-origin"`; the second gives the frame its own origin, never the one of the desk).
- **The frame** has the policy Perspective needs, and may only reach its own static files (`connect-src 'self'`), be framed by its own desk (`frame-ancestors`) and submit nothing.
- **The host** is routed to the static pages only: no gateway, no API, no hub. nginx answers 404 to anything but the page and its assets.
- **The data** goes from the cockpit to the frame by `postMessage`, addressed to that origin. Each side checks the origin of what it receives. The frame never asks for data.

## Consequences

- Measured in Chromium and WebKit with the policies of `web/nginx.conf`: the grid and the charts draw, while the page of the desk, the API and the Internet are refused to the frame, and no session cookie is sent to its host. A compromised Perspective would hold the rows it was given and have nowhere to send them.
- About 5 MB are downloaded when the exploration opens, then cached. The startup of the cockpit does not change.
- Every environment with `components.freeExploration` serves one more host: DNS record, certificate and Front Door entry. On the workstation, whose certificate is self-signed, a browser refuses the frame until its address has been opened once; the cockpit then shows that address.
- Map backgrounds, exporting to a file and the chat of Perspective do not work in the frame, on purpose: they need the Internet or a download.
- Under Aspire (`https://localhost:5175`) Vite serves no content security policy: the isolation is proven by `webSecurityHeaders` on the image and by the end-to-end test on the platform.
