export const scenarioTags = ["@smoke", "@nightly", "@outage", "@calibration", "@workstation"];

export const listOfScenarios = ["npx", "playwright", "test", "--project", "chromium", "--list"];

export const listOfUnplayedScenarios = [...listOfScenarios, "--pass-with-no-tests", "--grep-invert", scenarioTags.join("|")];

export function everyScenarioIsPlayed(listed: string): string {
  if (!/^Total: \d+ tests? in \d+ files?$/m.test(listed)) {
    throw new Error(`the end-to-end scenarios could not be listed:\n${listed}`);
  }
  const unplayed = listed.split("\n").filter((line) => line.includes(" › "));
  if (unplayed.length > 0) {
    throw new Error(`no run plays these end-to-end scenarios, give each one of the tags ${scenarioTags.join(", ")}:\n${unplayed.join("\n")}`);
  }
  return "every end-to-end scenario says when it runs";
}
