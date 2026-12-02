import { SIX_AXIS_META, type DisplayProfile, type ProfileSnapshot } from '../../types/ipc';

type ScalarField = Exclude<keyof ProfileSnapshot, 'sixAxisHue' | 'sixAxisSaturation' | 'gpuVibrance' | 'gpuLut' | 'desktopMhc2Srgb'>;
type Bounds = readonly [min: number, max: number, step?: number];
export const PROFILE_FIELDS: Record<ScalarField, Bounds | 'boolean'> = {
  displayMode: [1, 8], blackEqualizer: [0, 100, 5], brightness: [0, 100], contrast: [0, 100], sharpness: [0, 10],
  overdrive: [1, 6], overdriveUser: [0, 100], mprt: 'boolean', adaptiveSync: 'boolean',
  colorTemp: [1, 5], colorTempRed: [0, 100], colorTempGreen: [0, 100], colorTempBlue: [0, 100],
  blackLevelRed: [0, 255], blackLevelGreen: [0, 255], blackLevelBlue: [0, 255],
  gamma: [0, 4], colorSpace: [0, 2], blueLightFilter: [0, 100, 25], dcr: 'boolean', aspectRatio: [0, 2],
};
const maxJsonBytes = 128 * 1024;

function numericValue(key: string, value: unknown, [min, max, step = 1]: Bounds) {
  if (typeof value !== 'number' || !Number.isInteger(value) || value < min || value > max || (value - min) % step)
    throw new Error(key + ' 必须在 ' + min + '–' + max + ' 之间，步进 ' + step + '。');
}

function verifySnapshot(settings: unknown) {
  if (!settings || typeof settings !== 'object' || Array.isArray(settings)) throw new Error('配置缺少画质参数。');
  let count = 0;
  for (const [key, value] of Object.entries(settings)) {
    if (key === 'sixAxisHue' || key === 'sixAxisSaturation') {
      if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error(key + ' 的六轴参数无效。');
      for (const [channel, level] of Object.entries(value)) {
        if (!SIX_AXIS_META.some(meta => meta.channel === channel)) throw new Error('未知色轴 ' + channel);
        numericValue(key + '.' + channel, level, [0, 100]); count++;
      }
      continue;
    }
    if (key === 'overdriveUser' && value === null) continue;
    if (key === 'gpuVibrance') {
      if (value != null) numericValue(key, value, [0, 100]);
      count++; continue;
    }
    if (key === 'desktopMhc2Srgb') {
      if (value != null && typeof value !== 'boolean') throw new Error('desktopMhc2Srgb 必须为布尔值。');
      count++; continue;
    }
    if (key === 'gpuLut') {
      if (value != null && (typeof value !== 'object' || Array.isArray(value))) throw new Error('gpuLut 必须为对象。');
      count++; continue;
    }
    if (!Object.hasOwn(PROFILE_FIELDS, key)) throw new Error('不支持的配置参数 ' + key);
    const bounds = PROFILE_FIELDS[key as ScalarField];
    if (bounds === 'boolean') {
      if (typeof value !== 'boolean') throw new Error(key + ' 必须为布尔值。');
    } else numericValue(key, value, bounds);
    count++;
  }
  if (!count) throw new Error('配置未包含可应用的画质参数。');
  const raw = settings as Record<string, unknown>;
  if (raw.mprt === true && raw.adaptiveSync === true) {
    throw new Error('MPRT 与 Adaptive-Sync（VRR）在硬件上互斥，不能同时开启。');
  }
}

// Windows exports gzip + base64url. The browser bridge also accepts the decoded portable JSON.
async function inflateShare(source: string) {
  const binary = atob(source.slice(6).replace(/-/g, '+').replace(/_/g, '/'));
  const bytes = Uint8Array.from(binary, ch => ch.charCodeAt(0));
  const reader = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip')).getReader();
  const decoder = new TextDecoder();
  let size = 0, json = '';
  try {
    for (;;) {
      const chunk = await reader.read();
      if (chunk.done) break;
      size += chunk.value.byteLength;
      if (size > maxJsonBytes) { await reader.cancel(); throw new Error('配置 JSON 超出大小限制。'); }
      json += decoder.decode(chunk.value, { stream: true });
    }
    return json + decoder.decode();
  } finally { reader.releaseLock(); }
}

export async function parseProfileInput(source: string, isMock: boolean, parseShareCode: (input: string) => Promise<DisplayProfile>) {
  if (source.length > maxJsonBytes * 2) throw new Error('分享内容超出大小限制。');
  const input = isMock && source.startsWith('KTCZ1:H4sI') ? await inflateShare(source) : source;
  const profile = await parseShareCode(input);
  verifySnapshot(profile.settings);
  return profile;
}
