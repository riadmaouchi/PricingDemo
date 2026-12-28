# MINT brand guidelines

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="logo-dark.svg">
    <img alt="MINT" src="logo-light.svg" width="360">
  </picture>
</p>

| | |
|---|---|
| **Name** | MINT, always in capitals |
| **Tagline** | Precision meets markets. |
| **Positioning** | Institutional-grade options pricing and trading platform. |

`PricingDemo` stays the name of the repository, and the .NET projects, images and Kubernetes resources keep their technical names.

## The symbol

Three blades drawn from the same family of curves. Together they form a mint leaf; each edge is a slice of a volatility surface, rising then flattening. The gaps between the blades are part of the drawing: they keep it readable at 16 pixels.

## Files

| File | Use |
|---|---|
| [`logo.svg`](logo.svg) | Main logo; its letters follow the light or dark preference of the reader |
| [`logo-dark.svg`](logo-dark.svg) | For dark backgrounds, white letters |
| [`logo-light.svg`](logo-light.svg) | For light backgrounds, Midnight letters |
| [`logo-icon.svg`](logo-icon.svg) | Symbol alone |
| [`favicon.svg`](favicon.svg) | Symbol in flat Mint on a Midnight tile, for browser tabs and small sizes |
| [`favicon.ico`](favicon.ico) | The same tile at 16, 32 and 48 pixels, for browsers that do not show an SVG icon |
| [`apple-touch-icon.png`](apple-touch-icon.png) | 180 × 180, square corners: iOS rounds them itself |
| [`monochrome/`](monochrome) | Logo and symbol in white or Midnight, for one-colour printing and busy backgrounds |
| [`social-preview.svg`](social-preview.svg), [`social-preview.png`](social-preview.png) | Link preview, 1200 × 630; the PNG is the SVG rendered with Inter |

The four letters of the logo are drawn as shapes, since an SVG shown as an image cannot load a font. Every other text stays text.

| Light background | Dark background |
|---|---|
| Use `logo-light.svg`, `monochrome/logo-midnight.svg` | Use `logo-dark.svg`, `monochrome/logo-white.svg` |

When the page has its own theme switch, choose the explicit file: `logo.svg` follows the system preference, not the page.

## Space and size

- Keep a clear space of one letter height around the logo.
- Logo: at least 20 pixels high. Symbol: at least 16 pixels, and `favicon.svg` below 24.

## Do not

- Redraw, rotate, stretch or outline the symbol, or close the gaps between its blades.
- Recolour the logo outside the files above, or add a shadow, a glow or a second gradient.
- Put the coloured logo on a photograph or a mid-tone background: use a monochrome file.
- Decorate with leaves, coins or candlesticks.

## Colours

The palette, its contrasts and the tokens that carry it are in [colors.md](colors.md). Mint is an accent: one primary action, one selection, one focus. Most of a screen stays neutral.

## Typography

| Surface | Typeface |
|---|---|
| Trader Cockpit and client site | Inter, shipped with the applications (`@fontsource-variable/inter`) |
| Figures of prices and greeks | The numeric font of the desk (`--font-numeric`), so digits align |
| Documentation | Inter when the reader has it, otherwise the system font |

## Two applications, one identity

| | Trader Cockpit | Client site |
|---|---|---|
| Browser title | MINT · Trader Cockpit | MINT |
| Header | Symbol and name beside the instrument picker; the symbol alone on narrower screens | Symbol and name before the navigation |
| Shared | Symbol, Inter, brand tokens, the three themes (terminal, night, day) | The same |

Their layout, density and workflows stay their own.

## Copies

The applications and the documentation site are built from their own folder and hold copies of these files. `eng/test/brandAssets.test.ts` fails when a copy differs from its original, or when an SVG holds an image, a filter, a script or an outside reference.
