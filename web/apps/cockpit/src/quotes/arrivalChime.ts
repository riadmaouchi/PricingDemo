export type Chime = () => void;

const chimeFrequencyInHertz = 880;
const chimeSeconds = 0.18;

export const browserChime: Chime = () => {
  if (typeof AudioContext === "undefined") {
    return;
  }
  const context = new AudioContext();
  const oscillator = context.createOscillator();
  const gain = context.createGain();
  oscillator.frequency.value = chimeFrequencyInHertz;
  gain.gain.setValueAtTime(0.15, context.currentTime);
  gain.gain.exponentialRampToValueAtTime(0.0001, context.currentTime + chimeSeconds);
  oscillator.connect(gain).connect(context.destination);
  oscillator.onended = () => void context.close();
  oscillator.start();
  oscillator.stop(context.currentTime + chimeSeconds);
};
