import { type ReactNode, Suspense, useState } from "react";
import { LoadingState } from "@/components/kit/LoadingState";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import "./PagedView.css";

export type ViewPage = { name: string; title: string; content: () => ReactNode };

type PagedViewProps = { label: string; loadingLabel: string; pages: readonly [ViewPage, ...ViewPage[]] };

export function PagedView({ label, loadingLabel, pages }: Readonly<PagedViewProps>) {
  const [chosen, setChosen] = useState(pages[0].name);
  const shown = pages.find((page) => page.name === chosen) ?? pages[0];
  return (
    <div className="paged-view">
      <ToggleGroup
        type="single"
        value={shown.name}
        onValueChange={(name) => {
          if (name) {
            setChosen(name);
          }
        }}
        aria-label={label}
        className="paged-view-pages"
      >
        {pages.map((page) => (
          <ToggleGroupItem key={page.name} value={page.name}>
            {page.title}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
      <div className="paged-view-page">
        <Suspense fallback={<LoadingState label={loadingLabel} />}>{shown.content()}</Suspense>
      </div>
    </div>
  );
}
