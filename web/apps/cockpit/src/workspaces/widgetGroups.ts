export const widgetGroups = ["blue", "orange", "violet"] as const;
export type WidgetGroup = (typeof widgetGroups)[number];
