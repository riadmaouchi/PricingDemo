import { QueryCache, QueryClient } from "@tanstack/react-query";
import { GatewayRequestError } from "../gateway/gatewayRequests";

export const signedInTraderQueryKey = ["signed-in-trader"] as const;

const unauthorized = 401;
const maximumRetries = 2;

export function isSessionOver(error: unknown): boolean {
  return error instanceof GatewayRequestError && error.status === unauthorized;
}

export function shouldRetry(failureCount: number, error: unknown): boolean {
  return !isSessionOver(error) && failureCount < maximumRetries;
}

export function deskQueryClient(): QueryClient {
  const client: QueryClient = new QueryClient({
    queryCache: new QueryCache({
      onError: (error) => {
        if (isSessionOver(error)) {
          client.setQueryData(signedInTraderQueryKey, null);
        }
      },
    }),
    defaultOptions: { queries: { retry: shouldRetry, refetchOnWindowFocus: false } },
  });
  return client;
}
