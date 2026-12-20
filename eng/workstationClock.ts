import { pause } from "./externalCommands.ts";
import { inMachine, inMachineOrNothing, workstationHost } from "./workstationHostCommands.ts";
const maximumSkewSeconds = Number(process.env.PRICING_MAXIMUM_CLOCK_SKEW_SECONDS ?? "2");

export const isWithin = (skewSeconds: number, maximum: number) => Math.abs(skewSeconds) <= maximum;

export const setClockCommandAt = (hostMilliseconds: number) => `sudo date -u -s @${Math.floor(hostMilliseconds / 1000)} >/dev/null`;

function skewSeconds(): number {
  const machineSeconds = Number(inMachineOrNothing("date +%s").replace("\r", ""));
  return Math.floor(Date.now() / 1000) - machineSeconds;
}

export async function syncWorkstationClock(): Promise<void> {
  let skew = skewSeconds();
  if (isWithin(skew, maximumSkewSeconds)) {
    console.log(`Machine clock within ${maximumSkewSeconds} s of ${workstationHost.hostName} (${skew} s)`);
    return;
  }
  console.log(`Machine clock ${skew} s behind ${workstationHost.hostName} (frozen while it slept): synchronising it again`);
  inMachine("sudo systemctl restart chronyd && sudo chronyc -a 'burst 4/4' >/dev/null");
  await pause(8);
  inMachine("sudo chronyc -a makestep");
  skew = skewSeconds();
  if (!isWithin(skew, maximumSkewSeconds)) {
    console.log(`Time servers did not answer (still ${skew} s away): setting the machine clock from ${workstationHost.hostName}`);
    inMachine(setClockCommandAt(Date.now()));
    skew = skewSeconds();
  }
  if (!isWithin(skew, maximumSkewSeconds)) {
    throw new Error(`Machine clock still ${skew} s away from ${workstationHost.hostName}: OIDC sign-in and quote validities fail until it is fixed`);
  }
  console.log(`Machine clock synchronised (${skew} s)`);
}

if (import.meta.main) {
  await syncWorkstationClock();
}
