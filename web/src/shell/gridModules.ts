import {
  CellStyleModule,
  ClientSideRowModelModule,
  ColumnApiModule,
  ColumnAutoSizeModule,
  HighlightChangesModule,
  InfiniteRowModelModule,
  type Module,
  ModuleRegistry,
  RenderApiModule,
  RowStyleModule,
  TooltipModule,
  ValidationModule,
} from "ag-grid-community";

export const deskGridModules: Module[] = [
  ClientSideRowModelModule,
  InfiniteRowModelModule,
  RowStyleModule,
  CellStyleModule,
  HighlightChangesModule,
  ColumnAutoSizeModule,
  ColumnApiModule,
  RenderApiModule,
  TooltipModule,
  ...(import.meta.env.DEV ? [ValidationModule] : []),
];

export function registerDeskGridModules(): void {
  ModuleRegistry.registerModules(deskGridModules);
}
