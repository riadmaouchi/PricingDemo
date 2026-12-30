export const pausesBeforeStartingAgainInSeconds: readonly number[] = [15, 30, 60];

export function startedAgainWhenItFails(command: string, pauses: readonly number[] = pausesBeforeStartingAgainInSeconds): string {
  return [
    `for pause in ${pauses.join(" ")}; do`,
    `  ${command} && exit 0`,
    `  echo "The step failed, it starts again in $pause s." >&2`,
    "  sleep $pause",
    "done",
    command,
  ].join("\n");
}
