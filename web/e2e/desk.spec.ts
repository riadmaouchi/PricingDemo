import { expect, test, type WebSocket } from "@playwright/test";
import {
  blotterRowOf,
  buyAtTheAsk,
  chooseTheTestExpiry,
  holdToTrade,
  inspectTheStrikeNearestTheSpot,
  requestDetailOf,
  showTheSettledRequests,
} from "./desk";
import { deskView, signInAsTrader, viewSettled } from "./signIn";

const mostSecondsFromTheValuationToTheScreen = 1;

test.beforeEach(async ({ page }) => {
  await signInAsTrader(page);
  await deskView(page, "Chaîne d'options").click();
});

test("a trader sees the nearest bitcoin chain valued live", { tag: "@smoke" }, async ({ page }) => {
  const spot = page.getByTestId("spot-price");
  await expect(spot).toHaveText(/\d/);
  await expect(page.getByText("Temps réel").first()).toBeVisible();
  await expect(
    page
      .getByRole("grid")
      .getByRole("row")
      .filter({ has: page.getByRole("gridcell") })
      .first(),
  ).toBeVisible();
  await expect(
    page.getByRole("region", { name: "Détail de l'option" }).getByRole("row", { name: /^Théorique\s+\d/ }),
  ).toContainText(/\d/);

  const firstSequence = await page.getByText(/^Séquence \d+$/).textContent();
  await expect(page.getByText(/^Séquence \d+$/)).not.toHaveText(firstSequence ?? "", { timeout: 20_000 });
});

test("a price valued by the engine is on the screen within the budget", { tag: "@smoke" }, async ({ page }) => {
  test.setTimeout(90_000);
  const report = await page.waitForRequest((request) => new URL(request.url()).pathname === "/bff/screen-delays", {
    timeout: 60_000,
  });
  const delays = (report.postDataJSON() as { since: string; seconds: number }[])
    .filter((delay) => delay.since === "valuation")
    .map((delay) => delay.seconds)
    .sort((left, right) => left - right);
  const median = delays[Math.floor(delays.length / 2)] ?? Number.POSITIVE_INFINITY;

  test.info().annotations.push({ type: "delay up to the screen", description: `${delays.join(", ")} s` });
  expect(median, `delays since the valuation: ${delays.join(", ")} s`).toBeLessThan(
    mostSecondsFromTheValuationToTheScreen,
  );
  expect((await report.response())?.status()).toBe(204);
});

for (const width of [1280, 1600]) {
  test(`the top bar keeps the account menu on screen at ${width} px`, { tag: "@nightly" }, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });

    const account = page.getByRole("button", { name: /^Compte de / });
    await expect(account).toBeInViewport({ ratio: 1 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  });
}

for (const view of ["Chaîne d'options", "Mes espaces", "Demandes de prix"]) {
  test(`every band of the cockpit keeps its height and the view takes the rest, on ${view}`, {
    tag: "@nightly",
  }, async ({ page }) => {
    await deskView(page, view).click();

    const heights = await page
      .locator(".terminal > *")
      .evaluateAll((bands) =>
        bands.map((band) => [String(band.className).split(" ")[0], band.getBoundingClientRect().height]),
      );
    expect(heights.filter(([, height]) => Number(height) > 0 && Number(height) < 24)).toEqual([]);
    expect(Number(heights.find(([band]) => band === "terminal-main")?.[1])).toBeGreaterThan(400);
    if (view !== "Demandes de prix") {
      await expect(page.getByRole("radiogroup", { name: "Échéance" })).toBeInViewport();
    }
  });
}

test("the chain starts at the top: its first row within 200 px at 1600 by 900, tools in its header, no figure cut", {
  tag: "@nightly",
}, async ({ page }) => {
  await page.setViewportSize({ width: 1600, height: 900 });
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await expect(page.locator(".top-bar").getByTestId("spot-price")).toBeVisible();
  const smile = page.getByRole("button", { name: "Smile", exact: true });
  if ((await smile.getAttribute("aria-pressed")) === "true") {
    await smile.click();
  }
  await expect(
    page.locator(".board-grid .ag-header").getByRole("toolbar", { name: "Disposition de la chaîne" }),
  ).toBeVisible();
  const firstRow = page.locator(".board-grid .ag-grid-scrolling-container .ag-row").first();
  await expect(firstRow).toBeVisible();

  const riskStripHeight = (await page.locator(".risk-strip").boundingBox())?.height ?? 0;
  const firstRowTop = (await firstRow.boundingBox())?.y ?? Number.POSITIVE_INFINITY;
  expect(firstRowTop).toBeLessThanOrEqual(200 + Math.max(0, riskStripHeight - 38));
  const cutFigures = await page
    .locator(".board-grid .ag-cell-value")
    .evaluateAll((cells) =>
      cells.filter((cell) => cell.scrollWidth > cell.clientWidth + 1).map((cell) => cell.textContent),
    );
  expect(cutFigures).toEqual([]);
});

test("a chain and a view have their own address, which a link opens and the back button returns to", {
  tag: "@nightly",
}, async ({ page }) => {
  const expiry = await chooseTheTestExpiry(page);
  await expect(page).toHaveURL(/\/chain\/BTC\/\d{4}-\d{2}-\d{2}$/);
  const chainAddress = new URL(page.url()).pathname;

  await deskView(page, "Marchés").click();
  await expect(page).toHaveURL(/\/markets$/);
  await page.goBack();
  await expect(page).toHaveURL(new RegExp(`${chainAddress}$`));
  await expect(page.getByRole("radio", { name: "Chaîne d'options", checked: true })).toBeVisible();
  await expect(page.getByRole("radiogroup", { name: "Échéance" }).getByRole("radio", { checked: true })).toContainText(
    expiry,
  );

  await page.goto("/chain/ETH");
  await expect(page.locator(".ticker-symbol")).toHaveText("ETH");
  await expect(page).toHaveURL(/\/chain\/ETH\/\d{4}-\d{2}-\d{2}$/);
});

test("a trader finds ether with the autocomplete and its nearest expiry opens", { tag: "@smoke" }, async ({ page }) => {
  await page.getByRole("combobox", { name: "Changer de sous-jacent" }).click();
  await page.getByRole("combobox", { name: "Sous-jacent", exact: true }).fill("et");
  await expect(page.getByRole("listbox").getByRole("option")).toHaveText(["ETH"]);
  await page.keyboard.press("Enter");

  await expect(page.getByRole("combobox", { name: "Changer de sous-jacent" })).toHaveText(/ETH/);
  await expect(page.locator(".ticker-symbol")).toHaveText("ETH");
  await expect(page.getByRole("radiogroup", { name: "Échéance" }).getByRole("radio", { checked: true })).toHaveCount(1);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await expect(page.getByText("Chaîne échue")).toHaveCount(0);
});

test("the chosen theme is applied to the whole desk and kept after a reload", { tag: "@nightly" }, async ({ page }) => {
  await expect(page.locator("html")).toHaveAttribute("data-theme", "terminal");

  await page.getByRole("button", { name: /^Compte de / }).click();
  await page.getByRole("radiogroup", { name: "Thème" }).getByRole("radio", { name: "Jour" }).click();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "day");
  const lightBackground = await page.locator("body").evaluate((body) => getComputedStyle(body).backgroundColor);

  await page.reload();

  await expect(page.locator("html")).toHaveAttribute("data-theme", "day");
  expect(await page.locator("body").evaluate((body) => getComputedStyle(body).backgroundColor)).toBe(lightBackground);
});

test("a pinned chain stays one click away in the favourite tabs", { tag: "@nightly" }, async ({ page }, testInfo) => {
  const [pinned, other] = testInfo.project.name === "webkit" ? (["ETH", "BTC"] as const) : (["BTC", "ETH"] as const);
  const chooseUnderlying = async (symbol: string) => {
    await page.getByRole("combobox", { name: "Changer de sous-jacent" }).click();
    await page.getByRole("combobox", { name: "Sous-jacent", exact: true }).fill(symbol.toLowerCase().slice(0, 2));
    await page.getByRole("listbox").getByRole("option", { name: symbol, exact: true }).click();
    await expect(page.locator(".ticker-symbol")).toHaveText(symbol);
  };
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseUnderlying(pinned);
  const unpin = page.getByRole("button", { name: "Retirer la chaîne des favoris" });
  await viewSettled(page);
  if (await unpin.isVisible()) {
    await unpin.click();
  }

  const pinnedTabs = page
    .getByRole("navigation", { name: "Chaînes favorites" })
    .getByRole("button", { name: new RegExp(`^${pinned} `) });
  const pinnedBefore = await pinnedTabs.count();
  await page.getByRole("button", { name: "Ajouter la chaîne aux favoris" }).click();
  await expect(pinnedTabs).toHaveCount(pinnedBefore + 1);
  const favourite = pinnedTabs.last();
  await expect(page.getByTestId(new RegExp(`^favourite-spot-${pinned}`)).first()).toHaveText(/\d/);
  await chooseUnderlying(other);

  await favourite.click();

  await expect(page.locator(".ticker-symbol")).toHaveText(pinned);
  await unpin.click();
  await expect(pinnedTabs).toHaveCount(pinnedBefore);
});

test("the referential view browses listed contracts by pages", { tag: "@nightly" }, async ({ page }) => {
  await deskView(page, "Référentiel").click();

  await expect(
    page
      .getByRole("grid")
      .getByRole("row")
      .filter({ has: page.getByRole("gridcell") })
      .first(),
  ).toBeVisible();
});

test("the desk keeps at most one connection to the option chain hub while the trader switches chains, in the page or in its shared worker", {
  tag: "@nightly",
}, async ({ page }) => {
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  const openSockets = new Set<WebSocket>();
  let opened = 0;
  page.on("websocket", (socket) => {
    if (new URL(socket.url()).pathname === "/hubs/option-chains") {
      opened += 1;
      openSockets.add(socket);
      socket.on("close", () => openSockets.delete(socket));
    }
  });
  await page.reload();
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  const openedToShowTheFirstChain = opened;

  await chooseTheTestExpiry(page);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await page.getByRole("radiogroup", { name: "Échéance" }).getByRole("radio", { checked: false }).last().click();
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);

  expect(opened).toBe(openedToShowTheFirstChain);
  expect(openSockets.size).toBeLessThanOrEqual(1);
});

test("the trader reads the desk in English and keeps it after a reload", { tag: "@nightly" }, async ({ page }) => {
  await page.getByRole("button", { name: /^Compte de / }).click();
  await page.getByRole("radiogroup", { name: "Langue" }).getByRole("radio", { name: "EN" }).click();
  await page.keyboard.press("Escape");

  await expect(page.getByRole("combobox", { name: "Change underlying" })).toBeVisible();
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
  await expect(page.getByTestId("spot-price")).toHaveText(/^\D*\d{1,3}(,\d{3})*\.\d{2}$/);

  await page.reload();
  await expect(deskView(page, "Option chain")).toBeVisible();
  await page.getByRole("button", { name: /^Account of / }).click();
  await page.getByRole("radiogroup", { name: "Language" }).getByRole("radio", { name: "FR" }).click();
  await expect(deskView(page, "Chaîne d'options")).toBeVisible();
});

test("the markets view gives the composite spot of the venues that answer", { tag: "@nightly" }, async ({ page }) => {
  await deskView(page, "Marchés").click();

  await expect(
    page.getByRole("table", { name: "Indice spot composite" }).getByRole("row", { name: /^Composite/ }),
  ).toContainText(/médiane de \d+ cotations? fraîches?/, { timeout: 30_000 });
  await expect(page.getByRole("table", { name: "Cotations d'options" })).toBeVisible();
});

test("the markets view lists the spot index venue by venue and tells which venues answered the last synchronization", {
  tag: "@nightly",
}, async ({ page }) => {
  test.skip(process.env.CI !== undefined, "the simulated market of the pipeline has none of the real venues");
  await deskView(page, "Marchés").click();
  const spotIndex = page.getByRole("table", { name: "Indice spot composite" });
  await expect(spotIndex.getByRole("row", { name: /^Binance/ })).toContainText(/\d/, { timeout: 30_000 });
  await expect(spotIndex.getByRole("row", { name: /^Composite/ })).toContainText(/médiane de \d+ cotations? fraîches?/);
  await expect(
    page.getByRole("table", { name: "Cotations d'options" }).getByRole("row", { name: /^Deribit/ }),
  ).toBeVisible();
  const listings = page.getByRole("region", { name: "Listings" });
  await listings.getByRole("button", { name: /Synchroniser/ }).click();

  await expect(listings.getByText(/Dernière exécution/)).toBeVisible({ timeout: 60_000 });
  await expect(listings.getByTitle(/A répondu|Indisponible/)).toHaveCount(4);
  await expect(
    page.getByRole("region", { name: "Taux sans risque" }).getByRole("link", { name: /FRED/ }),
  ).toBeVisible();
});

test("the inspector compares the theoretical value with the venues' market and its implied volatility", {
  tag: "@nightly",
}, async ({ page }) => {
  await expect(page.getByTestId("model-volatility")).toHaveText(/\d+,\d\s%/);
  await chooseTheTestExpiry(page);
  await inspectTheStrikeNearestTheSpot(page);
  const inspector = page.getByRole("region", { name: "Détail de l'option" });

  await expect(inspector.getByRole("row", { name: /^Bid\s/ })).toContainText(/\d/, { timeout: 30_000 });
  await expect(inspector.getByRole("row", { name: /^IV mid\s/ })).toContainText(/\d+,\d\s%/);
  await expect(inspector.getByRole("row", { name: /^Théorique − mid\s/ })).toContainText(/\d/);
  await expect(page.getByRole("grid").getByRole("columnheader", { name: "IV bid" }).first()).toBeVisible();
});

test("the trader sees where the price stands against the market: smile, ticks and volatility points", {
  tag: "@nightly",
}, async ({ page }) => {
  await expect(page.getByRole("figure", { name: /Smile de volatilité/ })).toBeVisible();
  await expect(page.getByTestId("smile-chart").locator("canvas")).toBeVisible({ timeout: 30_000 });
  const position = page.getByRole("region", { name: "Position dans le marché" });
  await expect(position.getByTestId("position-Call")).toContainText(/ticks|—/);
  await expect(page.getByRole("grid").getByRole("columnheader", { name: "Ticks" }).first()).toBeVisible();
  await expect(page.getByRole("grid").getByRole("columnheader", { name: "Qté bid" }).first()).toBeVisible();
  await expect(page.locator('.ag-cell[col-id="call-BidAmount"]').filter({ hasText: /\d/ }).first()).toBeVisible({
    timeout: 30_000,
  });
});

test("a column the trader widened keeps its width while the chain ticks", { tag: "@nightly" }, async ({ page }) => {
  await chooseTheTestExpiry(page);
  const grid = page.getByRole("grid");
  await expect(grid.getByRole("gridcell").filter({ hasText: /%/ }).first()).toBeVisible({ timeout: 30_000 });
  const header = grid.locator('.ag-header-cell[col-id="call-BidPrice"]');
  const before = (await header.boundingBox())?.width ?? 0;
  const handle = header.locator(".ag-header-cell-resize");
  const handleBox = await handle.boundingBox();
  if (!handleBox) {
    throw new Error("the bid column cannot be resized");
  }
  await page.mouse.move(handleBox.x + handleBox.width / 2, handleBox.y + handleBox.height / 2);
  await page.mouse.down();
  await page.mouse.move(handleBox.x + 60, handleBox.y + handleBox.height / 2, { steps: 5 });
  await page.mouse.up();
  const widened = (await header.boundingBox())?.width ?? 0;
  expect(widened).toBeGreaterThan(before + 30);
  const sequence = page.getByText(/^Séquence \d+$/);
  const sequenceBefore = (await sequence.textContent()) ?? "";
  await expect(sequence).not.toHaveText(sequenceBefore, { timeout: 15_000 });
  await expect(sequence).not.toHaveText((await sequence.textContent()) ?? "", { timeout: 15_000 });

  expect(Math.abs(((await header.boundingBox())?.width ?? 0) - widened)).toBeLessThan(2);
});

test("the model follows the market smile and the trader reads a buy or sell signal at the chosen threshold", {
  tag: "@nightly",
}, async ({ page }) => {
  await chooseTheTestExpiry(page);
  await expect(page.locator('.ag-cell[col-id="call-BidAmount"]').filter({ hasText: /\d/ }).first()).toBeVisible({
    timeout: 30_000,
  });
  await expect(page.getByRole("grid").getByRole("columnheader", { name: "Signal" }).first()).toBeVisible();
  await page.getByLabel("Signal à partir de").selectOption("5");
  await expect(page.getByLabel("Signal à partir de")).toHaveValue("5");
  const position = page.getByRole("region", { name: "Position dans le marché" });
  await expect(position.getByText("Call", { exact: true })).toBeVisible();
  await expect(position.getByText("Put", { exact: true })).toBeVisible();
  const opportunities = page.getByRole("region", { name: "Meilleures opportunités" });
  await expect(opportunities.getByRole("button").first()).toContainText(/Achat|Vente/);
  await opportunities.getByRole("button").first().click();
  await page.reload();
  await expect(page.getByLabel("Signal à partir de")).toHaveValue("5");
});

test("a client opens a price ticket from the grid, buys at the ask and the desk blotter shows the trade", {
  tag: "@nightly",
}, async ({ page }) => {
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  const expiry = await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await expect(ticket).toBeVisible();
  await ticket.getByRole("button", { name: "5", exact: true }).click();
  await ticket.getByRole("button", { name: "Demander un prix" }).click();

  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  await buyAtTheAsk(ticket);

  await expect(ticket.getByRole("status")).toHaveText(/Achat de 5 à \d/, { timeout: 10_000 });
  const traded = await blotterRowOf(page, ticket);

  await deskView(page, "Demandes de prix").click();
  await showTheSettledRequests(page);
  await expect(traded).toContainText("Exécuté");
  await expect(traded).toContainText(/Achat \d/);
  await deskView(page, "Positions").click();
  const positions = page.getByRole("region", { name: "Positions du desk" });
  await expect(
    positions
      .getByRole("row")
      .filter({ hasText: `BTC ${expiry}` })
      .first(),
  ).toBeVisible({ timeout: 15_000 });
});

test("a client buys a call spread built from the inspected strike and the desk books both legs", {
  tag: "@nightly",
}, async ({ page }) => {
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  const expiry = await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const optionTicket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await optionTicket.getByRole("group", { name: "Stratégie" }).getByRole("button", { name: "Call spread" }).click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call spread \+1 .* C \/ −1 .* C$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();

  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  await buyAtTheAsk(ticket);
  await expect(ticket.getByRole("status")).toHaveText(/Achat de 1 à \d/, { timeout: 10_000 });

  const traded = await blotterRowOf(page, ticket);
  await deskView(page, "Demandes de prix").click();
  await showTheSettledRequests(page);
  await expect(traded).toContainText("Exécuté");
  await deskView(page, "Positions").click();
  const positions = page.getByRole("region", { name: "Positions du desk" });
  await expect(positions.getByRole("row").filter({ hasText: `BTC ${expiry}` })).not.toHaveCount(0, {
    timeout: 15_000,
  });
});

test("a client buys a calendar that sells the inspected call and buys it at the next expiry", {
  tag: "@nightly",
}, async ({ page }) => {
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const optionTicket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await optionTicket
    .getByRole("group", { name: "Stratégie" })
    .getByRole("button", { name: "Calendar" })
    .click({ timeout: 15_000 });
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Calendar −1 .* C \/ \+1 .* C$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();

  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  await buyAtTheAsk(ticket);
  await expect(ticket.getByRole("status")).toHaveText(/Achat de 1 à \d/, { timeout: 10_000 });

  const traded = await blotterRowOf(page, ticket);
  await deskView(page, "Demandes de prix").click();
  await showTheSettledRequests(page);
  await expect(traded).toContainText("Exécuté");
});

test("the trader widens, skews and then prices by hand, and the client ticket shows it when the client looks again", {
  tag: "@nightly",
}, async ({ page }) => {
  const amountIn = (text: string | null) => Number((text ?? "").replace(/[^\d,]/g, "").replace(",", "."));
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/, { timeout: 20_000 });
  const automaticAsk = amountIn(await ticket.getByRole("button", { name: /^Acheter / }).getAttribute("aria-label"));

  const request = await blotterRowOf(page, ticket);
  await deskView(page, "Demandes de prix").click();
  await expect(request).toContainText("Auto ±1 t · décalage 0 t");
  const detail = await requestDetailOf(request);
  await detail.getByRole("button", { name: "Élargir l'écart" }).click();
  await expect(request).toContainText("Auto ±2 t · décalage 0 t");
  await detail.getByRole("button", { name: "Décaler vers le haut" }).click();
  await expect(request).toContainText("Auto ±2 t · décalage 1 t");
  const manualAsk = Math.ceil(automaticAsk) + 500;
  await detail.getByLabel("Ask manuel").fill(String(manualAsk));
  await detail.getByRole("button", { name: "Coter manuellement" }).click();
  await expect(request).toContainText("Manuelle");

  await deskView(page, "Chaîne d'options").click();
  const buy = ticket.getByRole("button", { name: /^Acheter / });
  await expect.poll(async () => amountIn(await buy.getAttribute("aria-label"))).toBe(manualAsk);
  await expect(ticket.getByRole("button", { name: "Pas de prix" })).toBeDisabled();
  await holdToTrade(buy);

  await expect
    .poll(async () =>
      amountIn(
        (
          await ticket
            .getByRole("status")
            .getByText(/^Achat de \d+ à /)
            .textContent()
        )?.split(" à ")[1] ?? null,
      ),
    )
    .toBe(manualAsk);
  await deskView(page, "Demandes de prix").click();
  await showTheSettledRequests(page);
  await expect(request).toContainText("Exécuté");
  await expect(request).toContainText("Manuelle");
});

test("the trader sees what a request was priced with and raises its volatility, which lifts the client's ask", {
  tag: "@nightly",
}, async ({ page }) => {
  const amountIn = (text: string | null) => Number((text ?? "").replace(/[^\d,]/g, "").replace(",", "."));
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/, { timeout: 20_000 });
  const askBefore = amountIn(await ticket.getByRole("button", { name: /^Acheter / }).getAttribute("aria-label"));

  const request = await blotterRowOf(page, ticket);
  await deskView(page, "Demandes de prix").click();
  const detail = await requestDetailOf(request);
  const pricedWith = detail.getByRole("region", { name: "Pricé avec" });
  await expect(pricedWith.getByTestId("priced-leg")).toContainText(/\d+,\d\s?%/);
  await expect(pricedWith).toContainText(/Paramètres du desk v\d+/);
  const volatilityBefore = await pricedWith.getByTestId("priced-leg").getByRole("cell").nth(1).textContent();

  for (let step = 0; step < 4; step++) {
    await detail.getByRole("button", { name: "Monter la volatilité de 0,5 pt" }).click();
  }
  await expect(detail.getByRole("group", { name: "Vol" })).toContainText("+2,0 pt");
  await expect(pricedWith.getByTestId("priced-leg").getByRole("cell").nth(1)).not.toHaveText(volatilityBefore ?? "");
  await expect(detail).toContainText("Volatilité ajustée");

  await deskView(page, "Chaîne d'options").click();
  await expect
    .poll(async () => amountIn(await ticket.getByRole("button", { name: /^Acheter / }).getAttribute("aria-label")), {
      timeout: 20_000,
    })
    .toBeGreaterThan(askBefore);
  await ticket.getByRole("button", { name: "Annuler la demande" }).click();
});
