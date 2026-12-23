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
  ScrollApiModule,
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
  ScrollApiModule,
  TooltipModule,
  ...(import.meta.env.DEV ? [ValidationModule] : []),
];

export function registerDeskGridModules(): void {
  ModuleRegistry.registerModules(deskGridModules);
}
