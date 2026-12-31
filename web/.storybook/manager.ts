import { addons } from "storybook/manager-api";
import { create } from "storybook/theming/create";

const projectSite = "https://riadmaouchi.github.io/PricingDemo/components/";

addons.setConfig({
  theme: create({
    base: "dark",
    brandTitle: "MINT · back to the site",
    brandUrl: projectSite,
    brandTarget: "_self",
    colorPrimary: "#00d1a0",
    colorSecondary: "#008f73",
    appBg: "#0b1220",
    appContentBg: "#0b1220",
    appPreviewBg: "#0b1220",
    appBorderColor: "#26334a",
    barBg: "#0b1220",
    barSelectedColor: "#00d1a0",
    barHoverColor: "#00d1a0",
    textColor: "#ffffff",
    textMutedColor: "#8995a7",
    inputBg: "#151f30",
    inputBorder: "#26334a",
    inputTextColor: "#ffffff",
    fontBase: '"Inter", ui-sans-serif, system-ui, sans-serif',
  }),
});
