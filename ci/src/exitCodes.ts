export function withAnExitCodeDaggerKeeps(command: string[]): string[] {
  return ["sh", "-c", '"$@" || exit 1', "sh", ...command];
}
