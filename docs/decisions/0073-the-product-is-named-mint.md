# 0073 — The product is named MINT

**Status.** Accepted on 28 December 2026.

**Context.** The platform had no name of its own: "Pricing Platform" in the documentation, "Pricing Desk" in the cockpit, "Options" on the client site, a diamond as a logo and the gold accent of an exchange.

**Decision.**
- **MINT is the name of the product**, with one symbol, one palette and one typeface (Inter), described in `branding/brand-guidelines.md`.
- **Technical names do not change**: the `PricingDemo` repository, the .NET projects, the images, the Kubernetes resources and the identity realm.
- **The brand goes through the existing tokens.** The three themes keep their surfaces; only their brand tokens take the mint hue. The night theme leaves its blue accent for it.
- **Market colours do not follow the brand**: green and red for rises and falls, amber for warnings and at-the-money strikes. The curve of the model volatility read the brand token; it now has its own (`--model-curve`) and keeps its former colour.
- **`branding/` holds the originals.** The applications and the documentation site keep copies, since each is built from its own folder; a test refuses a copy that differs.

**Consequences.**
- Mint is close to the green of a rising price. A selection is told by its background and its place, never by its colour alone.
- Mint is too light for text on white: light surfaces use a darker shade, Mint Ink, documented in `branding/colors.md`.
- The screenshots of the documentation site and the visual references of the end-to-end tests show the former colours until they are taken again on a running platform.
- The desktop shell keeps the name "Pricing Desk" and its icons: they identify an installed application and its updates.
