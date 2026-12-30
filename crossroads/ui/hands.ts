/** Quiet procedural sounds for the `hands` scene (no sound for changing items). */
interface HandsFacts {
  readonly scene: 'hands';
  readonly happened: number;
  readonly events: readonly string[];
}

export interface HandsPanel {
  show(panel: string): void;
  dispose(): void;
}

export const mountHands = (): HandsPanel => {
  let sound: AudioContext | null = null;
  let last = '';
  let heard = -1;

  const noise = (seconds: number, from: number, to: number, loud: number): void => {
    try {
      sound ??= new AudioContext();
      const buffer = sound.createBuffer(1, Math.ceil(sound.sampleRate * seconds), sound.sampleRate);
      const samples = buffer.getChannelData(0);
      for (let i = 0; i < samples.length; i++) samples[i] = (Math.random() * 2 - 1) * Math.sin((Math.PI * i) / samples.length);
      const source = sound.createBufferSource();
      const filter = sound.createBiquadFilter();
      const gain = sound.createGain();
      source.buffer = buffer;
      filter.type = 'bandpass';
      filter.frequency.setValueAtTime(from, sound.currentTime);
      filter.frequency.exponentialRampToValueAtTime(to, sound.currentTime + seconds);
      gain.gain.value = loud;
      source.connect(filter).connect(gain).connect(sound.destination);
      source.start();
    } catch {
      // Quiet fallback when audio is unavailable.
    }
  };

  const SOUNDS: Readonly<Record<string, () => void>> = {
    rifle: () => {
      noise(0.06, 2200, 480, 0.55);
      noise(0.32, 260, 55, 0.5);
    },
    click: () => noise(0.03, 3600, 2200, 0.35),
    'reload-spend': () => noise(0.045, 1800, 900, 0.25),
    'reload-done': () => noise(0.055, 2600, 1400, 0.32),
    swing: () => noise(0.16, 520, 190, 0.22),
    hit: () => noise(0.10, 420, 110, 0.38),
    'rifle-hit': () => noise(0.09, 900, 180, 0.35),
    'bolt-cast': () => noise(0.24, 300, 980, 0.22),
    'bolt-hit': () => noise(0.20, 1100, 160, 0.40),
    'bolt-miss': () => noise(0.16, 480, 140, 0.22),
    ward: () => noise(0.22, 620, 1400, 0.22),
    'guard-stop': () => noise(0.12, 3400, 2400, 0.42),
    'ward-stop': () => noise(0.22, 1700, 950, 0.36),
  };

  return {
    show(panel: string): void {
      if (panel === last) return;
      last = panel;
      if (panel === '') {
        heard = -1;
        return;
      }
      const facts = JSON.parse(panel) as HandsFacts;
      const fresh = heard < 0 || facts.happened < heard ? 0 : Math.min(facts.happened - heard, facts.events.length);
      heard = facts.happened;
      for (const what of fresh === 0 ? [] : facts.events.slice(-fresh)) SOUNDS[what]?.();
    },
    dispose(): void {
      if (sound !== null) {
        void sound.close();
        sound = null;
      }
    },
  };
};
