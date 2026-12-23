import { ScrollApiModule } from "ag-grid-community";
import { describe, expect, it } from "vitest";
import { deskGridModules } from "./gridModules";

describe("grid modules of the desk", () => {
  it("register the scroll API the chain uses to open centred on the strike at the money", () => {
    expect(deskGridModules).toContain(ScrollApiModule);
  });
});
