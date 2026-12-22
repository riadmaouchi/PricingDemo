import { rejectionReasonOf } from "@pricing/desk-kit/quotes/quoteStreams";
import { OctagonXIcon } from "lucide-react";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";

export function HaltQuoting({ onHalt }: Readonly<{ onHalt: (reason: string) => Promise<boolean> }>) {
  const { t } = useTranslation();
  const [isOpenDialog, setIsOpenDialog] = useState(false);
  const [haltReason, setHaltReason] = useState("");
  const haltReasonId = useId();
  const reason = rejectionReasonOf(haltReason);
  return (
    <Dialog open={isOpenDialog} onOpenChange={setIsOpenDialog}>
      <DialogTrigger asChild>
        <Button type="button" size="sm" variant="outline" className="desk-halt-open">
          <OctagonXIcon /> {t("blotter.haltOpen")}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <form
          className="desk-halt-form"
          onSubmit={(event) => {
            event.preventDefault();
            if (reason !== null) {
              void onHalt(reason).then((isHalted) => {
                if (isHalted) {
                  setHaltReason("");
                  setIsOpenDialog(false);
                }
              });
            }
          }}
        >
          <DialogHeader>
            <DialogTitle>{t("blotter.haltTitle")}</DialogTitle>
            <DialogDescription>{t("blotter.haltDescription")}</DialogDescription>
          </DialogHeader>
          <label htmlFor={haltReasonId}>{t("blotter.haltReason")}</label>
          <Input id={haltReasonId} value={haltReason} onChange={(event) => setHaltReason(event.target.value)} />
          <DialogFooter>
            <Button type="submit" variant="destructive" disabled={reason === null}>
              {t("blotter.halt")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
