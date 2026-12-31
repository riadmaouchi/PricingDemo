export interface TestedApi {
  document: string;
  servedUnder: string;
  documentedUnder: string;
}

export const apisReachedByATrader: TestedApi[] = [
  { document: "instruments-api", servedUnder: "/api/instruments", documentedUnder: "/v1" },
  { document: "pricing-parameters-api", servedUnder: "/api/pricing-parameters", documentedUnder: "/v1" },
  { document: "positions-api", servedUnder: "/api/positions", documentedUnder: "/v1/positions" },
  { document: "market-news-api", servedUnder: "/api/market-news", documentedUnder: "/v1" },
  { document: "token-ledger-api", servedUnder: "/api/token-ledger", documentedUnder: "/v1" },
  { document: "request-history-api", servedUnder: "/api/request-history", documentedUnder: "/v1/requests" },
  { document: "quoting-backtester", servedUnder: "/api/backtests", documentedUnder: "/v1" },
];

const answersItsClientOnly = "/mine";
const verifiedOnEveryAnswer = ["not_a_server_error", "status_code_conformance", "content_type_conformance", "response_schema_conformance"];

interface ApiDocument {
  paths: Record<string, unknown>;
  [part: string]: unknown;
}

export function documentAsServedByTheGateway(document: ApiDocument, api: TestedApi, deskUrl: string): ApiDocument {
  const paths = Object.entries(document.paths)
    .filter(([path]) => !path.endsWith(answersItsClientOnly))
    .map(([path, operations]) => {
      if (!path.startsWith(api.documentedUnder)) {
        throw new Error(`${api.document} documents ${path}, which the gateway does not serve under ${api.servedUnder}`);
      }
      return [path.slice(api.documentedUnder.length) || "/", operations];
    });
  return { ...document, servers: [{ url: `${deskUrl}${api.servedUnder}` }], paths: Object.fromEntries(paths) };
}

export interface Depth {
  examplesPerOperation: number;
  isRepeatable: boolean;
}

export function depthOf(environment: Record<string, string | undefined>): Depth {
  return environment.API_CONFORMANCE_DEPTH === "night" ? { examplesPerOperation: 60, isRepeatable: false } : { examplesPerOperation: 15, isRepeatable: true };
}

export function conformanceArguments(documentPath: string, api: TestedApi, deskUrl: string, cookie: string, depth: Depth): string[] {
  return [
    "run",
    documentPath,
    "--url",
    `${deskUrl}${api.servedUnder}`,
    "--header",
    `Cookie: ${cookie}`,
    "--header",
    "X-CSRF: 1",
    "--tls-verify",
    "false",
    "--checks",
    verifiedOnEveryAnswer.join(","),
    "--phases",
    "examples,coverage,fuzzing",
    "--max-examples",
    `${depth.examplesPerOperation}`,
    "--rate-limit",
    "30/s",
    "--request-timeout",
    "30",
    "--no-color",
    ...(depth.isRepeatable ? ["--generation-deterministic"] : ["--generation-database", "none"]),
  ];
}
