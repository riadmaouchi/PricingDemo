# 0030 — A client site and a trader cockpit

**Context.** One desk application serves clients and traders, and the gateway masks per role what clients must not see. A forgotten mask leaked desk data twice (audit 2026-12-03, C3 and I19). Traders work in sheets: they add rows to price, group them, and keep them. The plan is in [desk-split-plan-2026-12-17](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/desk-split-plan-2026-12-17.md). The user delegated its six decisions on 17 December 2026: take the best choices of the leading platforms and of modern, resilient, fast architectures.

**Decision.**

1. **What a client sees.** The client sees what single-dealer platforms and venues show:
   - the screen market of the venues (best bid and ask with sizes and venue, mark implied volatility), which is public;
   - our executable two-way price only inside its own request for stream.

   Our theoretical value, model volatility, smile, greeks, desk fair, marks, pricing trace and the decisions of the desk never reach the client host. Our model is our edge, and an indicative price shown outside a request is a price clients would argue over.

2. **Hosts.** The client site and the cockpit get separate subdomains, `client.<publicHost>` and `desk.<publicHost>`. Each has its own `__Host-` session cookie, CSP, Keycloak client and nginx image. A cookie or a script of one site never reaches the other.

3. **Gateway: one backend for frontend per experience.** The gateway stays one project and one image, with two compositions selected by `Gateway:Audience` (`Client`, `Cockpit`). Each is deployed separately, with several active replicas.
   - The client composition maps only client endpoints, so a trader method on the client host is a 404, not a 403.
   - Each audience scales and fails on its own: a burst of client streams cannot starve the cockpit.
   - The wire is generated per audience, and a test fails if the client wire names any desk-only type or field.
   - On the workstation, one deployment may serve both compositions, routed by host, to save memory.

4. **Client trades and positions.** The client sees its own trades from `GET /v1/requests/mine` on RequestHistory (filtered by the token subject, scope `request-history.read-own`), and its net position per option computed from those trades. The desk positions service stays desk-only.

5. **Grid.** The pricing sheets, blotter and positions use AG Grid **Enterprise**, the grid most trading desks use. It brings cell range selection, the clipboard (copy and paste blocks with spreadsheets), the fill handle, undo and redo, row grouping with totals, master and detail, and the server-side row model.
   - The licence key is not a secret; it ships in the cockpit bundle only.
   - The client site stays on AG Grid Community.
   - Until the licence is bought, the sheets run on Community features (cell editing, row transactions, keyboard navigation), and Enterprise modules are switched on by registering them.

6. **Sheet limits and streaming.**
   - A trader keeps at most 20 sheets of at most 500 rows, saved by the gateway in `desk-state` per trader, as favourite chains are.
   - Only the rows in the viewport are streamed, conflated every 250 ms like the board, with changed cells only. Hidden rows are revalued when they scroll back into view.
   - Hub messages are decoded in a Web Worker so typing never waits for a burst of values.

**Also chosen for the cockpit.**
- A docking layout (panels the trader drags, splits, stacks and saves per trader) in the manner of trading workspaces.
- A command palette and keyboard shortcuts for every action of the blotter.
- One risk header always visible: exposure against limits, desk halt and alerts.

**Consequences.**
- The client site is small (target 120 KB gzip at startup) and holds no desk code at all.
- Two more images, one more gateway deployment and one more Keycloak client.
- AG Grid Enterprise is a paid licence, per developer, to be bought by the owner before phase 4b ships its Enterprise features.
- The previous host `pricing.<publicHost>` redirects by role. A user with both roles signs in once per site, silently thanks to Keycloak single sign-on.

**Revision (17 December 2026).** The client site and the cockpit share one `web` image instead of two.
- nginx serves `client.html` on the `client.` host and `index.html` elsewhere (`map $host`). The security headers check of the `desk` group proves both hosts.
- The two pages hold the same static assets, so two images would double the scan, signature, SBOM and provenance for no isolation.
- The isolation lives where it matters:
  - the client gateway maps no desk method (`Gateway:Audience`);
  - the client bundle reaches no desk code (`bundle:client-leaks`);
  - the client host routes to the client gateway only.
- The client gateway runs from the gateway image (`imageFrom: gateway`) with its own Keycloak client (`pricing-client-site`). Its secret is generated once in the cluster and reconciled by the desk roles job.
