export const pausesBeforePullingAgainInSeconds: readonly number[] = [30, 90];

const pullOfAnImage = /pull image "/;
const refusedOrCut = /429 Too Many Requests|toomanyrequests|unexpected EOF|connection reset by peer|TLS handshake timeout|i\/o timeout|50[0234] (Internal Server Error|Bad Gateway|Service Unavailable|Gateway Time-?out)/;
const failureOfACommand = /exit code/;

export function isRefusedDownload(failure: unknown): boolean {
  const message = failure instanceof Error ? failure.message : String(failure);
  return pullOfAnImage.test(message) && refusedOrCut.test(message) && !failureOfACommand.test(message);
}

export async function againWhenADownloadIsRefused<Result>(check: () => Promise<Result>, pause: (seconds: number) => Promise<unknown>): Promise<Result> {
  for (const seconds of pausesBeforePullingAgainInSeconds) {
    try {
      return await check();
    } catch (failure) {
      if (!isRefusedDownload(failure)) {
        throw failure;
      }
      console.log(`A registry refused or cut the download of an image, the group runs again in ${seconds} s.`);
      await pause(seconds);
    }
  }
  return check();
}
