# 0048 — The project site is Astro Starlight, built from the docs and the CI reports

**Context.** GitHub Pages published one hand-written HTML page: the rules read from the test names. It stopped updating for days without anyone noticing (a release without its page failed the publication), and everything else the platform knows about itself stayed in Markdown files and CI artifacts: the architecture and its diagrams, 47 decisions, the pitfalls, the mutation scores, the budgets of the pipeline. The maintainer asked for a site that shows all of it, with a real tool if needed (22 December 2026).

**Decision.**
- The site is Astro with Starlight, in `site/` (its own `package.json` and lock file, exact versions, Node of mise). Starlight gives the navigation, the search (Pagefind), the light and dark themes and the reading comfort of a documentation site; the theme takes the colours of the desk.
- The guides and the decisions are the files of `docs/`, published as they are: `ci/src/projectSite.ts` takes each title from its first heading and points each link to the site page it names, or to the file on GitHub at the commit. Dated plans stay in the repository. The decisions index is built from the decisions themselves, so it is always complete. Mermaid diagrams are drawn in the browser (`astro-mermaid`).
- The home, rules and quality pages are Astro components fed by data that `ci/cli/projectSite.ts` writes from the reports of the run: the rules the tests prove, the mutation score per project, the time budget of each check group, the allocation budget of each benchmark, and the key figures of the home page.
- The HTTP APIs are pages too: the OpenAPI documents of `api/` rendered by `starlight-openapi` (operations, parameters, responses, request examples), and the component kit is the static Storybook of the desk, published under `/kit/`.
- The `living documentation` workflow builds the site after each nightly run and on demand; the `static` group builds it on every change (`projectSite`), and the dependency audit covers its lock file. `mise run site:dev` opens it locally.
- The hand-written page and the per-release pages are removed: no release ever carried one.

**Consequences.**
- Writing a guide or a decision publishes it; nothing is written twice.
- The site depends on Astro, Starlight and Mermaid at build time only; the published site is static.
- The next step adds screens of the cockpit and the client site.
