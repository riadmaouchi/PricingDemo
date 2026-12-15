import { output, outputOrNothing, pause, quietly } from "./externalCommands.ts";

export const podmanMachine = process.env.PRICING_PODMAN_MACHINE ?? "pricing";
const maximumSkewSeconds = Number(process.env.PRICING_MAXIMUM_CLOCK_SKEW_SECONDS ?? "2");

export const isWithin = (skewSeconds: number, maximum: number) => Math.abs(skewSeconds) <= maximum;

function skewSeconds(): number {
  const machineSeconds = Number(outputOrNothing("podman", ["machine", "ssh", podmanMachine, "date +%s"]).replace("\r", ""));
  return Math.floor(Date.now() / 1000) - machineSeconds;
}

export async function syncWorkstationClock(): Promise<void> {
  let skew = skewSeconds();
  if (isWithin(skew, maximumSkewSeconds)) {
    console.log(`Machine clock within ${maximumSkewSeconds} s of the Mac (${skew} s)`);
    return;
  }
  console.log(`Machine clock ${skew} s behind the Mac (frozen while the Mac slept): synchronising it again`);
  quietly("podman", ["machine", "ssh", podmanMachine, "sudo systemctl restart chronyd && sudo chronyc -a 'burst 4/4' >/dev/null"]);
  await pause(8);
  output("podman", ["machine", "ssh", podmanMachine, "sudo chronyc -a makestep"]);
  skew = skewSeconds();
  if (!isWithin(skew, maximumSkewSeconds)) {
    throw new Error(`Machine clock still ${skew} s away from the Mac: OIDC sign-in and quote validities fail until it is fixed`);
  }
  console.log(`Machine clock synchronised (${skew} s)`);
}

if (import.meta.main) {
  await syncWorkstationClock();
}
