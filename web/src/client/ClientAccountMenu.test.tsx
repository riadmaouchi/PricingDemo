import { describe, expect, it } from "vitest";
import { initialsOf } from "./ClientAccountMenu";

describe("account of a client", () => {
  it("shows the initials of the client, two at most, and a mark when the name is empty", () => {
    expect(initialsOf("Option Client")).toBe("OC");
    expect(initialsOf("ada byron lovelace")).toBe("AB");
    expect(initialsOf("")).toBe("?");
  });
});
