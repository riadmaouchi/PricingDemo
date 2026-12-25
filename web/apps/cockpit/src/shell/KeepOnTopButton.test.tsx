import { clearMocks, mockIPC } from "@tauri-apps/api/mocks";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { cockpitViewMessages } from "../i18n/cockpitViewMessages";
import { KeepOnTopButton } from "./KeepOnTopButton";
import { toastOnDemand } from "./toastOnDemand";

const { keepOnTop, notOnTop } = cockpitViewMessages.fr.panelWindow;
const button = () => screen.getByRole("button", { name: keepOnTop });
const pressed = (isPressed: boolean) => expect(button()).toHaveAttribute("aria-pressed", String(isPressed));

describe("window kept above the others", () => {
  beforeEach(() => window.sessionStorage.clear());
  afterEach(clearMocks);

  it("is offered in the desktop cockpit only, since a browser cannot do it", () => {
    render(<KeepOnTopButton />);

    expect(screen.queryByRole("button")).toBeNull();
  });

  it("asks the desktop cockpit to keep the window on top, then to let it go", async () => {
    const asked = vi.fn();
    mockIPC((command, parameters) => asked(command, parameters));
    render(<KeepOnTopButton runsInTheDesktopCockpit />);
    pressed(false);

    fireEvent.click(button());
    await waitFor(() => pressed(true));
    expect(asked).toHaveBeenLastCalledWith("keep_on_top", { onTop: true });

    fireEvent.click(button());
    await waitFor(() => pressed(false));
    expect(asked).toHaveBeenLastCalledWith("keep_on_top", { onTop: false });
  });

  it("still tells that the window is on top once its page is loaded again", async () => {
    mockIPC(() => null);
    const { unmount } = render(<KeepOnTopButton runsInTheDesktopCockpit />);
    fireEvent.click(button());
    await waitFor(() => pressed(true));
    unmount();

    const again = render(<KeepOnTopButton runsInTheDesktopCockpit />);
    pressed(true);
    fireEvent.click(button());
    await waitFor(() => pressed(false));
    again.unmount();

    render(<KeepOnTopButton runsInTheDesktopCockpit />);
    pressed(false);
  });

  it("says so and changes nothing when the desktop cockpit refuses", async () => {
    const error = vi.spyOn(toastOnDemand, "error").mockImplementation(() => {});
    mockIPC(() => Promise.reject(new Error("refused")));
    render(<KeepOnTopButton runsInTheDesktopCockpit />);

    fireEvent.click(button());

    await waitFor(() => expect(error).toHaveBeenCalledExactlyOnceWith(notOnTop));
    pressed(false);
    expect(window.sessionStorage).toHaveLength(0);
  });
});
