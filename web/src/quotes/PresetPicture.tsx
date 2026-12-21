import "./PresetPicture.css";
import type { PayoffLeg } from "./payoff";
import { presetPictureOf } from "./presetPictures";
import type { StrategyKind } from "./strategies";

const pictureWidth = 28;
const pictureHeight = 12;

export function PresetPicture({ kind, right }: Readonly<{ kind: StrategyKind; right: PayoffLeg["right"] }>) {
  const path = presetPictureOf(kind, right, pictureWidth, pictureHeight);
  if (path === "") {
    return null;
  }
  return (
    <svg
      className="preset-picture"
      viewBox={`0 0 ${pictureWidth} ${pictureHeight}`}
      width={pictureWidth}
      height={pictureHeight}
      aria-hidden="true"
      focusable="false"
    >
      <path d={path} />
    </svg>
  );
}
