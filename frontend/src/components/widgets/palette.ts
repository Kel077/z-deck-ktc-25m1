import type { SixAxisChannel } from '../../types/ipc';

/** Apple system colours for six-axis fills, with accessible darker variants for text on white glass. */
export const AXIS_COLORS: Record<SixAxisChannel, { fill: string; text: string }> = {
  red: { fill: '#FF3B30', text: '#D70015' },
  yellow: { fill: '#FFCC00', text: '#A07800' },
  green: { fill: '#34C759', text: '#248A3D' },
  cyan: { fill: '#32ADE6', text: '#0071A4' },
  blue: { fill: '#007AFF', text: '#0040DD' },
  magenta: { fill: '#AF52DE', text: '#8944AB' },
};

export const GAIN_COLORS = { R: '#FF3B30', G: '#34C759', B: '#007AFF' } as const;
