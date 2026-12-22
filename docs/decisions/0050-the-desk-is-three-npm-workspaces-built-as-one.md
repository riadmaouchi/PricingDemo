# 0050 — The desk is three npm workspaces, built as one

**Context.** The cockpit and the client site lived in one `web/src` tree, the client views under `src/client`, everything else shared or cockpit-only with no line between the two. Only `bundle:client-leaks` noticed when cockpit code reached the client bundle, after the build. The desk split plan (2026-12-17, phase 1) proposed npm workspaces with two builds and two images. Measured on 22 December, two builds would change no byte the browser loads: the signed-in client site is 158 KB, of which 106 KB is React, i18next and the start of the desk it shares with the sign-in page. The maintainer chose the workspaces for the structure, with one build and one image (22 December 2026).

**Decision.**
- `web/packages/desk-kit` (`@pricing/desk-kit`) holds what both applications use: the files reached from the client entry outside `src/client`, plus the realtime worker referenced by URL. It is closed: it imports neither application. Apps import it as `@pricing/desk-kit/<path>`; `@/` still names it for the vendored shadcn components.
- `web/apps/client` (`@pricing/client-site`) holds the client site and the texts only it uses; `web/apps/cockpit` (`@pricing/cockpit`) holds the rest, the kit stories among them since they read the cockpit texts.
- Each test lives with its subject, unless it renders the other application's components, in which case it lives with them; `web/integration` holds the tests that render both applications, and `web/testSetup.ts` registers the texts of both for every test.
- Biome refuses an import that crosses the line (`noRestrictedImports` per workspace): the kit imports no application, the client site never imports the cockpit, the cockpit never imports the client site.
- One Vite build with both pages (`index.html`, `client.html`), one nginx image, the same bundle budgets, Vitest projects, Stryker configuration and incremental baseline as before. The CI planner, Sonar and the wire type generator follow the new paths.

**Consequences.**
- What the client site may use is decided at the line of a workspace, during the lint of a pull request, instead of after the build.
- A new file shared by both applications moves to the kit; a cockpit file the client site starts to need moves with it, and Biome says so.
- Two images per application (decision 0030, point 2) stay possible later: each application already has its own entry and its own workspace. They would only change deployment, not what a browser loads.
