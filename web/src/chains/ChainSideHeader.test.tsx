import { render, screen } from "@testing-library/react";
import { ChainSideHeader } from "./ChainSideHeader";
import { ChainGridToolsContext } from "./chainGridTools";

describe("header of a side of the chain", () => {
  it("names the side and carries the tools the grid was given", () => {
    render(
      <ChainGridToolsContext.Provider value={<button type="button">Colonnes</button>}>
        <ChainSideHeader displayName="Calls" />
      </ChainGridToolsContext.Provider>,
    );

    expect(screen.getByText("Calls")).toHaveClass("ag-header-group-text");
    expect(screen.getByRole("button", { name: "Colonnes" }).closest(".chain-side-header")).not.toBeNull();
  });

  it("names the side alone where the grid has no tools", () => {
    const { container } = render(<ChainSideHeader displayName="Calls" />);

    expect(container).toHaveTextContent(/^Calls$/);
  });
});
