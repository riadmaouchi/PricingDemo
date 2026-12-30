import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { HandlerMark, RequestHandling } from "./RequestHandling";

addCockpitViewMessages();

const desk = { PresentTraders: ["alice", "bob", "carol"], SignsAs: "alice" };

function handling(handledBy: string | null, presence: typeof desk | null = desk, actions = ["Assign"]) {
  const client = {
    takeOn: vi.fn(async () => {}),
    handOver: vi.fn(async () => {}),
    release: vi.fn(async () => {}),
  };
  const act = vi.fn();
  render(
    <QuoteRequestClientContext.Provider value={client as unknown as QuoteRequestClient}>
      <RequestHandling
        stream={quoteStream({ RequestId: "request-1", HandledBy: handledBy, Actions: actions })}
        desk={presence}
        act={act}
      />
    </QuoteRequestClientContext.Provider>,
  );
  return { client, act };
}

const button = (name: "takeOn" | "takeOver" | "release") =>
  screen.queryByRole("button", { name: i18next.t(`requestHandling.${name}`) });
const colleagues = () => screen.queryByRole("combobox", { name: i18next.t("requestHandling.handOver") });
const offered = () =>
  Array.from((colleagues() as HTMLSelectElement).options)
    .slice(1)
    .map((option) => option.value);

describe("who handles a request", () => {
  it("lets a trader take on a request nobody is on", () => {
    const { client, act } = handling(null);

    expect(screen.getByText(i18next.t("requestHandling.nobody"))).toBeInTheDocument();
    fireEvent.click(button("takeOn") as HTMLElement);

    expect(client.takeOn).toHaveBeenCalledWith("request-1");
    expect(act).toHaveBeenCalledOnce();
    expect(offered()).toEqual(["bob", "carol"]);
  });

  it("lets its trader hand it over to a colleague who is present, or release it", () => {
    const { client, act } = handling("alice");

    expect(screen.getByText(i18next.t("requestHandling.you"))).toBeInTheDocument();
    expect(button("takeOn")).toBeNull();
    fireEvent.change(colleagues() as HTMLElement, { target: { value: "bob" } });
    fireEvent.click(button("release") as HTMLElement);

    expect(client.handOver).toHaveBeenCalledWith("request-1", "bob");
    expect(client.release).toHaveBeenCalledWith("request-1");
    expect(act).toHaveBeenCalledTimes(2);
  });

  it("names the colleague who is on it, and lets a trader take over", () => {
    const { client } = handling("bob");

    expect(screen.getByText(i18next.t("requestHandling.colleague", { trader: "bob" }))).toBeInTheDocument();
    expect(offered()).toEqual(["carol"]);
    fireEvent.click(button("takeOver") as HTMLElement);

    expect(client.takeOn).toHaveBeenCalledWith("request-1");
  });

  it("offers no colleague when nobody else is present or before the desk has answered", () => {
    handling(null, { ...desk, PresentTraders: ["alice"] });
    expect(colleagues()).toBeNull();
  });

  it("still lets a trader take a request on before the desk has answered", () => {
    handling(null, null);
    expect(colleagues()).toBeNull();
    expect(button("takeOn")).toBeInTheDocument();
  });

  it("follows the request from one trader to the other while the desk goes on answering", () => {
    const client = { takeOn: vi.fn(), handOver: vi.fn(), release: vi.fn() } as unknown as QuoteRequestClient;
    const act = vi.fn();
    const handledBy = (trader: string | null, presence: typeof desk | null) => {
      const stream = quoteStream({ RequestId: "request-1", HandledBy: trader, Actions: ["Assign"] });
      return (
        <QuoteRequestClientContext.Provider value={client}>
          <HandlerMark stream={stream} desk={presence} />
          <RequestHandling stream={stream} desk={presence} act={act} />
        </QuoteRequestClientContext.Provider>
      );
    };
    const stateShown = () => document.querySelector(".request-handling-state")?.textContent;
    const { rerender } = render(handledBy(null, null));

    for (const [trader, state] of [
      [null, "nobody"],
      ["bob", "colleague"],
      ["bob", "colleague"],
      ["alice", "you"],
      ["alice", "you"],
      [null, "nobody"],
    ] as const) {
      rerender(handledBy(trader, { ...desk }));
      expect(offered()).toEqual(["bob", "carol"].filter((colleague) => colleague !== trader));
      expect(stateShown()).toBe(i18next.t(`requestHandling.${state}`, { trader }));
    }
    rerender(handledBy(null, desk));
    rerender(handledBy(null, desk));
    expect(button("takeOn")).toBeInTheDocument();
  });

  it("shows nothing once the server no longer allows it", () => {
    handling("bob", desk, []);
    expect(screen.queryByRole("group", { name: i18next.t("requestHandling.label") })).toBeNull();
  });

  it("marks the request in the list with its trader, or as mine", () => {
    const { rerender, container } = render(<HandlerMark stream={{ HandledBy: "bob" }} desk={desk} />);
    expect(screen.getByText("bob")).not.toHaveClass("handler-mark--mine");

    rerender(<HandlerMark stream={{ HandledBy: "alice" }} desk={desk} />);
    expect(screen.getByText(i18next.t("requestHandling.markYou"))).toHaveClass("handler-mark--mine");

    rerender(<HandlerMark stream={{ HandledBy: null }} desk={null} />);
    expect(container).toBeEmptyDOMElement();
  });
});
