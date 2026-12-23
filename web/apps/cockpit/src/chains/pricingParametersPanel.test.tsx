// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { toast } from "sonner";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PricingParametersPanel } from "./PricingParametersPanel";
import type { PricingInputs, PricingParametersRevision, UnderlyingPricingParameters } from "./pricingParameters";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

const hub = vi.hoisted(() => ({ invoke: vi.fn() }));
vi.mock("@pricing/desk-kit/chains/optionChainHub", () => ({
  optionChainConnection: { connected: async () => ({}) },
  invokeOnOptionChainHub: (_connection: unknown, method: string, ...args: unknown[]) => hub.invoke(method, ...args),
}));

const parameters: UnderlyingPricingParameters = {
  underlyingSymbol: "BTC",
  volatility: 0.55,
  riskFreeRate: 0.04,
  dividendYield: 0,
  version: 7,
  updatedAt: "2026-12-03T09:00:00Z",
  forcesVolatility: true,
  forcesCarry: false,
  origin: "Trader",
  changedBy: "alice",
};

const revisions: PricingParametersRevision[] = [
  { ...parameters, changedAt: parameters.updatedAt, reason: "earnings next week" },
  {
    ...parameters,
    version: 6,
    forcesVolatility: false,
    origin: "Calibration",
    changedBy: "market calibration",
    changedAt: "2026-12-02T09:00:00Z",
  },
];

const inputs: PricingInputs = {
  ParametersVersion: 7,
  ParametersVolatility: 0.55,
  ParametersRiskFreeRate: 0.04,
  ParametersDividendYield: 0,
  ForcesVolatility: true,
  ForcesCarry: false,
  SpotPrice: 60_000,
  YearsToExpiry: 0.06,
  Forward: 60_150,
  VolatilitySource: "ForcedByTheDesk",
  SmileStrikes: 0,
  AtTheMoneyVolatility: 0.55,
  CarrySource: "PutCallParity",
  PairedStrikes: 6,
  RiskFreeRate: 0.05,
  DividendYield: 0.01,
  DiscountFactor: 0.997,
  FuturesVenues: 0,
};

const marks = {
  ExpiryDate: "2026-12-25",
  AtTheMoneyShift: 1.5,
  SkewShift: -0.5,
  Version: 2,
  Revisions: [
    {
      Version: 2,
      AtTheMoneyShift: 1.5,
      SkewShift: -0.5,
      ChangedBy: "alice",
      ChangedAtUnixMilliseconds: Date.UTC(2026, 11, 3, 9),
      Reason: "earnings next week",
    },
    {
      Version: 1,
      AtTheMoneyShift: 1,
      SkewShift: 0,
      ChangedBy: "bob",
      ChangedAtUnixMilliseconds: Date.UTC(2026, 11, 2, 9),
    },
  ],
};

let deskChange: unknown = {
  IsAccepted: true,
  Rejection: null,
  Marks: { ...marks, AtTheMoneyShift: 0, SkewShift: 0, Version: 3 },
};

type Answer = { status: number; body?: unknown };

function gateway(roles: string[], change: Answer = { status: 200 }) {
  const requests: { method: string; url: string; body: unknown }[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (url: string, init?: RequestInit) => {
      const method = init?.method ?? "GET";
      requests.push({ method, url, body: init?.body ? JSON.parse(String(init.body)) : null });
      const answer: Answer =
        url === "/bff/user"
          ? { status: 200, body: { subject: "s", displayName: "Alice", deskRoles: roles } }
          : method === "PUT"
            ? change
            : url.endsWith("/revisions?count=10")
              ? { status: 200, body: revisions }
              : url.endsWith("/underlying-pricing-parameters/BTC")
                ? { status: 200, body: parameters }
                : { status: 404 };
      return new Response(answer.body === undefined ? null : JSON.stringify(answer.body), { status: answer.status });
    }),
  );
  return requests;
}

function renderPanel(children: ReactNode) {
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      {children}
    </QueryClientProvider>,
  );
}

describe("pricing parameters panel", () => {
  beforeEach(() => {
    hub.invoke.mockImplementation(async (method: string) =>
      method === "DescribeDeskVolatilityMarks" ? marks : method === "ChangeDeskVolatilityMarks" ? deskChange : inputs,
    );
  });

  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    vi.clearAllMocks();
  });

  it("shows what the engine priced the chain with, the desk parameters, who changed them and their history", async () => {
    gateway(["trader"]);
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);

    const used = await screen.findByTestId("pricing-inputs");
    expect(within(used).getByTestId("volatility-source")).toHaveTextContent("forcé par le desk");
    expect(within(used).getByTestId("carry-source")).toHaveTextContent("parité call-put (6 paires)");
    expect(used).toHaveTextContent("0,9970");
    expect(hub.invoke).toHaveBeenCalledWith("DescribePricingInputs", "BTC", "2026-12-25");
    const current = await screen.findByTestId("pricing-parameters-current");
    expect(current).toHaveTextContent("Paramètres du desk v7");
    expect(current).toHaveTextContent("Forcé");
    expect(current).toHaveTextContent(/Modifié par alice à/);
    const history = within(await screen.findByRole("list", { name: "Historique" })).getAllByRole("listitem");
    expect(history.map((item) => item.textContent)).toEqual([
      expect.stringMatching(/^v7.*alice.* earnings next weekForcé$/),
      expect.stringMatching(/^v6.*market calibration/),
    ]);
  });

  it("names the futures and how many venues quote them when they supply the carry", async () => {
    gateway(["trader"]);
    hub.invoke.mockResolvedValue({ ...inputs, CarrySource: "Futures", PairedStrikes: 0, FuturesVenues: 2 });
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);

    expect(await screen.findByTestId("carry-source")).toHaveTextContent("futures (2 plateformes)");
  });

  it("tells a chain is not valued yet", async () => {
    gateway(["trader"]);
    hub.invoke.mockResolvedValue(null);
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);

    expect(await screen.findByText("Cette chaîne n'est pas encore valorisée.")).toBeInTheDocument();
  });

  it("lets a trader force the carry with the version read, and tells a concurrent change apart", async () => {
    const requests = gateway(["trader"], { status: 409 });
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const form = await screen.findByRole("form", { name: "Modifier les paramètres" });

    fireEvent.change(within(form).getByLabelText("Volatilité (%)"), { target: { value: "60" } });
    fireEvent.click(within(form).getByRole("checkbox", { name: "Forcer le taux et le dividende (ignorer la parité)" }));
    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    await waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(
        "Les paramètres ont changé entre-temps : relisez-les avant de modifier.",
      ),
    );
    expect(requests.find((request) => request.method === "PUT")).toEqual({
      method: "PUT",
      url: "/api/pricing-parameters/underlying-pricing-parameters/BTC",
      body: {
        volatility: 0.6,
        riskFreeRate: 0.04,
        dividendYield: 0,
        expectedVersion: 7,
        forcesVolatility: true,
        forcesCarry: true,
        reason: null,
      },
    });
  });

  it("confirms an applied change and explains a refusal", async () => {
    gateway(["trader"]);
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const form = await screen.findByRole("form", { name: "Modifier les paramètres" });

    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    await waitFor(() => expect(toast.success).toHaveBeenCalledWith("Paramètres de BTC modifiés"));
    cleanup();
    gateway(["trader"], { status: 403 });
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    fireEvent.click(
      within(await screen.findByRole("form", { name: "Modifier les paramètres" })).getByRole("button", {
        name: "Appliquer",
      }),
    );
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("Seul un trader peut modifier les paramètres."));
  });

  it("sends the reason of a change and names a change the guards of the desk refuse", async () => {
    const requests = gateway(["trader"], { status: 400, body: { errors: { parameters: ["ReasonRequired"] } } });
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const form = await screen.findByRole("form", { name: "Modifier les paramètres" });
    const reason = within(form).getByLabelText("Motif (obligatoire au-delà de 5 pts de vol ou 1 pt de taux)");

    expect(reason).toHaveAttribute("maxlength", "200");
    fireEvent.change(reason, { target: { value: "  fed tomorrow " } });
    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    await waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(
        "Un changement de plus de 5 pts de vol ou 1 pt de taux demande un motif",
      ),
    );
    expect(
      (requests.find((request) => request.method === "PUT")?.body as { reason?: string } | undefined)?.reason,
    ).toBe("fed tomorrow");
  });

  it("names a refusal it does not know as a failed change", async () => {
    gateway(["trader"], { status: 400, body: { errors: { parameters: ["VolatilityOutOfRange"] } } });
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);

    fireEvent.click(
      within(await screen.findByRole("form", { name: "Modifier les paramètres" })).getByRole("button", {
        name: "Appliquer",
      }),
    );

    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("La modification des paramètres a échoué."));
  });

  it("names the fields out of range and sends nothing", async () => {
    const requests = gateway(["trader"]);
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const form = await screen.findByRole("form", { name: "Modifier les paramètres" });

    fireEvent.change(within(form).getByLabelText("Taux (%)"), { target: { value: "abc" } });
    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    expect(await within(form).findByText("taux entre −10 et 100 %")).toBeInTheDocument();
    expect(within(form).getByLabelText("Taux (%)")).toHaveAttribute("aria-invalid", "true");
    expect(requests.some((request) => request.method === "PUT")).toBe(false);
  });

  it("shows the desk marks of the expiry with their history and changes them with the version read", async () => {
    gateway(["trader"]);
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const section = await screen.findByRole("region", { name: "Marks du desk" });
    const form = within(section).getByRole("form", { name: "Modifier les marks du desk" });

    expect(section).toHaveTextContent("Marks du desk · v2");
    expect(within(form).getByLabelText("Vol ATM (pts)")).toHaveValue("1.5");
    expect(
      within(section)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual([
      expect.stringMatching(/^v2.*alice.*ATM \+1,5 pt · skew -0,5 pt earnings next week$/),
      expect.stringMatching(/^v1.*bob.*ATM \+1,0 pt · skew 0,0 pt$/),
    ]);
    fireEvent.change(within(form).getByLabelText("Vol ATM (pts)"), { target: { value: "2,5" } });
    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    await waitFor(() => expect(toast.success).toHaveBeenCalledWith("Marks du desk du 2026-12-25 modifiés"));
    expect(hub.invoke).toHaveBeenCalledWith("ChangeDeskVolatilityMarks", "BTC", "2026-12-25", 2.5, -0.5, 2, null);
    expect(await within(section).findByText(/Marks du desk · v3/)).toBeInTheDocument();
  });

  it("goes back to the market in one click and tells a concurrent change apart", async () => {
    gateway(["trader"]);
    deskChange = { IsAccepted: false, Rejection: "VersionConflict", Marks: marks };
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const section = await screen.findByRole("region", { name: "Marks du desk" });

    fireEvent.click(within(section).getByRole("button", { name: "Revenir au marché" }));

    await waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(
        "Les paramètres ont changé entre-temps : relisez-les avant de modifier.",
      ),
    );
    expect(hub.invoke).toHaveBeenCalledWith("ChangeDeskVolatilityMarks", "BTC", "2026-12-25", 0, 0, 2, null);
    deskChange = {
      IsAccepted: true,
      Rejection: null,
      Marks: { ...marks, AtTheMoneyShift: 0, SkewShift: 0, Version: 3 },
    };
  });

  it("sends the reason of a large change and names a change the desk guards refuse", async () => {
    gateway(["trader"]);
    deskChange = { IsAccepted: false, Rejection: "ReasonRequired", Marks: marks };
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const form = within(await screen.findByRole("region", { name: "Marks du desk" })).getByRole("form", {
      name: "Modifier les marks du desk",
    });

    fireEvent.change(within(form).getByLabelText("Vol ATM (pts)"), { target: { value: "5" } });
    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("Un changement de plus de 2 pts demande un motif"));
    expect(within(form).getByLabelText("Motif (obligatoire au-delà de 2 pts)")).toHaveAttribute("maxlength", "200");
    fireEvent.change(within(form).getByLabelText("Motif (obligatoire au-delà de 2 pts)"), {
      target: { value: " fed tomorrow " },
    });
    deskChange = { IsAccepted: false, Rejection: "Unknown", Marks: marks };
    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    await waitFor(() =>
      expect(hub.invoke).toHaveBeenCalledWith(
        "ChangeDeskVolatilityMarks",
        "BTC",
        "2026-12-25",
        5,
        -0.5,
        2,
        "fed tomorrow",
      ),
    );
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("La modification des paramètres a échoué."));
    deskChange = {
      IsAccepted: true,
      Rejection: null,
      Marks: { ...marks, AtTheMoneyShift: 0, SkewShift: 0, Version: 3 },
    };
  });

  it("names the marks out of range and sends nothing", async () => {
    gateway(["trader"]);
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);
    const form = within(await screen.findByRole("region", { name: "Marks du desk" })).getByRole("form", {
      name: "Modifier les marks du desk",
    });

    fireEvent.change(within(form).getByLabelText("Skew (pts / 10 %)"), { target: { value: "25" } });
    fireEvent.click(within(form).getByRole("button", { name: "Appliquer" }));

    expect(await within(form).findByText("skew entre −20 et +20 pts")).toBeInTheDocument();
    expect(hub.invoke).not.toHaveBeenCalledWith(
      "ChangeDeskVolatilityMarks",
      expect.anything(),
      expect.anything(),
      expect.anything(),
      expect.anything(),
      expect.anything(),
      expect.anything(),
    );
  });

  it("offers no change to a client", async () => {
    gateway(["client"]);
    renderPanel(<PricingParametersPanel underlyingSymbol="BTC" expiryDate="2026-12-25" />);

    await screen.findByTestId("pricing-parameters-current");
    expect(screen.queryByRole("form", { name: "Modifier les paramètres" })).toBeNull();
    expect(screen.queryByRole("region", { name: "Marks du desk" })).toBeNull();
    expect(hub.invoke).not.toHaveBeenCalledWith("DescribeDeskVolatilityMarks", expect.anything(), expect.anything());
  });
});
