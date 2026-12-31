import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { glossaryMessages } from "../i18n/glossaryMessages";
import { Glossary } from "./Glossary";
import { glossaryTerms } from "./glossaryTerms";

await import("./GlossaryPopover");

describe("glossary of the client", () => {
  it("keeps its name when its text is hidden on a phone", () => {
    render(<Glossary />);

    expect(screen.getByRole("button", { name: i18next.t("client.glossary.title") })).toHaveAttribute(
      "aria-label",
      i18next.t("client.glossary.title"),
    );
  });

  it("opens from the header on every term of the client vocabulary, named and explained", async () => {
    render(<Glossary />);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.glossary.title") }));

    const glossary = await screen.findByRole("dialog");
    const terms = Array.from(glossary.querySelectorAll(".glossary-term"), (term) => [
      term.querySelector("dt")?.textContent,
      term.querySelector("dd")?.textContent,
    ]);
    expect(terms.map(([name]) => name)).toEqual(
      glossaryTerms.map((term) => i18next.t(`client.glossary.terms.${term}.name`)),
    );
    expect(terms.every(([, meaning]) => (meaning ?? "").length > 20)).toBe(true);
    expect(within(glossary).getByRole("heading", { name: i18next.t("client.glossary.title") })).toBeInTheDocument();
  });

  it("loads its terms only when the client opens it, and closes and opens again from the same button", async () => {
    render(<Glossary />);
    const trigger = () => screen.getByRole("button", { name: i18next.t("client.glossary.title") });

    fireEvent.pointerEnter(trigger());
    fireEvent.focus(trigger());
    expect(screen.queryByRole("dialog")).toBeNull();

    fireEvent.click(trigger());
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
    fireEvent.click(trigger());
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    fireEvent.click(trigger());
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
  });

  it("explains each term in both languages, differently", () => {
    for (const term of glossaryTerms) {
      expect(glossaryMessages.en.client.glossary.terms[term].meaning).not.toBe(
        glossaryMessages.fr.client.glossary.terms[term].meaning,
      );
    }
  });
});
