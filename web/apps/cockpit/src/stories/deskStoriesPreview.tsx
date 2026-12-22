import { startDeskTranslations } from "@pricing/desk-kit/i18n/deskLanguage";
import type { Preview } from "@storybook/react-vite";
import { useEffect } from "react";
import { cockpitMessages } from "../i18n/cockpitMessages";
import "@pricing/desk-kit/styles.css";

startDeskTranslations("fr", cockpitMessages);

export const storyThemes = ["terminal", "night", "day"] as const;

function ThemedStory({ theme, children }: Readonly<{ theme: string; children: React.ReactNode }>) {
  useEffect(() => {
    document.documentElement.dataset.theme = theme;
  }, [theme]);
  return <div className="desk-story">{children}</div>;
}

export const deskStoriesPreview: Preview = {
  globalTypes: {
    theme: {
      description: "Theme of the desk",
      toolbar: { title: "Theme", icon: "paintbrush", items: [...storyThemes], dynamicTitle: true },
    },
  },
  initialGlobals: { theme: "terminal" },
  decorators: [
    (Story, context) => (
      <ThemedStory theme={String(context.globals.theme ?? "terminal")}>
        <Story />
      </ThemedStory>
    ),
  ],
  parameters: { a11y: { test: "error" } },
};
