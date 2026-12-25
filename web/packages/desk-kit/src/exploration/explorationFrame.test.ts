import { deskOriginOf, explorationOriginOf } from "./explorationFrame";

const page = (address: string) => new URL(address);

describe("address of the exploration page", () => {
  it.each([
    ["https://pricing.example.com/requests", "https://explore.pricing.example.com"],
    ["https://pricing.localtest.me:8443/requests", "https://explore.pricing.localtest.me:8443"],
    ["https://localhost:5173/requests", "https://localhost:5175"],
  ])("of the desk %s is %s", (desk, exploration) => {
    expect(explorationOriginOf(page(desk))).toBe(exploration);
  });

  it.each(["https://pricing.example.com", "https://pricing.localtest.me:8443", "https://localhost:5173"])(
    "leads back to the desk %s",
    (desk) => {
      expect(deskOriginOf(page(explorationOriginOf(page(desk))))).toBe(desk);
    },
  );
});
