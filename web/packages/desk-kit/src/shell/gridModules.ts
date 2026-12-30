import {
  CellStyleModule,
  ClientSideRowModelModule,
  ColumnApiModule,
  ColumnAutoSizeModule,
  HighlightChangesModule,
  InfiniteRowModelModule,
  type Module,
  ModuleRegistry,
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
  ScrollApiModule,
  TooltipModule,
  ...(import.meta.env.DEV ? [ValidationModule] : []),
];

export function registerDeskGridModules(): void {
  ModuleRegistry.registerModules(deskGridModules);
}
