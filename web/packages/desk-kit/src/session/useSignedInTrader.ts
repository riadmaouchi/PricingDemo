import { useQuery } from "@tanstack/react-query";
import { signedInTraderQueryKey } from "./sessionExpiry";

export type SignedInTrader = {
  subject: string;
  displayName: string;
  deskRoles?: string[];
  offersAssistant?: boolean;
  offersSimpleMode?: boolean;
};

export function canRequestPrices(user: SignedInTrader | null | undefined): boolean {
  return user?.deskRoles?.includes("client") ?? false;
}

export function canMakePrices(user: SignedInTrader | null | undefined): boolean {
  return user?.deskRoles?.includes("trader") ?? false;
}

export function mayAskTheAssistant(user: SignedInTrader | null | undefined): boolean {
  return canMakePrices(user) && user?.offersAssistant === true;
}

async function fetchSignedInTrader(): Promise<SignedInTrader | null> {
  const response = await fetch("/bff/user", { credentials: "same-origin" });
  return response.status === 200 ? ((await response.json()) as SignedInTrader) : null;
}

export function useSignedInTrader() {
  return useQuery({
    queryKey: signedInTraderQueryKey,
    queryFn: fetchSignedInTrader,
    staleTime: Number.POSITIVE_INFINITY,
  });
}

export function signInLocation(returnPath: string): string {
  return `/bff/login?returnUrl=${encodeURIComponent(returnPath)}`;
}
