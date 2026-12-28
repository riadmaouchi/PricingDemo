# MINT colours

## Official palette

| Name | Value | Role |
|---|---|---|
| Mint | `#00D1A0` | The accent on dark surfaces: symbol, primary action, selection, focus |
| Mint Dark | `#008F73` | The deep end of the symbol gradient, lines and shapes on light surfaces |
| Midnight | `#0B1220` | Dark background, text on light surfaces and on Mint |
| Surface | `#151F30` | Cards and panels on Midnight |
| Slate | `#8995A7` | Secondary text on dark surfaces, never body text on white |
| Cloud | `#F7F9F8` | Light background |
| White | `#FFFFFF` | Text on dark surfaces, light cards |

## Contrast

Ratios computed with the WCAG 2.1 formula. Text needs 4.5:1, a shape or a large title 3:1.

| Text | Background | Ratio | Use |
|---|---|---|---|
| White | Midnight | 18.7:1 | Text |
| Mint | Midnight | 9.4:1 | Text |
| Mint | Surface | 8.3:1 | Text |
| Slate | Midnight | 6.1:1 | Text |
| Slate | Surface | 5.4:1 | Text |
| Midnight | Mint | 9.4:1 | Text |
| Midnight | Cloud | 17.7:1 | Text |
| Mint Ink | White | 6.0:1 | Text |
| Mint Ink | Cloud | 5.7:1 | Text |
| Mint Dark | White | 4.0:1 | Shapes and large titles only |
| Slate | White | 3.0:1 | Shapes and large titles only |
| Mint | White | 1.9:1 | Decoration only |

## Derived shades

Neither Mint nor Mint Dark reaches 4.5:1 as text on white. One darker shade carries text and buttons on light surfaces; the others are states of the same hue.

| Name | Value | Role |
|---|---|---|
| Mint Ink | `#00705A` | Links, selected text and primary buttons on light surfaces, with white text |
| Mint Ink strong | `#005A48` | Emphasised state of Mint Ink |
| Mint Light | `#4DE3C0` | Emphasised state of Mint on dark surfaces |

## Where the values live

| Surface | File | Names |
|---|---|---|
| Trader Cockpit and client site | `web/packages/desk-kit/src/styles.css` | Primitives `--palette-mint-*`, read by the semantic tokens `--brand`, `--brand-strong`, `--brand-ink`, `--brand-soft`, `--brand-contrast` of each theme |
| Documentation site | `site/src/styles/theme.css` | `--mint`, `--mint-dark`, `--mint-ink`, `--midnight`, `--surface`, `--slate`, `--cloud`, `--white` |

A component reads a semantic token, never a value nor a primitive (`themeTokens.test.ts`). `themeContrast.test.ts` keeps every text of the three themes at 4.5:1.

## Colours that are not the brand

Market colours keep their meaning and never follow the brand: green and red for calls and puts, rises and falls; amber for warnings, at-the-money strikes and value flashes; the curve of the model volatility keeps its own colour (`--model-curve`) so it is not mistaken for a bid.
