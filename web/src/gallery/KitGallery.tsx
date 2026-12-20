import { InboxIcon } from "lucide-react";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { useDeskTheme } from "../shell/deskTheme";
import { ThemeToggle } from "../shell/ThemeToggle";
import "./KitGallery.css";

export const buttonVariants = ["default", "secondary", "outline", "ghost", "destructive", "link"] as const;
export const buttonSizes = ["xs", "sm", "default", "lg"] as const;
export const badgeVariants = ["default", "secondary", "outline", "destructive"] as const;

function Section({ title, children }: Readonly<{ title: string; children: React.ReactNode }>) {
  return (
    <section className="kit-gallery-section" aria-label={title}>
      <h2>{title}</h2>
      <div className="kit-gallery-row">{children}</div>
    </section>
  );
}

export function KitGallery() {
  const { preference, setPreference } = useDeskTheme();
  return (
    <main className="kit-gallery">
      <header className="kit-gallery-header">
        <h1>Kit</h1>
        <ThemeToggle preference={preference} onChange={setPreference} />
      </header>
      <Section title="Buttons">
        {buttonVariants.map((variant) => (
          <Button key={variant} variant={variant}>
            {variant}
          </Button>
        ))}
        <Button disabled>disabled</Button>
      </Section>
      <Section title="Button sizes">
        {buttonSizes.map((size) => (
          <Button key={size} size={size}>
            {size}
          </Button>
        ))}
      </Section>
      <Section title="Badges">
        {badgeVariants.map((variant) => (
          <Badge key={variant} variant={variant}>
            {variant}
          </Badge>
        ))}
      </Section>
      <Section title="Segmented control">
        <ToggleGroup type="single" defaultValue="both" aria-label="Sides">
          <ToggleGroupItem value="call">Calls</ToggleGroupItem>
          <ToggleGroupItem value="both">Both</ToggleGroupItem>
          <ToggleGroupItem value="put">Puts</ToggleGroupItem>
        </ToggleGroup>
      </Section>
      <Section title="Input">
        <Input aria-label="Quantity" defaultValue="10" />
        <Input aria-label="Invalid quantity" aria-invalid defaultValue="-1" />
      </Section>
      <Section title="States">
        <EmptyState icon={<InboxIcon size={18} />} title="Nothing yet" hint="Requests show here once a client asks." />
        <EmptyState tone="error" title="Unavailable" hint="The service does not answer; the view tries again." />
        <LoadingState label="Loading" />
      </Section>
    </main>
  );
}
