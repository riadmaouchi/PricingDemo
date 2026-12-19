# 0037 — Named workspaces of freely placed widgets, per user

**Context.** Traders and clients asked on 19 December 2026 to save and arrange their screen: choose the columns of the chain, and define workspaces where they add, move and remove widgets; then to create several workspaces. Since #265 a trader can put one view beside the chain with a resizable separator, saved by the gateway. Decision 0030 chose a docking layout for the cockpit without fixing its form.

**Decision.**

1. **Free grid.** A workspace is a grid of 12 columns where every widget, the option chain included, is placed and sized freely by drag and drop (react-grid-layout). The user chose it over a stacked column of widgets beside the chain.
2. **Several named workspaces.** A user keeps up to 10 workspaces with a name each (for example "Morning", "Expiry"), switches between them with tabs, creates, renames and deletes them; one is active.
3. **Widgets.** A widget is one view of the desk: option chain, smile, pricing sheets, requests for stream, positions, markets. At most 12 per workspace. The cockpit offers every widget to traders; the client site offers only what a client may see (chain, requests, own trades), and the gateway refuses nothing more than shape: what a client sees stays decided by the client composition (decision 0030).
4. **Stored by the gateway, per user.** `/bff/workspaces` keeps the workspaces of the signed-in subject in `desk-state` (`desk:workspaces:{sub}`), like favourite chains and chain layouts. The gateway bounds the shape (counts, names, grid coordinates, known widget kinds) so a stored document stays small.
5. **Accessible without a mouse.** Every widget can be moved and resized from its header with the keyboard; drag and drop is a shortcut, never the only way.
6. **Startup unchanged.** The workspace view and the grid library load on demand; the cockpit startup budget does not grow.

**Consequences.**
- The single view beside the chain (#265) becomes a workspace with two widgets; it is migrated when the workspaces are first read.
- One more dependency in the desk (react-grid-layout 2.4, MIT, with react-draggable and react-resizable), loaded only with the workspace view.
- Tabs, preferences across tabs (`BroadcastChannel`) and the gateway store follow the patterns of the chain layout.
