import {
  deskOriginOf,
  type ExplorationAnswer,
  type ExplorationRequest,
} from "@pricing/desk-kit/exploration/explorationFrame";

export type ExplorationViewer = { show: (request: ExplorationRequest) => Promise<void> };

type ExplorationWindow = Pick<Window, "location" | "addEventListener"> & {
  parent: Pick<Window, "postMessage">;
};

export async function answerTheDesk(page: ExplorationWindow, startViewer: () => Promise<ExplorationViewer>) {
  const desk = deskOriginOf(page.location);
  const answer = (message: ExplorationAnswer) => page.parent.postMessage(message, desk);
  try {
    const viewer = await startViewer();
    let shown = Promise.resolve();
    page.addEventListener("message", (event: MessageEvent<ExplorationRequest>) => {
      if (event.origin !== desk || event.data?.kind !== "explore") {
        return;
      }
      shown = shown
        .then(() => viewer.show(event.data))
        .then(
          () => answer({ kind: "shown" }),
          () => answer({ kind: "failed" }),
        );
    });
    answer({ kind: "ready" });
  } catch {
    answer({ kind: "failed" });
  }
}
