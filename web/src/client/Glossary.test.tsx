import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { clientMessages } from "../i18n/clientMessages";
import { Glossary, glossaryTerms } from "./Glossary";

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

  it("explains each term in both languages, differently", () => {
    for (const term of glossaryTerms) {
      expect(clientMessages.en.client.glossary.terms[term].meaning).not.toBe(
        clientMessages.fr.client.glossary.terms[term].meaning,
      );
    }
  });
});
