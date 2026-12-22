import starlight from "@astrojs/starlight";
import { defineConfig } from "astro/config";
import mermaid from "astro-mermaid";

export default defineConfig({
  site: "https://riadmaouchi.github.io",
  base: "/PricingDemo",
  trailingSlash: "always",
  integrations: [
    mermaid({ theme: "neutral", autoTheme: true, enableLog: false }),
    starlight({
      title: "Pricing Platform",
      description: "Real-time crypto option pricing, quoting and risk, built as resilient active-active microservices, and every rule it keeps proved by its tests.",
      social: [{ icon: "github", label: "GitHub", href: "https://github.com/riadmaouchi/PricingDemo" }],
      customCss: ["./src/styles/theme.css"],
      lastUpdated: false,
      pagination: false,
      sidebar: [
        {
          label: "Overview",
          items: [
            { label: "Home", link: "/" },
            { label: "Business rules", slug: "rules" },
            { label: "Quality", slug: "quality" },
          ],
        },
        { label: "Guides", items: [{ autogenerate: { directory: "guides" } }] },
        { label: "Decisions", collapsed: true, items: [{ autogenerate: { directory: "decisions" } }] },
      ],
    }),
  ],
});
