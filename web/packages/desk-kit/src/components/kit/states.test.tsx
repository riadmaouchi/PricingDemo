import { render, screen } from "@testing-library/react";
import { EmptyState } from "./EmptyState";
import { LoadingState } from "./LoadingState";

describe("states of a view", () => {
  it("an empty view says what is missing and why, quietly", () => {
    render(
      <EmptyState
        title="Nothing yet"
        hint="Requests show here once asked"
        action={<button type="button">Ask</button>}
      />,
    );

    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByText("Nothing yet").closest(".empty-state")).toHaveClass("empty-state--empty");
    expect(screen.getByRole("button", { name: "Ask" }).parentElement).toHaveClass("empty-state-action");
  });

  it("a view in error announces itself", () => {
    render(<EmptyState tone="error" title="Unavailable" hint="The service does not answer" />);

    expect(screen.getByRole("alert")).toHaveClass("empty-state--error");
    expect(screen.getByRole("alert")).toHaveTextContent("UnavailableThe service does not answer");
  });

  it("a loading view is a named status with as many lines as asked", () => {
    render(<LoadingState label="Loading positions" lines={5} />);

    const status = screen.getByRole("status", { name: "Loading positions" });
    expect(status.querySelectorAll(".loading-state-line")).toHaveLength(5);
  });

  it("a loading view shows three lines by default", () => {
    render(<LoadingState label="Loading" />);

    expect(screen.getByRole("status").querySelectorAll(".loading-state-line")).toHaveLength(3);
  });
});
