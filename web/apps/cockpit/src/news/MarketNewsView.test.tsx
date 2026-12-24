import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { MarketNewsView } from "./MarketNewsView";
import type { EconomicCalendar, VenueNews } from "./marketNews";
import { NextEventBanner } from "./NextEventBanner";

const now = Date.UTC(2026, 11, 24, 12);
const at = (hours: number) => new Date(now + hours * 3_600_000).toISOString();

const calendar: EconomicCalendar = {
  events: [
    { kind: "GrossDomesticProduct", scheduledAt: at(-2), source: "bureau-of-economic-analysis" },
    { kind: "CentralBankDecision", scheduledAt: at(3), source: "federal-reserve" },
  ],
  unavailableKinds: ["Inflation", "Employment"],
};
const bitcoinNews: VenueNews = {
  announcements: [
    {
      venue: "Deribit",
      kind: "Maintenance",
      title: "Scheduled <b>maintenance</b>",
      link: "https://www.deribit.com/a",
      publishedAt: at(-5),
    },
    { venue: "OKX", kind: "Delisting", title: "BTC contract delisted", link: null, publishedAt: at(-30) },
  ],
  unavailableVenues: ["Bybit"],
};
const everyNews: VenueNews = {
  announcements: [
    { venue: "Bybit", kind: "Delisting", title: "DOGE options delisted", link: null, publishedAt: at(-1) },
  ],
  unavailableVenues: [],
};

type Answers = { calendar?: EconomicCalendar | number; bitcoin?: VenueNews | number };

function gateway({ calendar: events = calendar, bitcoin = bitcoinNews }: Answers = {}) {
  const answer = (body: unknown) =>
    typeof body === "number" ? new Response(null, { status: body }) : new Response(JSON.stringify(body));
  const read = vi.fn(async (path: string) => {
    if (path.includes("economic-events")) {
      return answer(events);
    }
    return answer(path.endsWith("underlying=BTC") ? bitcoin : everyNews);
  });
  vi.stubGlobal("fetch", read);
  return read;
}

function show(element: React.ReactNode) {
  render(
    <DeskClockContext value={{ now: () => now }}>
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        {element}
      </QueryClientProvider>
    </DeskClockContext>,
  );
}

const section = (title: string) => within(screen.getByRole("region", { name: title }));
const calendarSection = () => section(i18next.t("news.calendar.title"));
const venuesSection = () => section(i18next.t("news.venues.title"));

const headersOf = (view: ReturnType<typeof section>) =>
  view.getAllByRole("columnheader").map((header) => header.textContent);

describe("the news view", () => {
  beforeEach(() => void i18next.changeLanguage("en"));
  afterEach(() => {
    vi.unstubAllGlobals();
    void i18next.changeLanguage("fr");
  });

  it("lists the events ahead with the time left, and names the dates it cannot follow", async () => {
    gateway();
    show(<MarketNewsView underlyingSymbol="BTC" />);

    const event = await calendarSection().findByRole("row", { name: /Fed decision/ });
    expect(event).toHaveTextContent("in 3 hr.");
    expect(calendarSection().queryByText("US gross domestic product")).toBeNull();
    expect(calendarSection().getByRole("status")).toHaveTextContent("Dates unavailable: US inflation, US employment");
    expect(calendarSection().getByText(/not endorsed or certified by the Federal Reserve Bank/)).toBeInTheDocument();
  });

  it("shows each list in its place once read, and only a waiting line before", async () => {
    gateway();
    show(<MarketNewsView underlyingSymbol="BTC" />);

    expect(screen.getByRole("region", { name: "News" })).toContainElement(
      screen.getByRole("heading", { name: "News" }),
    );
    expect(calendarSection().getByRole("status", { name: "Reading the calendar…" })).toBeInTheDocument();
    expect(venuesSection().getByRole("status", { name: "Reading the announcements…" })).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.queryByText("No event announced")).toBeNull();
    expect(screen.queryByText("No announcement")).toBeNull();

    await calendarSection().findByRole("table", { name: "Economic calendar" });
    await venuesSection().findByRole("table", { name: "Venue announcements" });
    expect(headersOf(calendarSection())).toEqual(["Event", "Date, in your time", "In"]);
    expect(headersOf(venuesSection())).toEqual(["Venue", "About", "Announcement", "Published"]);
    expect(screen.queryByRole("status", { name: /Reading/ })).toBeNull();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.queryByText("No event announced")).toBeNull();
    expect(screen.queryByText("No announcement")).toBeNull();
  });

  it("shows the text of a venue as text, with a link only when it gives one", async () => {
    gateway();
    show(<MarketNewsView underlyingSymbol="BTC" />);

    const link = await venuesSection().findByRole("link", { name: "Scheduled <b>maintenance</b>" });
    expect(link).toHaveAttribute("href", "https://www.deribit.com/a");
    expect(link).toHaveAttribute("rel", "noopener noreferrer");
    expect(venuesSection().getAllByRole("link")).toHaveLength(1);
    expect(venuesSection().getByRole("row", { name: /OKX/ })).toHaveTextContent(
      "DelistingBTC contract delistedyesterday",
    );
    expect(venuesSection().getByRole("status")).toHaveTextContent("Venues that cannot be read: Bybit");
  });

  it("widens to every underlying when the trader asks", async () => {
    const read = gateway();
    show(<MarketNewsView underlyingSymbol="BTC" />);
    await venuesSection().findByRole("row", { name: /OKX/ });

    fireEvent.click(venuesSection().getByRole("checkbox", { name: "BTC only" }));

    expect(await venuesSection().findByRole("row", { name: /DOGE options delisted/ })).toBeInTheDocument();
    expect(read).toHaveBeenLastCalledWith("/api/market-news/venue-announcements?days=7", expect.anything());
    expect(venuesSection().queryByRole("status")).toBeNull();
  });

  it("tells an empty period from news it could not read", async () => {
    gateway({ calendar: { events: [], unavailableKinds: [] }, bitcoin: 503 });
    show(<MarketNewsView underlyingSymbol="BTC" />);

    await waitFor(() => expect(calendarSection().getByText("No event announced")).toBeInTheDocument());
    await waitFor(() => expect(venuesSection().getByRole("alert")).toHaveTextContent("Announcements unavailable"));
    expect(calendarSection().getByText("Nothing in the next three months.")).toBeInTheDocument();
    expect(calendarSection().queryByRole("alert")).toBeNull();
    expect(calendarSection().queryByRole("status")).toBeNull();
    expect(venuesSection().getByRole("alert")).toHaveTextContent("Retrying automatically.");
    expect(venuesSection().queryByText("No announcement")).toBeNull();
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("says when the calendar itself cannot be read, and when a week is quiet", async () => {
    gateway({ calendar: 503, bitcoin: { announcements: [], unavailableVenues: [] } });
    show(<MarketNewsView underlyingSymbol="BTC" />);

    await waitFor(() => expect(calendarSection().getByRole("alert")).toHaveTextContent("Calendar unavailable"));
    await waitFor(() => expect(venuesSection().getByText("No announcement")).toBeInTheDocument());
    expect(calendarSection().getByRole("alert")).toHaveTextContent("Retrying automatically.");
    expect(calendarSection().queryByText("No event announced")).toBeNull();
    expect(venuesSection().getByText("Nothing for seven days.")).toBeInTheDocument();
    expect(venuesSection().queryByRole("alert")).toBeNull();
    expect(screen.queryByRole("table")).toBeNull();
  });
});

describe("the banner of the next event", () => {
  beforeEach(() => void i18next.changeLanguage("en"));
  afterEach(() => {
    vi.unstubAllGlobals();
    void i18next.changeLanguage("fr");
  });
  const eventIn = (hours: number): EconomicCalendar => ({
    events: [{ kind: "CentralBankDecision", scheduledAt: at(hours), source: "federal-reserve" }],
    unavailableKinds: [],
  });
  const banner = () => screen.findByRole("complementary", { name: "Next event" });

  it("announces the next event with the time left and leads to the news", async () => {
    gateway({ calendar: eventIn(3) });
    show(<NextEventBanner />);

    expect(await banner()).toHaveTextContent("Fed decisionin 3 hr.");
    expect(await banner()).toHaveAttribute("data-imminent", "false");
    expect(within(await banner()).getByRole("link", { name: "See the news" })).toHaveAttribute("href", "/news");
  });

  it("stands out in the last hour", async () => {
    gateway({ calendar: eventIn(1) });
    show(<NextEventBanner />);

    expect(await banner()).toHaveAttribute("data-imminent", "true");
  });

  it("stays away when nothing comes within a day", async () => {
    const read = gateway({ calendar: eventIn(25) });
    show(<NextEventBanner />);

    await waitFor(() => expect(read).toHaveBeenCalled());
    expect(screen.queryByRole("complementary")).toBeNull();
  });
});
