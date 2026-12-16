export const windowsPowerShell = "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe";
export const windowsCertificateTool = "/mnt/c/Windows/System32/certutil.exe";

export function isWslOf(distributionName: string | undefined, hasWindowsInterop: boolean): boolean {
  return hasWindowsInterop || (distributionName !== undefined && distributionName !== "");
}

export function windowsDriveOf(windowsPath: string): string | undefined {
  return /^(?<drive>[A-Za-z]):\\/.exec(windowsPath.trim())?.groups?.drive?.toUpperCase();
}

export function gigabytesOf(freeBytes: string): number | undefined {
  const bytes = Number(freeBytes.trim());
  return freeBytes.trim() !== "" && Number.isFinite(bytes) && bytes >= 0 ? Math.floor(bytes / 1024 ** 3) : undefined;
}

export const freeBytesCommand = (drive: string) => ["-NoProfile", "-NonInteractive", "-Command", `(Get-PSDrive -Name ${drive}).Free`];
export const localApplicationDataCommand = ["-NoProfile", "-NonInteractive", "-Command", "$env:LOCALAPPDATA"];
export const trustInTheUserStoreCommand = (windowsCertificatePath: string) => ["-user", "-addstore", "-f", "Root", windowsCertificatePath];
