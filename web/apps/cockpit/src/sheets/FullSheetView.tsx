import { useLocation } from "wouter";
import { PricingSheetView } from "./PricingSheetView";
import { stationPathOfAPackage } from "./packageForTheTicket";

export function FullSheetView() {
  const [, navigate] = useLocation();
  return <PricingSheetView onCalculate={(rows) => navigate(stationPathOfAPackage, { state: { packageRows: rows } })} />;
}
