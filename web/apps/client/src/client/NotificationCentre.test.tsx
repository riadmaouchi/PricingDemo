import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import type { BrowserAlertPermission, BrowserAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { type QuoteStreamWatcher, useQuoteStreamWatcher } from "@pricing/desk-kit/quotes/quoteStreamWatcher";
import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { addClientMessages } from "../i18n/clientMessages";
import { ClientNotificationsProvider } from "./ClientNotifications";

await import("./NotificationCentrePopover");

const openTicket = vi.fn();
vi.mock("@pricing/desk-kit/quotes/quoteTickets", () => ({ useQuoteTickets: () => ({ open: openTicket }) }));

const { NotificationCentre } = await import("./NotificationCentre");

addClientMessages();

function alertsAnswering(answer: BrowserAlertPermission) {
  const shown: string[] = [];
  let permission: BrowserAlertPermission = "default";
  const alerts: BrowserAlerts = {
    permission: () => permission,
    requestPermission: async () => {
      permission = answer;
      return answer;
    },
    show: (_title, body) => {
      shown.push(body);
    },
  };
  return { alerts, shown };
}

let watch: QuoteStreamWatcher = () => {};

function WatcherProbe() {
  const watcher = useQuoteStreamWatcher();
  if (watcher) {
    watch = watcher;
  }
  return null;
}

function centre(alerts: BrowserAlerts, isPageHidden: () => boolean = () => true) {
  const onShowChain = vi.fn();
  render(
    <DeskClockContext.Provider value={{ now: () => Date.UTC(2026, 11, 22, 9, 30) }}>
      <ClientNotificationsProvider alerts={alerts} isPageHidden={isPageHidden}>
        <WatcherProbe />
        <NotificationCentre onShowChain={onShowChain} />
      </ClientNotificationsProvider>
    </DeskClockContext.Provider>,
  );
  return { onShowChain };
}

const bell = (count?: number) =>
  screen.getByRole("button", {
    name:
      count === undefined
        ? i18next.t("client.notifications.open")
        : i18next.t("client.notifications.openWithUnread", { count }),
  });

async function openCentre(count?: number) {
  fireEvent.click(bell(count));
  await screen.findByRole("dialog");
}

const waiting = quoteStream({ Bid: null, Ask: null });
const priced = quoteStream();

describe("notification centre of the client", () => {
  beforeEach(() => openTicket.mockClear());

  it("counts what the client has not read and lists the newest first, in words", async () => {
    centre(alertsAnswering("granted").alerts);

    expect(bell()).toBeInTheDocument();
    act(() => watch(null, waiting));
    act(() => watch(waiting, priced));

    await openCentre(2);
    const list = screen.getByRole("list", { name: i18next.t("client.notifications.title") });
    const items = within(list).getAllByRole("button");
    const option = optionNameOf(
      { underlyingSymbol: "BTC", expiryDate: "2026-12-25", strike: 60_000, right: "Call" },
      formattersFor(i18next.language === "en" ? "en" : "fr"),
    );
    expect(items.map((item) => item.querySelector('[data-testid="notification-text"]')?.textContent)).toEqual([
      i18next.t("client.notifications.kinds.priced", { option }),
      i18next.t("client.notifications.kinds.sent", { option }),
    ]);
    expect(items[0]?.dataset.kind).toBe("priced");
    expect(items[1]?.dataset.kind).toBe("sent");
    expect(items.every((item) => item.dataset.read === "false")).toBe(true);
  });

  it("opens the ticket of a notification on its chain and marks it read", async () => {
    const { onShowChain } = centre(alertsAnswering("granted").alerts);
    act(() => watch(null, waiting));
    act(() => watch(waiting, priced));

    await openCentre(2);
    fireEvent.click(within(screen.getByRole("list")).getAllByRole("button")[1] as HTMLElement);

    expect(openTicket).toHaveBeenCalledWith({
      optionId: "option-1",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 60_000,
      right: "Call",
    });
    expect(onShowChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
    expect(bell(1)).toBeInTheDocument();
  });

  it("says why the desk declined, in words, and marks everything read at once", async () => {
    centre(alertsAnswering("granted").alerts);
    act(() => watch(priced, quoteStream({ Status: "Rejected", RejectionReason: "reason:sizeTooLarge" })));

    await openCentre(1);
    expect(screen.getByRole("list")).toHaveTextContent(i18next.t("quotes.passReasons.sizeTooLarge"));
    expect(screen.getByRole("list")).not.toHaveTextContent("reason:sizeTooLarge");

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.notifications.markAllRead") }));
    expect(bell()).toBeInTheDocument();
  });

  it("asks for browser notifications only on the client's click, and shows them only while the page is hidden", async () => {
    let hidden = false;
    const { alerts, shown } = alertsAnswering("granted");
    centre(alerts, () => hidden);
    act(() => watch(null, waiting));
    expect(shown).toEqual([]);

    await openCentre(1);
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.notifications.browserOn") }));
    await waitFor(() =>
      expect(screen.getByRole("button", { name: i18next.t("client.notifications.browserOff") })).toBeInTheDocument(),
    );

    act(() => watch(waiting, priced));
    expect(shown).toEqual([]);
    hidden = true;
    act(() => watch(priced, quoteStream({ Status: "Accepted" })));
    expect(shown).toHaveLength(1);
    expect(shown[0]).toMatch(/BTC/);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.notifications.browserOff") }));
    act(() =>
      watch(quoteStream({ RequestId: "request-2", Bid: null, Ask: null }), quoteStream({ RequestId: "request-2" })),
    );
    expect(shown).toHaveLength(1);
  });

  it("says when the browser blocks notifications, and offers nothing without the notification API", async () => {
    const { alerts } = alertsAnswering("denied");
    centre(alerts);
    await openCentre();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.notifications.browserOn") }));

    expect(await screen.findByText(i18next.t("client.notifications.browserBlocked"))).toBeInTheDocument();
    expect(screen.getByText(i18next.t("client.notifications.empty"))).toBeInTheDocument();
  });

  it("offers no browser notification where the browser has none", async () => {
    const unsupported: BrowserAlerts = {
      permission: () => "unsupported",
      requestPermission: async () => "unsupported",
      show: () => {},
    };
    centre(unsupported);
    await openCentre();

    expect(screen.queryByRole("button", { name: i18next.t("client.notifications.browserOn") })).toBeNull();
  });

  it("counts on its bell before its list has loaded, and loads the list only once opened", async () => {
    centre(alertsAnswering("granted").alerts);
    act(() => watch(null, waiting));

    fireEvent.pointerEnter(bell(1));
    fireEvent.focus(bell(1));
    expect(screen.queryByRole("dialog")).toBeNull();

    await openCentre(1);
    fireEvent.click(bell(1));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    await openCentre(1);
  });

  it("shows nothing outside the notifications of a client", () => {
    const { container } = render(<NotificationCentre onShowChain={vi.fn()} />);

    expect(container).toBeEmptyDOMElement();
  });
});
