import "react-grid-layout/css/styles.css";
import "./WorkspaceView.css";
import {
  ArrowDownIcon,
  ArrowLeftIcon,
  ArrowRightIcon,
  ArrowUpIcon,
  ChevronsDownIcon,
  ChevronsUpIcon,
  MaximizeIcon,
  MinimizeIcon,
  MinusIcon,
  Move3dIcon,
  PlusIcon,
  XIcon,
} from "lucide-react";
import { type ReactNode, Suspense, useRef, useState } from "react";
import ReactGridLayout, { useContainerWidth } from "react-grid-layout";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { useFullScreen } from "./useFullScreen";
import { useNarrowScreen } from "./useNarrowScreen";
import type { WidgetKind } from "./widgetKinds";
import { addWorkspaceMessages } from "./workspaceMessages";
import {
  activateWorkspace,
  activeWorkspaceOf,
  addWidget,
  canAddWidget,
  createWorkspace,
  deleteWorkspace,
  gridColumns,
  mostWidgetsPerWorkspace,
  mostWorkspaces,
  nudgeWidget,
  placeWidgets,
  removeWidget,
  renameWorkspace,
  resetWorkspace,
  type UserWorkspaces,
  type WorkspaceWidget,
  widgetsInReadingOrder,
} from "./workspaces";

addWorkspaceMessages();

const rowHeightInPixels = 24;

export type WorkspaceModel = { name: string; widgetsOf: (idOf: () => string) => WorkspaceWidget[] };

const noModel: readonly WorkspaceModel[] = [];

type WorkspaceViewProps = {
  workspaces: UserWorkspaces;
  offeredKinds: readonly WidgetKind[];
  onChange: (change: (current: UserWorkspaces) => UserWorkspaces) => void;
  renderWidget: (kind: WidgetKind, widget: WorkspaceWidget) => ReactNode;
  controlOf?: ((widget: WorkspaceWidget) => ReactNode) | undefined;
  newId: () => string;
  defaultsOf?: (() => UserWorkspaces) | undefined;
  models?: readonly WorkspaceModel[] | undefined;
};

export function WorkspaceView({
  workspaces,
  offeredKinds,
  onChange,
  renderWidget,
  controlOf,
  newId,
  defaultsOf,
  models = noModel,
}: Readonly<WorkspaceViewProps>) {
  const { t } = useTranslation();
  const { width, containerRef, mounted } = useContainerWidth();
  const active = activeWorkspaceOf(workspaces);
  const [renaming, setRenaming] = useState<string | null>(null);
  const shownWidgets = active.widgets.filter((widget) => offeredKinds.includes(widget.kind));
  const isNarrow = useNarrowScreen();
  const workspaceElement = useRef<HTMLElement>(null);
  const fullScreen = useFullScreen(workspaceElement);
  return (
    <section ref={workspaceElement} className="workspace" aria-label={t("workspaces.title")}>
      <div className="workspace-bar">
        <div role="tablist" aria-label={t("workspaces.list")} className="workspace-tabs">
          {workspaces.workspaces.map((workspace) => (
            <button
              key={workspace.id}
              type="button"
              role="tab"
              aria-selected={workspace.id === active.id}
              className="workspace-tab"
              onClick={() => onChange((current) => activateWorkspace(current, workspace.id))}
            >
              {workspace.name}
            </button>
          ))}
        </div>
        <Button
          variant="ghost"
          size="sm"
          disabled={workspaces.workspaces.length >= mostWorkspaces}
          onClick={() =>
            onChange((current) =>
              createWorkspace(current, t("workspaces.defaultName", { count: current.workspaces.length + 1 }), newId()),
            )
          }
        >
          <PlusIcon />
          {t("workspaces.create")}
        </Button>
        {models.length > 0 && (
          <label className="workspace-add">
            {t("workspaces.startFrom")}
            <select
              value=""
              disabled={workspaces.workspaces.length >= mostWorkspaces}
              onChange={(event) => {
                const model = models.find((offered) => offered.name === event.target.value);
                if (model) {
                  onChange((current) => createWorkspace(current, model.name, newId(), model.widgetsOf(newId)));
                }
              }}
            >
              <option value="">{t("workspaces.chooseModel")}</option>
              {models.map((model) => (
                <option key={model.name} value={model.name}>
                  {model.name}
                </option>
              ))}
            </select>
          </label>
        )}
        {renaming === active.id ? (
          <form
            className="workspace-rename"
            onSubmit={(event) => {
              event.preventDefault();
              const name = new FormData(event.currentTarget).get("name");
              onChange((current) => renameWorkspace(current, active.id, typeof name === "string" ? name : ""));
              setRenaming(null);
            }}
          >
            <input name="name" defaultValue={active.name} aria-label={t("workspaces.name")} maxLength={40} />
            <Button type="submit" size="sm">
              {t("workspaces.save")}
            </Button>
          </form>
        ) : (
          <Button variant="ghost" size="sm" onClick={() => setRenaming(active.id)}>
            {t("workspaces.rename")}
          </Button>
        )}
        {defaultsOf && (
          <Button
            variant="ghost"
            size="sm"
            onClick={() => onChange((current) => resetWorkspace(current, active.id, defaultsOf()))}
          >
            {t("workspaces.reset")}
          </Button>
        )}
        {fullScreen.canFullScreen && (
          <Button variant="ghost" size="sm" aria-pressed={fullScreen.isFullScreen} onClick={fullScreen.toggle}>
            {fullScreen.isFullScreen ? <MinimizeIcon /> : <MaximizeIcon />}
            {t(fullScreen.isFullScreen ? "workspaces.leaveFullScreen" : "workspaces.fullScreen")}
          </Button>
        )}
        <Button
          variant="ghost"
          size="sm"
          disabled={workspaces.workspaces.length <= 1}
          onClick={() => onChange((current) => deleteWorkspace(current, active.id))}
        >
          {t("workspaces.delete")}
        </Button>
        <label className="workspace-add">
          {t("workspaces.addWidget")}
          <select
            value=""
            disabled={active.widgets.length >= mostWidgetsPerWorkspace}
            onChange={(event) => {
              const kind = offeredKinds.find((offered) => offered === event.target.value);
              if (kind) {
                onChange((current) => addWidget(current, kind, newId()));
              }
            }}
          >
            <option value="">{t("workspaces.chooseWidget")}</option>
            {offeredKinds.map((kind) => (
              <option key={kind} value={kind} disabled={!canAddWidget(active, kind)}>
                {t(`workspaces.widgets.${kind}`)}
              </option>
            ))}
          </select>
        </label>
      </div>
      <div ref={containerRef} className="workspace-grid">
        {shownWidgets.length === 0 && <p className="panel-hint">{t("workspaces.empty")}</p>}
        {isNarrow && (
          <ol className="workspace-stack" aria-label={active.name}>
            {widgetsInReadingOrder(shownWidgets).map((widget) => (
              <li key={widget.id} className="workspace-stack-item">
                <WidgetFrame widget={widget} onChange={onChange} control={controlOf?.(widget)}>
                  {renderWidget(widget.kind, widget)}
                </WidgetFrame>
              </li>
            ))}
          </ol>
        )}
        {!isNarrow && mounted && (
          <ReactGridLayout
            width={width}
            layout={shownWidgets.map((widget) => ({
              i: widget.id,
              x: widget.x,
              y: widget.y,
              w: widget.width,
              h: widget.height,
            }))}
            gridConfig={{ cols: gridColumns, rowHeight: rowHeightInPixels }}
            dragConfig={{ enabled: true, handle: ".workspace-widget-handle" }}
            resizeConfig={{ enabled: true, handles: widgetEdges }}
            onLayoutChange={(layout) => onChange((current) => placeWidgets(current, layout))}
          >
            {shownWidgets.map((widget) => (
              <div key={widget.id} data-testid="workspace-widget">
                <WidgetFrame widget={widget} onChange={onChange} control={controlOf?.(widget)}>
                  {renderWidget(widget.kind, widget)}
                </WidgetFrame>
              </div>
            ))}
          </ReactGridLayout>
        )}
      </div>
    </section>
  );
}

const widgetEdges = ["e", "s", "se"] as const;

function WidgetFrame({
  widget,
  onChange,
  control,
  children,
}: Readonly<{
  widget: WorkspaceWidget;
  onChange: WorkspaceViewProps["onChange"];
  control: ReactNode;
  children: ReactNode;
}>) {
  const { t } = useTranslation();
  const title = t(`workspaces.widgets.${widget.kind}`);
  const nudge = (change: Parameters<typeof nudgeWidget>[2]) =>
    onChange((current) => nudgeWidget(current, widget.id, change));
  const controls = [
    { label: t("workspaces.moveLeft", { widget: title }), icon: <ArrowLeftIcon />, change: { x: -1 } },
    { label: t("workspaces.moveRight", { widget: title }), icon: <ArrowRightIcon />, change: { x: 1 } },
    { label: t("workspaces.moveUp", { widget: title }), icon: <ArrowUpIcon />, change: { y: -1 } },
    { label: t("workspaces.moveDown", { widget: title }), icon: <ArrowDownIcon />, change: { y: 1 } },
    { label: t("workspaces.narrower", { widget: title }), icon: <MinusIcon />, change: { width: -1 } },
    { label: t("workspaces.wider", { widget: title }), icon: <PlusIcon />, change: { width: 1 } },
    { label: t("workspaces.shorter", { widget: title }), icon: <ChevronsUpIcon />, change: { height: -1 } },
    { label: t("workspaces.taller", { widget: title }), icon: <ChevronsDownIcon />, change: { height: 1 } },
  ];
  return (
    <section className="workspace-widget-frame" aria-label={title}>
      <header className="workspace-widget-header">
        <span className="workspace-widget-handle">{title}</span>
        {control}
        <Popover>
          <PopoverTrigger
            className="workspace-widget-control"
            aria-label={t("workspaces.arrange", { widget: title })}
            title={t("workspaces.arrange", { widget: title })}
          >
            <Move3dIcon />
          </PopoverTrigger>
          <PopoverContent align="end" className="workspace-widget-arrange">
            {controls.map((control) => (
              <button
                key={control.label}
                type="button"
                className="workspace-widget-control"
                aria-label={control.label}
                title={control.label}
                onClick={() => nudge(control.change)}
              >
                {control.icon}
              </button>
            ))}
          </PopoverContent>
        </Popover>
        <button
          type="button"
          className="workspace-widget-control"
          aria-label={t("workspaces.remove", { widget: title })}
          title={t("workspaces.remove", { widget: title })}
          onClick={() => onChange((current) => removeWidget(current, widget.id))}
        >
          <XIcon />
        </button>
      </header>
      <div className="workspace-widget-body">
        <Suspense fallback={<div className="grid-skeleton" />}>{children}</Suspense>
      </div>
    </section>
  );
}
