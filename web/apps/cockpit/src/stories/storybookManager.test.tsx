import { addons } from "storybook/manager-api";
import "../../../../.storybook/manager";

describe("storybook of the desk", () => {
  it("leads back to the components page of the project site, in the same tab", () => {
    const { theme } = addons.getConfig();

    expect(theme).toMatchObject({
      brandUrl: "https://riadmaouchi.github.io/PricingDemo/components/",
      brandTarget: "_self",
    });
    expect(theme?.brandTitle).toContain("MINT");
  });
});
