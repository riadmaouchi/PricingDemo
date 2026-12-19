import type { ReactNode } from "react";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { PricingParametersTrigger } from "./PricingParametersTrigger";

export function PricingParametersMenu({ version, children }: Readonly<{ version: number; children: ReactNode }>) {
  return (
    <Popover>
      <PopoverTrigger asChild>
        <PricingParametersTrigger version={version} />
      </PopoverTrigger>
      <PopoverContent align="end" className="pricing-parameters-popover">
        {children}
      </PopoverContent>
    </Popover>
  );
}
