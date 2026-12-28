export const antiForgeryHeaders = { "X-CSRF": "1" } as const;

export class GatewayRequestError extends Error {
  constructor(
    readonly status: number,
    readonly path: string,
    readonly refusal: string | null = null,
  ) {
    super(`Gateway request to ${path} failed with status ${status}`);
  }
}

export async function readFromGateway<TResponse>(path: string): Promise<TResponse> {
  const response = await fetch(path, { headers: antiForgeryHeaders, credentials: "same-origin" });
  if (!response.ok) {
    throw new GatewayRequestError(response.status, path);
  }
  return (await response.json()) as TResponse;
}

export async function submitToGateway<TResponse>(path: string, body: unknown): Promise<TResponse> {
  const response = await fetch(path, {
    method: "POST",
    headers: { ...antiForgeryHeaders, "Content-Type": "application/json" },
    credentials: "same-origin",
    body: JSON.stringify(body),
  });
  if (!response.ok) {
    throw new GatewayRequestError(response.status, path);
  }
  return (await response.json()) as TResponse;
}

async function refusalOf(response: Response): Promise<string | null> {
  try {
    const problem = (await response.json()) as { title?: string; errors?: Record<string, string[]> };
    const conflict = response.status === 409 ? problem.title : null;
    return Object.values(problem.errors ?? {})[0]?.[0] ?? conflict ?? null;
  } catch {
    return null;
  }
}

export async function replaceOnGateway(path: string, body: unknown): Promise<void> {
  const response = await fetch(path, {
    method: "PUT",
    headers: { ...antiForgeryHeaders, "Content-Type": "application/json" },
    credentials: "same-origin",
    body: JSON.stringify(body),
  });
  if (!response.ok) {
    throw new GatewayRequestError(response.status, path, await refusalOf(response));
  }
}
