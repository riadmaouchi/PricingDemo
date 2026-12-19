const releasedVersion = /^\d+\.\d+\.\d+$/;
const imageTagLine = /^imageTag:.*$/m;

export function promotedEnvironment(environment: string, version: string): string {
  if (!releasedVersion.test(version)) {
    throw new Error(`${version} is not a released version`);
  }
  if (!imageTagLine.test(environment)) {
    throw new Error("the environment declares no imageTag");
  }
  return environment.replace(imageTagLine, `imageTag: ${version}`);
}

export const promotionTitleOf = (version: string) => `chore(deploy): promote ${version} to staging`;

export const promotionBranchOf = (version: string) => `promote/staging-v${version}`;
