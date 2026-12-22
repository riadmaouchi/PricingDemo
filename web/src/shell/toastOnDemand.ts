import type { toast } from "sonner";

type Notice = Parameters<typeof toast.success>;

const loadSonner = () => import("sonner");

export const toastOnDemand = {
  success: (...notice: Notice) => {
    void loadSonner().then((sonner) => sonner.toast.success(...notice));
  },
  error: (...notice: Notice) => {
    void loadSonner().then((sonner) => sonner.toast.error(...notice));
  },
};
