const missingFileErrors = new WeakSet<object>();
const reloadedAtKey = "desk-reloaded-for-a-missing-file-at";
export const pauseBetweenReloadsInMilliseconds = 60_000;

export function noticeMissingDeskFiles() {
  window.addEventListener("vite:preloadError", (event) => missingFileErrors.add(event.payload));
}

export const isMissingDeskFile = (error: unknown) =>
  typeof error === "object" && error !== null && missingFileErrors.has(error);

function reloadedRecently(now: number) {
  const reloadedAt = Number(window.sessionStorage.getItem(reloadedAtKey) ?? Number.NEGATIVE_INFINITY);
  return now - reloadedAt < pauseBetweenReloadsInMilliseconds;
}

export async function reloadForMissingFile(now: number, reload: () => void) {
  if (reloadedRecently(now)) {
    return;
  }
  const page = await fetch(window.location.href, { cache: "no-store" }).catch(() => undefined);
  if (page?.ok) {
    window.sessionStorage.setItem(reloadedAtKey, String(now));
    reload();
  }
}
