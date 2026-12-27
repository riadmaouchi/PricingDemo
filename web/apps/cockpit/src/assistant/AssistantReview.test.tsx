import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AssistantReview, type AssistantReviewRead } from "./AssistantReview";

const text = (key: string, values = {}) => i18next.t(`assistant.review.${key}` as "assistant.review.title", values);

function openTheReview(answer: AssistantReviewRead | null) {
  const asked: string[] = [];
  vi.stubGlobal("fetch", async (path: string) => {
    asked.push(path);
    return answer === null ? new Response(null, { status: 503 }) : Response.json(answer);
  });
  const { container } = render(
    <QueryClientProvider client={new QueryClient()}>
      <AssistantReview />
    </QueryClientProvider>,
  );
  const open = () => {
    const details = container.querySelector("details") as HTMLDetailsElement;
    details.open = true;
    details.dispatchEvent(new Event("toggle"));
  };
  return { asked, open };
}

describe("AssistantReview", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("reads the last seven days only once the trader opens it, and tells how each proposal ended", async () => {
    const { asked, open } = openTheReview({
      tokens: [
        { day: "2026-12-27", tokens: 400 },
        { day: "2026-12-28", tokens: 250 },
      ],
      actions: [
        { action: "WidenSpread", proposed: 6, accepted: 3, rejected: 2, unanswered: 0, outOfDate: 1, ranAlone: 0 },
        { action: "PullPrice", proposed: 1, accepted: 0, rejected: 0, unanswered: 1, outOfDate: 0, ranAlone: 4 },
      ],
    });
    expect(asked).toEqual([]);

    open();

    expect(await screen.findByText(text("tokens", { tokens: "650" }))).toBeInTheDocument();
    expect(asked).toEqual(["/api/trader-agent/assistant/actions/review?days=7"]);
    const [widening, pulling] = screen.getAllByRole("listitem");
    expect(widening).toHaveTextContent(i18next.t("assistant.settings.actions.WidenSpread"));
    expect(widening?.querySelector("span")?.textContent).toBe(
      [
        text("accepted", { accepted: 3, proposed: 6 }),
        text("rejected", { number: 2 }),
        text("outOfDate", { number: 1 }),
      ].join(" · "),
    );
    expect(pulling?.querySelector("span")?.textContent).toBe(
      [
        text("accepted", { accepted: 0, proposed: 1 }),
        text("unanswered", { number: 1 }),
        text("ranAlone", { number: 4 }),
      ].join(" · "),
    );
    expect(screen.queryByText(text("nothingProposed"))).not.toBeInTheDocument();
  });

  it("says when the assistant proposed nothing", async () => {
    openTheReview({ tokens: [], actions: [] }).open();

    expect(await screen.findByText(text("nothingProposed"))).toBeInTheDocument();
    expect(screen.queryByRole("list")).not.toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("says when the review cannot be read", async () => {
    openTheReview(null).open();

    expect(await screen.findByRole("alert")).toHaveTextContent(text("unreadable"));
  });
});
