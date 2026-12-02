export interface RpcRequest<TParams = unknown> {
  kind: 'request';
  id: string;
  method: string;
  params?: TParams;
}

export interface RpcResponse<TResult = unknown> {
  kind: 'response';
  id: string;
  ok: boolean;
  result?: TResult;
  error?: {
    code: string;
    message: string;
  };
}

export interface BridgeEvent<TPayload = unknown> {
  kind: 'event';
  event: string;
  timestamp: string;
  payload: TPayload;
}

export interface MonitorIdentity {
  id: string;
  modelName: string;
  displayTitle: string;
  manufacturer: string;
  devicePath: string;
  isKtc25M1: boolean;
  connected: boolean;
  ddcAvailable: boolean;
  width: number;
  height: number;
  targetWidth?: number;
  targetHeight?: number;
  refreshRateHz: number;
  pixelClockHz?: number;
  hTotal?: number;
  vTotal?: number;
  vBlankUs?: number;
  bitsPerPixel: number;
  bitsPerChannel?: number;
  colorEncoding?: string;
  scalingMode?: string;
  hdrSupported?: boolean;
  windowsHdrEnabled: boolean;
  wcgSupported?: boolean;
  wcgActive?: boolean;
  sdrWhiteLevelNits?: number;
  connectorType: string;
  usageHours: number | null;
  capabilitiesRaw: string | null;
}

export interface SixAxisValues {
  red: number;
  yellow: number;
  green: number;
  cyan: number;
  blue: number;
  magenta: number;
}

export type SixAxisChannel = keyof SixAxisValues;

export interface MonitorFeatures {
  displayMode: number;
  brightness: number;
  contrast: number;
  blackEqualizer: number;
  sharpness: number;
  overdrive: number;
  overdriveUser: number | null;
  mprt: boolean;

  colorTemp: number;
  colorTempRed: number;
  colorTempGreen: number;
  colorTempBlue: number;
  blackLevelRed: number;
  blackLevelGreen: number;
  blackLevelBlue: number;
  gamma: number;
  colorSpace: number;
  colorDomain: number;
  blueLightFilter: number;
  dcr: boolean;
  hdr: number;
  hdrActive: boolean;
  sixAxisHue: SixAxisValues;
  sixAxisSaturation: SixAxisValues;

  adaptiveSync: boolean;
  overclock: boolean;
  fpsCounter: boolean;
  gameTimer: number;
  crosshair: number;

  inputSource: number | null;
  aspectRatio: number;
  volume: number;
  mute: boolean;
  indicatorLight: boolean;
  osdHPos: number;
  osdVPos: number;
  osdTimeout: number;
  osdTransparency: number;
  osdStyle: number;
  osdLanguage: number;
}

export type FeatureKey =
  | 'displayMode'
  | 'brightness'
  | 'contrast'
  | 'blackEqualizer'
  | 'sharpness'
  | 'overdrive'
  | 'overdriveUser'
  | 'mprt'
  | 'colorTemp'
  | 'colorTempRed'
  | 'colorTempGreen'
  | 'colorTempBlue'
  | 'blackLevelRed'
  | 'blackLevelGreen'
  | 'blackLevelBlue'
  | 'gamma'
  | 'colorSpace'
  | 'colorDomain'
  | 'blueLightFilter'
  | 'dcr'
  | 'hdr'
  | 'sixAxisHue.red'
  | 'sixAxisHue.yellow'
  | 'sixAxisHue.green'
  | 'sixAxisHue.cyan'
  | 'sixAxisHue.blue'
  | 'sixAxisHue.magenta'
  | 'sixAxisSaturation.red'
  | 'sixAxisSaturation.yellow'
  | 'sixAxisSaturation.green'
  | 'sixAxisSaturation.cyan'
  | 'sixAxisSaturation.blue'
  | 'sixAxisSaturation.magenta'
  | 'adaptiveSync'
  | 'overclock'
  | 'fpsCounter'
  | 'gameTimer'
  | 'crosshair'
  | 'inputSource'
  | 'aspectRatio'
  | 'volume'
  | 'mute'
  | 'indicatorLight'
  | 'osdHPos'
  | 'osdVPos'
  | 'osdTimeout'
  | 'osdTransparency'
  | 'osdStyle'
  | 'osdLanguage';

export interface FeatureLockInfo {
  key: FeatureKey;
  reason: string;
  detectedAt: string;
}

export interface SyncTelemetry {
  syncState: 'synced' | 'syncing' | 'degraded' | 'disconnected';
  lastFullSyncAt: string | null;
  lastExternalOsdChangeAt: string | null;
  lastExternalChangedKeys: FeatureKey[];
  avgBusLatencyMs: number;
  queueDepth: number;
  pollingMode: 'active' | 'idle' | 'paused';
  hardwareLocks: Record<string, FeatureLockInfo>;
}

export type ProfileSlot = 'gamer1' | 'gamer2' | 'gamer3' | null;

export interface ProfileSnapshot {
  displayMode?: number;
  brightness?: number;
  contrast?: number;
  blackEqualizer?: number;
  sharpness?: number;
  overdrive?: number;
  overdriveUser?: number | null;
  mprt?: boolean;
  colorTemp?: number;
  colorTempRed?: number;
  colorTempGreen?: number;
  colorTempBlue?: number;
  blackLevelRed?: number;
  blackLevelGreen?: number;
  blackLevelBlue?: number;
  gamma?: number;
  colorSpace?: number;
  blueLightFilter?: number;
  dcr?: boolean;
  adaptiveSync?: boolean;
  aspectRatio?: number;
  sixAxisHue?: Partial<SixAxisValues>;
  sixAxisSaturation?: Partial<SixAxisValues>;
  gpuVibrance?: number;
  gpuLut?: GpuLutConfig;
  desktopMhc2Srgb?: boolean;
}

export interface DisplayProfile {
  id: string;
  name: string;
  gameTag?: string;
  description?: string;
  author?: string;
  slot: ProfileSlot;
  isBuiltIn?: boolean;
  userModified?: boolean;
  createdAt: string;
  updatedAt: string;
  settings: ProfileSnapshot;
}

export interface AutoGameRule {
  id: string;
  processName: string;
  executablePath?: string;
  displayName: string;
  profileId: string;
  enabled: boolean;
  targetWidth?: number | null;
  targetHeight?: number | null;
  targetRefreshHz?: number | null;
  gpuStretched?: boolean;
}

export interface RunningAppInfo {
  processName: string;
  windowTitle: string;
  executablePath: string;
}

export type HotkeyAction =
  | 'apply_gamer1'
  | 'apply_gamer2'
  | 'apply_gamer3'
  | 'cycle_gamer_slots'
  | 'brightness_up'
  | 'brightness_down'
  | 'black_eq_up'
  | 'black_eq_down'
  | 'toggle_mprt'
  | 'toggle_window'
  | 'sync_now';

export interface HotkeyBinding {
  action: HotkeyAction;
  accelerator: string;
  enabled: boolean;
}

export interface GpuLutConfig {
  enabled: boolean;
  shadowLift: number;
  contrastCurve: number;
  gamma: number;
}

export interface GpuLutStatus {
  available: boolean;
  config: GpuLutConfig;
  circadianWarmth: number;
  maxDeviationFromIdentity: number;
  externallyOverridden: boolean;
}

export interface Mhc2Status {
  available: boolean;
  enabled: boolean;
  profileFileName: string;
  deviceKey: string | null;
  matrix3x3: number[];
  note?: string | null;
}

export interface CircadianConfig {
  enabled: boolean;
  dayStartHour: number;
  nightStartHour: number;
  transitionMinutes: number;
  dayBrightness: number;
  nightBrightness: number;
  nightWarmth: number;
  pauseInGame: boolean;
}

export interface CircadianStatus {
  enabled: boolean;
  pausedForGame: boolean;
  nightFactor: number;
  targetBrightness: number;
  targetWarmth: number;
  phaseLabel: string;
  lastAppliedAt: string | null;
}

export interface QftPreset {
  id: string;
  name: string;
  subtitle: string;
  width: number;
  height: number;
  targetHz: number;
  hTotal: number;
  vTotal: number;
  pixelClock10kHz: number;
  refreshRateX1000: number;
  nativeVBlankUs: number;
  qftVBlankUs: number;
  vBlankGain: number;
  experimental: boolean;
  warning?: string | null;
}

export interface DisplayModePreset {
  id: string;
  label: string;
  width: number;
  height: number;
  refreshHz: number;
  gpuStretched: boolean;
  description: string;
}

export interface NvAdaptiveSyncStatus {
  available: boolean;
  disabledInDriver: boolean;
  frameSplittingDisabled: boolean;
  maxFrameIntervalUs: number;
}

export interface NvCapabilitiesSnapshot {
  available: boolean;
  displayName: string | null;
  digitalVibrance: number | null;
  digitalVibranceMin: number;
  digitalVibranceMax: number;
  digitalVibranceDefault: number;
  adaptiveSync: NvAdaptiveSyncStatus;
  customModeCount: number;
  activeTrialPresetId: string | null;
  trialExpiresAtUtc: string | null;
}

export interface MonitorTimingReport {
  horizontalRaw: number;
  verticalCentiHz: number;
  statusByte: number;
  horizontalKhz: number;
  verticalHz: number;
  outOfRange: boolean;
  unstable: boolean;
  stable: boolean;
}

export interface LinkHealthAlert {
  code: string;
  severity: 'ok' | 'warn' | 'error';
  title: string;
  detail: string;
}

export interface SelfHealStatus {
  enabled: boolean;
  autoApplyOnStartup: boolean;
  lastHealAt: string | null;
  lastHealReason: string | null;
  lastHealProfileName: string | null;
  lastHealMismatchCount: number;
  totalHealCount: number;
}

export interface CurrentDisplayModeInfo {
  width: number;
  height: number;
  refreshHz: number;
  bitsPerPel: number;
  fixedOutput: number;
}

export interface LinkHealthSnapshot {
  monitor: MonitorIdentity;
  timingReport: MonitorTimingReport | null;
  nvidia: NvCapabilitiesSnapshot;
  gpuLut: GpuLutStatus;
  mhc2: Mhc2Status;
  circadian: CircadianStatus;
  selfHeal: SelfHealStatus;
  currentMode: CurrentDisplayModeInfo | null;
  alerts: LinkHealthAlert[];
  isGpuScaled43: boolean;
  bandwidthGbps: number;
}

export interface AppPreferences {
  launchAtStartup: boolean;
  startMinimizedToTray: boolean;
  closeToTray: boolean;
  alwaysOnTop: boolean;
  hudToastEnabled: boolean;
  hudToastPosition: 'top-right' | 'bottom-right' | 'top-center';
  hudToastDurationMs: number;
  osdSyncEnabled: boolean;
  syncPhysicalSlots: boolean;
  autoGameModeEnabled: boolean;
  defaultDesktopProfileId: string | null;
  displayModeLabels: Record<string, string>;
  language: 'zh-CN' | 'en-US';
  selfHealEnabled?: boolean;
  autoApplyOnStartup?: boolean;
  desktopRefreshHz?: number;
  experimentalTimingUnlocked?: boolean;
  desktopMhc2SrgbEnabled?: boolean;
  desktopGpuLut?: GpuLutConfig;
  circadian?: CircadianConfig;
}

export interface BusLogEntry {
  id: number;
  timestamp: string;
  op: 'GET' | 'SET' | 'VERIFY' | 'CASCADE' | 'OSD_POLL';
  vcpHex: string;
  featureKey: string;
  requestedValue?: number;
  actualValue?: number;
  maxValue?: number;
  latencyMs: number;
  ok: boolean;
  note?: string;
}

export interface BootstrapPayload {
  monitor: MonitorIdentity;
  features: MonitorFeatures;
  telemetry: SyncTelemetry;
  profiles: DisplayProfile[];
  activeProfileId: string | null;
  applyingProfileId?: string | null;
  autoGameRules: AutoGameRule[];
  hotkeys: HotkeyBinding[];
  preferences: AppPreferences;
  recentLogs: BusLogEntry[];
  previewActive?: boolean;
  previewLabel?: string | null;
  currentMatchedProcess?: string | null;
  isMaximized?: boolean;
}

export interface SetFeatureResult {
  accepted: boolean;
  superseded?: boolean;
  key: FeatureKey;
  requestedValue: number | boolean;
  actualValue: number | boolean;
  lockedReason?: string;
  features: MonitorFeatures;
}

export interface ApplyProfileResult {
  appliedId: string;
  mismatches: Array<{ key: FeatureKey | 'gpuVibrance' | 'gpuLut' | 'desktopMhc2Srgb'; expected: unknown; actual: unknown }>;
  features: MonitorFeatures;
}

export interface MonitorStateChangedPayload {
  source: 'osd_external' | 'write_verify' | 'cascade' | 'profile_apply' | 'manual_sync';
  changedKeys: FeatureKey[];
  features: MonitorFeatures;
  telemetry: SyncTelemetry;
}

export type NavTabId =
  | 'quick'
  | 'picture'
  | 'gaming'
  | 'display'
  | 'profiles'
  | 'autogame'
  | 'hotkeys'
  | 'system';

// --- KTC 25M1 Hardware Enum Metadata ---

export const DEFAULT_DISPLAY_MODE_LABELS: Record<string, string> = {
  '1': 'Player 1 玩家1',
  '2': 'Player 2 玩家2',
  '3': 'Player 3 玩家3',
  '4': 'Standard 标准',
  '5': 'Movie 影院',
  '6': 'RTS 即时战略',
  '7': 'FPS 1 射击1',
  '8': 'FPS 2 射击2',
};

export const OVERDRIVE_OPTIONS = [
  { value: 1, label: 'Off', sub: '关闭' },
  { value: 2, label: 'Standard', sub: '标准' },
  { value: 3, label: 'Advanced', sub: '400Hz 推荐' },
  { value: 4, label: 'Ultra Fast', sub: '极速' },
  { value: 5, label: 'Auto', sub: '动态 OD' },
  { value: 6, label: 'User', sub: '自定义' },
] as const;

export const COLOR_TEMP_OPTIONS = [
  { value: 1, label: 'Preset', sub: '出厂预设' },
  { value: 2, label: 'Normal', sub: '标准' },
  { value: 3, label: 'Warm', sub: '暖色' },
  { value: 4, label: 'Cool', sub: '冷色' },
  { value: 5, label: 'User', sub: '自定义 RGB' },
] as const;

export const GAMMA_OPTIONS = [
  { value: 0, label: 'Off' },
  { value: 1, label: '1.8' },
  { value: 2, label: '2.0' },
  { value: 3, label: '2.2', badge: '标准' },
  { value: 4, label: '2.4' },
] as const;

export const COLOR_SPACE_OPTIONS = [
  { value: 0, label: 'Native', sub: '原生广色域' },
  { value: 1, label: 'sRGB', sub: '标准色域' },
  { value: 2, label: 'DCI-P3', sub: '影院色域' },
] as const;

export const COLOR_DOMAIN_OPTIONS = [
  { value: 0, label: 'Auto', sub: '自动' },
  { value: 1, label: 'RGB', sub: 'RGB' },
  { value: 2, label: 'YUV', sub: 'YUV' },
] as const;

export const ASPECT_RATIO_OPTIONS = [
  { value: 0, label: 'Full', sub: '全屏' },
  { value: 1, label: 'Aspect', sub: '等比 16:9' },
  { value: 2, label: '4:3 / 1:1', sub: '竞技比例' },
] as const;

export const INPUT_SOURCE_OPTIONS = [
  { value: 15, label: 'DP 1', vcp: '0x0F' },
  { value: 16, label: 'DP 2', vcp: '0x10' },
  { value: 17, label: 'HDMI 1', vcp: '0x11' },
  { value: 18, label: 'HDMI 2', vcp: '0x12' },
] as const;

export const GAME_TIMER_OPTIONS = [
  { value: 0, label: 'OFF' },
  { value: 1, label: '15:00' },
  { value: 2, label: '30:00' },
  { value: 3, label: '45:00' },
  { value: 4, label: '60:00' },
  { value: 5, label: '90:00' },
] as const;

export const OSD_STYLE_OPTIONS = [
  { value: 0, label: '霞光橙', dot: '#F97316' },
  { value: 1, label: '晶石蓝', dot: '#3B82F6' },
  { value: 2, label: '海棠红', dot: '#E5192B' },
  { value: 3, label: '松柏绿', dot: '#22C55E' },
] as const;

export const OSD_TIMEOUT_OPTIONS = [
  { value: 5, label: '5s' },
  { value: 15, label: '15s' },
  { value: 30, label: '30s' },
  { value: 45, label: '45s' },
  { value: 60, label: '60s' },
] as const;

export const SIX_AXIS_META: Array<{
  channel: SixAxisChannel;
  label: string;
  zh: string;
  color: string;
  hueVcp: string;
  satVcp: string;
}> = [
  { channel: 'red', label: 'R', zh: '红', color: '#EF4444', hueVcp: '0x9B', satVcp: '0x59' },
  { channel: 'yellow', label: 'Y', zh: '黄', color: '#EAB308', hueVcp: '0x9C', satVcp: '0x5A' },
  { channel: 'green', label: 'G', zh: '绿', color: '#22C55E', hueVcp: '0x9D', satVcp: '0x5B' },
  { channel: 'cyan', label: 'C', zh: '青', color: '#06B6D4', hueVcp: '0x9E', satVcp: '0x5C' },
  { channel: 'blue', label: 'B', zh: '蓝', color: '#3B82F6', hueVcp: '0x9F', satVcp: '0x5D' },
  { channel: 'magenta', label: 'M', zh: '品红', color: '#D946EF', hueVcp: '0xA0', satVcp: '0x5E' },
];

export const FEATURE_VCP_HEX: Partial<Record<FeatureKey, string>> = {
  displayMode: '0xDC',
  brightness: '0x10',
  contrast: '0x12',
  blackEqualizer: '0x2E',
  sharpness: '0x87',
  overdrive: '0xE0',
  overdriveUser: '0xBF',
  mprt: '0xE1',
  colorTemp: '0x14',
  colorTempRed: '0x16',
  colorTempGreen: '0x18',
  colorTempBlue: '0x1A',
  blackLevelRed: '0x6C',
  blackLevelGreen: '0x6E',
  blackLevelBlue: '0x70',
  gamma: '0x72',
  colorSpace: '0xF1',
  colorDomain: '0xFD',
  blueLightFilter: '0xFB',
  dcr: '0xF3',
  hdr: '0xE9',
  adaptiveSync: '0xCF',
  overclock: '0xE3',
  fpsCounter: '0xE4',
  gameTimer: '0xAF',
  crosshair: '0xD8',
  inputSource: '0x60',
  aspectRatio: '0xDB',
  volume: '0x63',
  mute: '0x8D',
  indicatorLight: '0xEA',
  osdHPos: '0x90',
  osdVPos: '0xAD',
  osdTimeout: '0x3F',
  osdTransparency: '0xA7',
  osdStyle: '0xBE',
  osdLanguage: '0xCB',
};

export const FEATURE_LABELS_ZH: Record<string, string> = {
  displayMode: '硬件情景模式',
  brightness: '亮度',
  contrast: '对比度',
  blackEqualizer: '暗部平衡',
  sharpness: '锐度',
  overdrive: '响应速度 OD',
  overdriveUser: '自定义 OD',
  mprt: 'MPRT (低亮插黑)',
  colorTemp: '色温',
  colorTempRed: '色温 R',
  colorTempGreen: '色温 G',
  colorTempBlue: '色温 B',
  blackLevelRed: '暗部黑电平 R',
  blackLevelGreen: '暗部黑电平 G',
  blackLevelBlue: '暗部黑电平 B',
  gamma: 'Gamma 曲线',
  colorSpace: '色域空间',
  colorDomain: '色彩格式',
  blueLightFilter: '低蓝光',
  dcr: '动态对比度 DCR',
  hdr: 'HDR 模式',
  adaptiveSync: 'Adaptive-Sync',
  overclock: '超频模式',
  fpsCounter: '硬件刷新率显示',
  gameTimer: '游戏倒计时',
  crosshair: '硬件准星',
  inputSource: '信号源',
  aspectRatio: '画面比例',
  volume: '输出音量',
  mute: '静音',
  indicatorLight: '电源指示灯',
  osdHPos: 'OSD 水平位置',
  osdVPos: 'OSD 垂直位置',
  osdTimeout: 'OSD 显示时间',
  osdTransparency: 'OSD 透明度',
  osdStyle: 'OSD 主题风格',
  osdLanguage: 'OSD 语言',
};
