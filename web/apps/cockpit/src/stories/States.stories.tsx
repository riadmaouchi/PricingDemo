import type { Meta, StoryObj } from "@storybook/react-vite";
import { CloudOffIcon, InboxIcon } from "lucide-react";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";

const meta = {
  title: "Kit/States",
  component: EmptyState,
  args: {
    icon: <InboxIcon size={18} />,
    title: "Aucune demande pour l'instant",
    hint: "Les demandes s'affichent ici dès qu'un client en fait une.",
  },
} satisfies Meta<typeof EmptyState>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Empty: Story = {};
export const Unavailable: Story = {
  args: {
    tone: "error",
    icon: <CloudOffIcon size={18} />,
    title: "Indisponible",
    hint: "Le service ne répond pas ; la vue réessaie.",
  },
};
export const Loading: Story = { render: () => <LoadingState label="Chargement" /> };
