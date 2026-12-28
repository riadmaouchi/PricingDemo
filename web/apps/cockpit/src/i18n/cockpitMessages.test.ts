import { en, fr } from "@pricing/desk-kit/i18n/messages";
import { cockpitMessages } from "./cockpitMessages";
import { cockpitViewMessages } from "./cockpitViewMessages";

const viewGroups = [
  "panelWindow",
  "parametersView",
  "blotter",
  "positions",
  "sheets",
  "riskStrip",
  "autoPricingRules",
  "news",
  "tokens",
  "requestAnalysis",
  "economicEvents",
];

describe("messages of each page", () => {
  it("keeps the texts of the desk views out of the messages the client site loads", () => {
    for (const group of ["parameters", ...viewGroups]) {
      expect(Object.keys(fr)).not.toContain(group);
      expect(Object.keys(en)).not.toContain(group);
    }
    expect(Object.keys(cockpitMessages.fr)).toContain("parameters");
  });

  it("loads the texts of the views opened on demand with those views, not with the cockpit", () => {
    for (const group of viewGroups) {
      expect(Object.keys(cockpitMessages.fr)).not.toContain(group);
      expect(Object.keys(cockpitViewMessages.fr)).toContain(group);
    }
  });

  it("gives the cockpit every text in both languages", () => {
    expect(Object.keys(cockpitMessages.en)).toEqual(Object.keys(cockpitMessages.fr));
    expect(Object.keys(cockpitViewMessages.en)).toEqual(Object.keys(cockpitViewMessages.fr));
    expect(cockpitViewMessages.en.blotter).not.toEqual(cockpitViewMessages.fr.blotter);
  });
});
