export type DesktopUpdates = {
  version: string;
  pub_date: string;
  platforms: Record<string, { signature: string; url: string }>;
};

const systemsUpdatedBy: [suffix: string, systems: string[]][] = [
  [".app.tar.gz", ["darwin-aarch64", "darwin-x86_64"]],
  ["-setup.exe", ["windows-x86_64"]],
];

export function desktopUpdatesOf(tag: string, publishedAt: Date, repository: string, signatures: ReadonlyMap<string, string>): DesktopUpdates {
  const platforms = systemsUpdatedBy.flatMap(([suffix, systems]) => {
    const installers = [...signatures].filter(([installer]) => installer.endsWith(suffix));
    const [signed] = installers;
    if (!signed || installers.length > 1) {
      throw new Error(`Expected one signed ${suffix}, found ${installers.length}`);
    }
    const [installer, signature] = signed;
    const url = `https://github.com/${repository}/releases/download/${tag}/${encodeURIComponent(installer)}`;
    return systems.map((system) => [system, { signature: signature.trim(), url }] as const);
  });
  return { version: tag.replace(/^v/, ""), pub_date: publishedAt.toISOString(), platforms: Object.fromEntries(platforms) };
}
