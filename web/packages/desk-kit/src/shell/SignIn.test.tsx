import { render, screen } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it } from "vitest";
import { SignIn } from "./SignIn";

describe("sign-in page", () => {
  it("names the product beside its large symbol, which screen readers skip", () => {
    render(<SignIn />);

    expect(screen.getByRole("heading", { name: "MINT" })).toBeInTheDocument();
    const symbol = document.querySelector(".brand-mark");
    expect(symbol).toHaveClass("brand-mark--large");
    expect(symbol).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByText(i18next.t("signIn.pitch"))).toBeInTheDocument();
    expect(screen.getByRole("link", { name: i18next.t("signIn.action") })).toHaveAttribute("href");
  });
});
