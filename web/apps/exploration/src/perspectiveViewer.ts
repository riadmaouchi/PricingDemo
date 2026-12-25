import perspective, { init, type Table } from "@perspective-dev/client";
import engineAddress from "@perspective-dev/server/dist/wasm/perspective-server.wasm?url";
import "@perspective-dev/viewer";
import "@perspective-dev/viewer-charts";
import "@perspective-dev/viewer-datagrid";
import viewerAddress from "@perspective-dev/viewer/dist/wasm/perspective-viewer.wasm?url";
import "@perspective-dev/viewer/themes/pro-dark.css";
import "@perspective-dev/viewer/themes/pro-light.css";
import frenchTextsAddress from "@perspective-dev/viewer/themes/intl/fr.css?url";
import type { Exploration, ExplorationRequest } from "@pricing/desk-kit/exploration/explorationFrame";
import type { ExplorationViewer } from "./answerTheDesk";

const frenchTextsId = "french-texts";

function writeTextsIn(language: ExplorationRequest["language"]) {
  document.documentElement.lang = language;
  document.getElementById(frenchTextsId)?.remove();
  if (language === "fr") {
    const texts = document.createElement("link");
    texts.id = frenchTextsId;
    texts.rel = "stylesheet";
    texts.href = frenchTextsAddress;
    document.head.append(texts);
  }
}

const columnsKeyOf = (exploration: Exploration) => JSON.stringify(exploration.columns);

export async function startViewer(): Promise<ExplorationViewer> {
  await init({ viewer: fetch(viewerAddress), server: fetch(engineAddress) });
  const engine = await perspective.worker();
  const viewer = document.querySelector("perspective-viewer");
  if (!viewer) {
    throw new Error("The exploration page has no viewer");
  }
  await viewer.load(engine);
  let table: Table | undefined;
  let tablesOpened = 0;
  let columnsShown = "";

  return {
    show: async ({ exploration, isDark, language }) => {
      const theme = isDark ? "Pro Dark" : "Pro Light";
      writeTextsIn(language);
      if (table && columnsShown === columnsKeyOf(exploration)) {
        await table.replace(exploration.rows);
        await viewer.restore({ theme });
        return;
      }
      const previous = table;
      tablesOpened += 1;
      const name = `exploration-${tablesOpened}`;
      table = await engine.table(exploration.columns, { name });
      await table.replace(exploration.rows);
      columnsShown = columnsKeyOf(exploration);
      await viewer.restore({
        table: name,
        plugin: "Datagrid",
        group_by: exploration.groupedBy,
        columns: exploration.measures,
        settings: true,
        theme,
      });
      await previous?.delete({ lazy: true });
    },
  };
}
