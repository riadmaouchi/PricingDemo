import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskLimitRaiseMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { LimitRaiseRequest } from "./LimitRaiseRequest";
import { LimitRaises } from "./LimitRaises";

const waiting: DeskLimitRaiseMessage = {
  RaiseId: "raise-1",
  Limit: "NetVega",
  UsualLimit: "250000",
  RaisedTo: "400000",
  Reason: "client block",
  AskedBy: "alice",
  AskedAtUnixMilliseconds: 0,
  EndsAtUnixMilliseconds: 1,
  ApprovedBy: null,
  MayApprove: true,
};

const limitRaiseCalls = () => ({
  askLimitRaise: vi.fn<QuoteRequestClient["askLimitRaise"]>(async () => null),
  approveLimitRaise: vi.fn<QuoteRequestClient["approveLimitRaise"]>(async () => null),
  endLimitRaise: vi.fn<QuoteRequestClient["endLimitRaise"]>(async () => null),
});

function shown(content: React.ReactNode) {
  const client = limitRaiseCalls();
  render(
    <QuoteRequestClientContext.Provider value={client as Partial<QuoteRequestClient> as QuoteRequestClient}>
      {content}
    </QuoteRequestClientContext.Provider>,
  );
  return client;
}

const buttonNamed = (key: string) => screen.getByRole("button", { name: i18next.t(key) });

describe("LimitRaises", () => {
  beforeEach(() => {
    vi.spyOn(toast, "error").mockReturnValue("error");
    vi.spyOn(toast, "success").mockReturnValue("success");
  });
  afterEach(() => vi.restoreAllMocks());

  it("shows nothing while every limit has its usual value", () => {
    shown(<LimitRaises raises={[]} onDecided={vi.fn()} />);

    expect(screen.queryByRole("list")).toBeNull();
  });

  it("lets another trader approve a raise, told with who asks and why", async () => {
    const onDecided = vi.fn();
    const client = shown(<LimitRaises raises={[waiting]} onDecided={onDecided} />);

    expect(screen.getByRole("listitem")).toHaveTextContent(/alice.*400.*250.*client block/);
    fireEvent.click(buttonNamed("limitRaise.approve"));

    await waitFor(() => expect(onDecided).toHaveBeenCalledOnce());
    expect(client.approveLimitRaise).toHaveBeenCalledWith("raise-1");
    expect(toast.error).not.toHaveBeenCalled();
  });

  it("offers the trader who asked only to give it up", async () => {
    const onDecided = vi.fn();
    const client = shown(<LimitRaises raises={[{ ...waiting, MayApprove: false }]} onDecided={onDecided} />);

    expect(screen.getAllByRole("button")).toHaveLength(1);
    fireEvent.click(buttonNamed("limitRaise.decline"));

    await waitFor(() => expect(onDecided).toHaveBeenCalledOnce());
    expect(client.endLimitRaise).toHaveBeenCalledWith("raise-1");
  });

  it("shows who approved a raise and lets it be ended before the end of the day", () => {
    shown(<LimitRaises raises={[{ ...waiting, ApprovedBy: "bob", MayApprove: false }]} onDecided={vi.fn()} />);

    expect(screen.getByRole("listitem")).toHaveTextContent(/bob/);
    expect(buttonNamed("limitRaise.end")).toBeVisible();
  });

  it("says why a decision was refused or did not go through", async () => {
    const onDecided = vi.fn();
    const client = shown(<LimitRaises raises={[waiting]} onDecided={onDecided} />);
    client.approveLimitRaise.mockResolvedValueOnce("SameTrader").mockRejectedValueOnce(new Error("offline"));

    fireEvent.click(buttonNamed("limitRaise.approve"));
    await waitFor(() => expect(toast.error).toHaveBeenLastCalledWith(i18next.t("limitRaise.refusals.SameTrader")));
    fireEvent.click(buttonNamed("limitRaise.approve"));
    await waitFor(() => expect(toast.error).toHaveBeenLastCalledWith(i18next.t("limitRaise.failed")));

    expect(onDecided).toHaveBeenCalledOnce();
  });
});

describe("LimitRaiseRequest", () => {
  beforeEach(() => {
    vi.spyOn(toast, "error").mockReturnValue("error");
    vi.spyOn(toast, "success").mockReturnValue("success");
  });
  afterEach(() => vi.restoreAllMocks());

  const fill = (amount: string, reason: string) => {
    fireEvent.click(buttonNamed("limitRaise.ask"));
    fireEvent.click(screen.getByRole("radio", { name: i18next.t("limitRaise.limits.StressLoss") }));
    fireEvent.change(screen.getByLabelText(i18next.t("limitRaise.amount")), { target: { value: amount } });
    fireEvent.change(screen.getByLabelText(i18next.t("limitRaise.reason")), { target: { value: reason } });
  };

  it("asks for a raise of the chosen limit with its reason, then closes", async () => {
    const onAsked = vi.fn();
    const client = shown(<LimitRaiseRequest onAsked={onAsked} />);

    fill("6000000", " client block ");
    fireEvent.click(buttonNamed("limitRaise.send"));

    await waitFor(() => expect(onAsked).toHaveBeenCalledOnce());
    expect(client.askLimitRaise).toHaveBeenCalledWith("StressLoss", "6000000", "client block");
    expect(toast.success).toHaveBeenCalledWith(i18next.t("limitRaise.asked"));
    expect(screen.queryByLabelText(i18next.t("limitRaise.amount"))).toBeNull();
  });

  it.each([
    ["", "client block"],
    ["a lot", "client block"],
    ["6000000", "  "],
  ])("asks nothing with the amount %j and the reason %j", (amount, reason) => {
    shown(<LimitRaiseRequest onAsked={vi.fn()} />);

    fill(amount, reason);

    expect(buttonNamed("limitRaise.send")).toBeDisabled();
  });

  it("keeps what was typed when the raise is refused or did not go through", async () => {
    const onAsked = vi.fn();
    const client = shown(<LimitRaiseRequest onAsked={onAsked} />);
    client.askLimitRaise.mockResolvedValueOnce("TooHigh").mockRejectedValueOnce(new Error("offline"));

    fill("90000000", "client block");
    fireEvent.click(buttonNamed("limitRaise.send"));
    await waitFor(() => expect(toast.error).toHaveBeenLastCalledWith(i18next.t("limitRaise.refusals.TooHigh")));
    fireEvent.click(buttonNamed("limitRaise.send"));
    await waitFor(() => expect(toast.error).toHaveBeenLastCalledWith(i18next.t("limitRaise.failed")));

    expect(screen.getByLabelText(i18next.t("limitRaise.amount"))).toHaveValue("90000000");
    expect(onAsked).not.toHaveBeenCalled();
  });
});
