import { cockpitMessages } from "./cockpitMessages";
import { en, fr } from "./messages";

describe("messages of each page", () => {
  it("keeps the texts of the desk views out of the messages the client site loads", () => {
    for (const group of ["parameters", "parametersView", "blotter", "positions", "sheets"]) {
      expect(Object.keys(fr)).not.toContain(group);
      expect(Object.keys(en)).not.toContain(group);
      expect(Object.keys(cockpitMessages.fr)).toContain(group);
    }
  });

  it("gives the cockpit every text in both languages", () => {
    expect(Object.keys(cockpitMessages.en)).toEqual(Object.keys(cockpitMessages.fr));
    expect(cockpitMessages.en.blotter).not.toEqual(cockpitMessages.fr.blotter);
  });
});
