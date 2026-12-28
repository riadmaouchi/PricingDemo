import starlight from "@astrojs/starlight";
import { defineConfig } from "astro/config";
import mermaid from "astro-mermaid";
import starlightOpenAPI, { openAPISidebarGroups } from "starlight-openapi";

const httpApis = [
  ["instruments", "Instruments"],
  ["pricing-parameters", "Pricing parameters"],
  ["positions", "Positions"],
  ["request-history", "Request history"],
  ["market-news", "Market news"],
];

const socialPreview = "https://riadmaouchi.github.io/PricingDemo/social-preview.png";

export default defineConfig({
  site: "https://riadmaouchi.github.io",
  base: "/PricingDemo",
  trailingSlash: "always",
  integrations: [
    mermaid({
      theme: "neutral",
      autoTheme: true,
      enableLog: false,
      mermaidConfig: {
        flowchart: { useMaxWidth: false },
        sequence: { useMaxWidth: false },
        state: { useMaxWidth: false },
        er: { useMaxWidth: false },
        class: { useMaxWidth: false },
      },
    }),
    starlight({
      title: "MINT",
      description: "MINT is an institutional-grade options pricing and trading platform, built as resilient active-active microservices, with every rule it keeps proved by its tests.",
      logo: { dark: "./src/assets/logo-dark.svg", light: "./src/assets/logo-light.svg", alt: "MINT", replacesTitle: true },
      favicon: "/favicon.svg",
      head: [
        { tag: "link", attrs: { rel: "icon", href: "/PricingDemo/favicon.ico", sizes: "32x32" } },
        { tag: "link", attrs: { rel: "apple-touch-icon", href: "/PricingDemo/apple-touch-icon.png" } },
        { tag: "meta", attrs: { property: "og:image", content: socialPreview } },
        { tag: "meta", attrs: { property: "og:image:width", content: "1200" } },
        { tag: "meta", attrs: { property: "og:image:height", content: "630" } },
        { tag: "meta", attrs: { property: "og:image:alt", content: "MINT, precision meets markets" } },
        { tag: "meta", attrs: { name: "twitter:image", content: socialPreview } },
      ],
      social: [{ icon: "github", label: "GitHub", href: "https://github.com/riadmaouchi/PricingDemo" }],
      customCss: ["./src/styles/theme.css"],
      plugins: [
        starlightOpenAPI(
          httpApis.map(([name, label]) => ({ base: `apis/${name}`, schema: `../api/${name}-api.json`, sidebar: { label, collapsed: true } })),
        ),
      ],
      lastUpdated: false,
      pagination: false,
      sidebar: [
        {
          label: "Overview",
          items: [
            { label: "Home", link: "/" },
            { label: "Screens", slug: "screens" },
            { label: "Business rules", slug: "rules" },
            { label: "Quality", slug: "quality" },
          ],
        },
        { label: "Guides", items: [{ autogenerate: { directory: "guides" } }] },
        { label: "Decisions", collapsed: true, items: [{ autogenerate: { directory: "decisions" } }] },
        { label: "HTTP APIs", collapsed: true, items: openAPISidebarGroups },
        { label: "Component kit", link: "/PricingDemo/kit/", attrs: { target: "_self" } },
      ],
    }),
  ],
});
