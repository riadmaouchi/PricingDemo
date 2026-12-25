export const panelWindowBase = "/panel";

export function panelWindowBaseOf(pathname: string): string {
  return pathname === panelWindowBase || pathname.startsWith(`${panelWindowBase}/`) ? panelWindowBase : "";
}
