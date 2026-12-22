export type Bump = "major" | "minor" | "patch" | "none";

export const releaseTypes: Readonly<Record<string, Bump>> = {
  feat: "minor",
  fix: "patch",
  perf: "patch",
  deps: "patch",
  build: "none",
  ci: "none",
  test: "none",
  docs: "none",
  refactor: "none",
  style: "none",
  chore: "none",
  revert: "patch",
};

export const scopes: readonly string[] = [
  "pricing",
  "quoting",
  "positions",
  "instruments",
  "market-data",
  "parameters",
  "request-history",
  "market-history",
  "gateway",
  "desk",
  "messaging",
  "platform",
  "images",
  "deploy",
  "workstation",
  "ci",
  "release",
  "main",
];

export interface TitleVerdict {
  valid: boolean;
  type?: string;
  scope?: string;
  breaking: boolean;
  bump?: Bump;
  problems: string[];
}

const conventionalTitle = /^(?<type>[a-z]+)(?:\((?<scope>[a-z-]+)\))?(?<breaking>!)?: (?<description>.+)$/;

export function verdictOf(title: string): TitleVerdict {
  const parsed = conventionalTitle.exec(title.trim());
  if (!parsed?.groups) {
    return { valid: false, breaking: false, problems: ['the title must read "type(scope): description", for example "feat(desk): show the forward of each expiry"'] };
  }
  const { type, scope, description, breaking: breakingMark } = parsed.groups as { type: string; scope?: string; description: string; breaking?: string };
  const breaking = breakingMark === "!";
  const problems: string[] = [];
  if (!(type in releaseTypes)) {
    problems.push(`"${type}" is not a release type: ${Object.keys(releaseTypes).join(", ")}`);
  }
  if (scope !== undefined && !scopes.includes(scope)) {
    problems.push(`"${scope}" is not a scope: ${scopes.join(", ")}`);
  }
  if (/^[A-Z]/.test(description) || description.endsWith(".")) {
    problems.push("the description starts in lower case and ends without a full stop");
  }
  if (breaking && releaseTypes[type] === "none") {
    problems.push(`a "${type}" change ships nothing, so it cannot break a published contract`);
  }
  const bump = bumpOf(type, breaking);
  return { valid: problems.length === 0, type, ...(scope === undefined ? {} : { scope }), breaking, ...(bump === undefined ? {} : { bump }), problems };
}

function bumpOf(type: string, breaking: boolean): Bump | undefined {
  if (!(type in releaseTypes)) {
    return undefined;
  }
  return breaking ? "major" : releaseTypes[type];
}

export function verdictMessage(title: string, verdict: TitleVerdict): string {
  if (!verdict.valid) {
    return [`"${title}" is not a Conventional Commits title:`, ...verdict.problems.map((problem) => `- ${problem}`)].join("\n");
  }
  const kind = verdict.breaking ? `breaking ${verdict.type}` : verdict.type;
  return `"${title}" is a ${kind} change: version bump ${verdict.bump}`;
}
