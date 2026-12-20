export const platformRegistryHost = "registry:5000";

export const platformImageRegistry = `${platformRegistryHost}/pricing`;

export function platformImageReference(imageName: string, tag: string): string {
  return `${platformImageRegistry}/${imageName}:${tag}`;
}

export function k3sRegistries(): string {
  return ["mirrors:", `  "${platformRegistryHost}":`, "    endpoint:", `      - "http://${platformRegistryHost}"`, ""].join("\n");
}
