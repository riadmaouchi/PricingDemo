import { screen } from "@testing-library/react";
import { startDesk } from "./startDesk";

describe("start of a desk page", () => {
  afterEach(() => {
    document.body.innerHTML = "";
  });

  it("renders the application into the root of the page", async () => {
    document.body.innerHTML = '<div id="root"></div>';

    startDesk(<p>desk ready</p>);

    expect(await screen.findByText("desk ready")).toBeInTheDocument();
    expect(document.getElementById("root")).toContainElement(screen.getByText("desk ready"));
  });

  it("renders nothing on a page without a root", () => {
    document.body.innerHTML = "<main></main>";

    startDesk(<p>never shown</p>);

    expect(screen.queryByText("never shown")).toBeNull();
  });
});
