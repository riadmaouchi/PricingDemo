import { afterEach, describe, expect, it, vi } from "vitest";
import { browserChime } from "./arrivalChime";

class SoundForTests {
  static played: SoundForTests[] = [];
  readonly currentTime = 2;
  readonly destination = { kind: "speakers" };
  readonly close = vi.fn(async () => undefined);
  readonly gainSteps: string[] = [];
  readonly oscillator = {
    frequency: { value: 0 },
    onended: null as (() => void) | null,
    start: vi.fn(),
    stop: vi.fn(),
    connect: (node: unknown) => node,
  };
  readonly volume = {
    gain: {
      setValueAtTime: (value: number, at: number) => this.gainSteps.push(`set ${value} at ${at}`),
      exponentialRampToValueAtTime: (value: number, at: number) => this.gainSteps.push(`ramp ${value} at ${at}`),
    },
    connect: (node: unknown) => node,
  };

  constructor() {
    SoundForTests.played.push(this);
  }

  createOscillator() {
    return this.oscillator;
  }

  createGain() {
    return this.volume;
  }
}

describe("arrival chime", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    SoundForTests.played = [];
  });

  it("stays silent where the browser offers no audio", () => {
    vi.stubGlobal("AudioContext", undefined);

    expect(() => browserChime()).not.toThrow();
  });

  it("plays a short fading tone at 880 hertz and releases the audio once it has ended", () => {
    vi.stubGlobal("AudioContext", SoundForTests);

    browserChime();

    const sound = SoundForTests.played[0] as SoundForTests;
    expect(sound.oscillator.frequency.value).toBe(880);
    expect(sound.gainSteps).toEqual(["set 0.15 at 2", "ramp 0.0001 at 2.18"]);
    expect(sound.oscillator.start).toHaveBeenCalledOnce();
    expect(sound.oscillator.stop).toHaveBeenCalledWith(2.18);
    expect(sound.close).not.toHaveBeenCalled();
    sound.oscillator.onended?.();
    expect(sound.close).toHaveBeenCalledOnce();
  });
});
