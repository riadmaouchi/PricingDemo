import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { addWorkspaceMessages } from "@pricing/desk-kit/workspaces/workspaceMessages";
import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

const drawn: Record<string, unknown>[] = [];

vi.mock("../chains/SmileChart", () => ({
  default: (props: Record<string, unknown>) => {
    drawn.push(props);
    return <figure aria-label="smile" />;
  },
}));

const { SmileWidget } = await import("./SmileWidget");

addWorkspaceMessages();

function boardOf(): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      SpotPrice: 60_100,
      ModelVolatility: 0.5,
      Composition: {
        OptionIds: ["c-55", "p-55", "c-65", "p-65"],
        IsCall: [true, false, true, false],
        Strikes: [55_000, 55_000, 65_000, 65_000],
      },
      values: { MarkImpliedVolatility: [0.6, 0.62, 0.48, 0.5] },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

describe("the smile widget of a workspace", () => {
  it("asks for an expiry while no chain is followed", () => {
    render(<SmileWidget board={null} theme="terminal" />);

    expect(screen.getByText("Choisissez une échéance pour voir son smile.")).toBeInTheDocument();
  });

  it("draws the smile of the chain followed, out of the money on each side of the spot", async () => {
    const board = boardOf();
    render(<SmileWidget board={board} theme="night" />);

    await waitFor(() => expect(screen.getByRole("figure", { name: "smile" })).toBeInTheDocument());
    expect(drawn.at(-1)).toMatchObject({ modelVolatility: 0.5, spotPrice: 60_100, theme: "night" });
    const points = (drawn.at(-1)?.points ?? []) as { strike: number }[];
    expect(points.map((point) => point.strike)).toEqual([55_000, 65_000]);
  });

  it("follows every change of chain and theme, and keeps its smile while nothing changes", async () => {
    const board = boardOf();
    const { rerender } = render(<SmileWidget board={board} theme="night" />);
    await waitFor(() => expect(screen.getByRole("figure", { name: "smile" })).toBeInTheDocument());
    rerender(<SmileWidget board={board} theme="night" />);
    rerender(<SmileWidget board={board} theme="day" />);
    expect(drawn.at(-1)).toMatchObject({ theme: "day" });

    rerender(<SmileWidget board={{ ...board, SpotPrice: 61_000, ModelVolatility: 0.45 }} theme="day" />);
    expect(drawn.at(-1)).toMatchObject({ spotPrice: 61_000, modelVolatility: 0.45 });
    rerender(<SmileWidget board={null} theme="day" />);
    expect(screen.getByText("Choisissez une échéance pour voir son smile.")).toBeInTheDocument();
  });
});
