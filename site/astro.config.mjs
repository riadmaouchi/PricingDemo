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
      title: "Pricing Platform",
      description: "Real-time crypto option pricing, quoting and risk, built as resilient active-active microservices, and every rule it keeps proved by its tests.",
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
