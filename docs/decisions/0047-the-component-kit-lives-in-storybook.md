# 0047 — The component kit lives in Storybook

**Context.** The component kit of the desk was shown on a hand-written page, `/kit`, served in development only: one page, every component in a few states, and a test that read it. A kit page cannot be built for CI, so the visual references per theme of the overhaul plan (F2) could not be taken, and each new component meant editing the page and its test. The maintainer chose a real tool (21 December 2026).

**Decision.**
- The kit lives in Storybook 11 (`@storybook/react-vite`, the desk's own Vite configuration, telemetry off), with the accessibility addon. Each component has a story per state in `web/src/stories`; the theme (terminal, night, day) is chosen from the toolbar and applied by one decorator (`deskStoriesPreview`), which also starts the desk translations and its style sheet.
- The stories are tests: `kitStories.test.tsx` composes every story (`composeStories`) in each theme and runs axe over it (everything axe checks without a layout; contrast stays with `themeContrast.test.ts`). A new story is tested without writing a test.
- The static Storybook is built in the desk checks (`deskComponentStories`), so the kit cannot break silently. `mise run desk:stories` opens it.
- `/kit` and its gallery are removed.

**Consequences.**
- Storybook and its addons are development dependencies: nothing reaches the desk build, and the production audit is unchanged; OSV-Scanner reads them like every other development dependency.
- Visual references per theme can now be taken from the static Storybook with Playwright in Dagger; that is the next step of F2.
- Desk components outside the kit (chain, inbox, tickets) can gain stories one at a time, with their own data.
