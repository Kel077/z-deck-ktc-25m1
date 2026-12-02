import {
  AppPreferences,
  ApplyProfileResult,
  AutoGameRule,
  BootstrapPayload,
  BridgeEvent,
  BusLogEntry,
  DEFAULT_DISPLAY_MODE_LABELS,
  DisplayProfile,
  FeatureKey,
  HotkeyBinding,
  MonitorFeatures,
  MonitorIdentity,
  ProfileSlot,
  ProfileSnapshot,
  RpcRequest,
  RpcResponse,
  RunningAppInfo,
  SetFeatureResult,
  SyncTelemetry,
  FEATURE_VCP_HEX,
} from '../types/ipc';

type EventHandler = (event: BridgeEvent) => void;

export class RpcError extends Error {
  readonly code: string;
  constructor(code: string, message: string) {
    super(message || code);
    this.name = 'RpcError';
    this.code = code;
  }
}

export interface HardwareBridge {
  readonly isMock: boolean;
  invoke<TResult = unknown, TParams = unknown>(method: string, params?: TParams): Promise<TResult>;
  subscribe(handler: EventHandler): () => void;
  simulateExternalOsdChange?: () => void;
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage(message: string): void;
        addEventListener(type: 'message', listener: (ev: { data: unknown }) => void): void;
        removeEventListener(type: 'message', listener: (ev: { data: unknown }) => void): void;
      };
    };
  }
}

class WebView2Bridge implements HardwareBridge {
  readonly isMock = false;
  private reqCounter = 0;
  private pending = new Map<
    string,
    { resolve: (v: unknown) => void; reject: (err: Error) => void; timer: number }
  >();
  private listeners = new Set<EventHandler>();

  constructor() {
    window.chrome?.webview?.addEventListener('message', this.handleMessage);
  }

  private handleMessage = (ev: { data: unknown }) => {
    const raw = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
    if (!raw || typeof raw !== 'object') return;
    if (raw.kind === 'response') {
      const resp = raw as RpcResponse;
      const entry = this.pending.get(resp.id);
      if (!entry) return;
      window.clearTimeout(entry.timer);
      this.pending.delete(resp.id);
      if (resp.ok) {
        entry.resolve(resp.result);
      } else {
        entry.reject(new RpcError(resp.error?.code || 'RPC_ERROR', resp.error?.message || resp.error?.code || 'RPC Error'));
      }
    } else if (raw.kind === 'event') {
      const evt = raw as BridgeEvent;
      this.listeners.forEach((fn) => fn(evt));
    }
  };

  invoke<TResult = unknown, TParams = unknown>(method: string, params?: TParams): Promise<TResult> {
    const id = `req_${++this.reqCounter}_${Date.now()}`;
    const payload: RpcRequest<TParams> = { kind: 'request', id, method, params };
    return new Promise<TResult>((resolve, reject) => {
      const timer = window.setTimeout(() => {
        this.pending.delete(id);
        reject(new RpcError('IPC_TIMEOUT', `IPC timeout: ${method}`));
      }, 35000);
      this.pending.set(id, {
        resolve: resolve as (v: unknown) => void,
        reject,
        timer,
      });
      window.chrome!.webview!.postMessage(JSON.stringify(payload));
    });
  }

  subscribe(handler: EventHandler): () => void {
    this.listeners.add(handler);
    return () => this.listeners.delete(handler);
  }
}

// High-fidelity KTC 25M1 mock bridge reflecting real probed baseline values
class MockHardwareBridge implements HardwareBridge {
  readonly isMock = true;
  private listeners = new Set<EventHandler>();
  private logId = 1;
  private previewBackup: ProfileSnapshot | null = null;
  private activeProfileId: string | null = 'builtin-cs2-official';

  private monitor: MonitorIdentity = {
    id: 'DISPLAY\\SKG2513\\5&309b4be4&0&UID4353_0',
    modelName: '25M1',
    displayTitle: 'KTC 25M1 · 400Hz Fast-TN',
    manufacturer: 'SKG',
    devicePath: '\\\\.\\DISPLAY1',
    isKtc25M1: true,
    connected: true,
    ddcAvailable: true,
    width: 1920,
    height: 1080,
    refreshRateHz: 400,
    bitsPerPixel: 32,
    windowsHdrEnabled: false,
    connectorType: 'DisplayPort',
    usageHours: 688,
    capabilitiesRaw:
      '(prot(monitor)type(lcd)MStarcmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(05 08 0B 0C) 16 18 1A 52 60( 11 12 0F 10) AC AE B2 B6 C6 C8 C9 D6(01 04 05) DC(00 02 03 05 ) DF FD)mccs_ver(2.1)mswhql(1))',
  };

  private features: MonitorFeatures = {
    displayMode: 1,
    brightness: 86,
    contrast: 50,
    blackEqualizer: 65,
    sharpness: 7,
    overdrive: 3,
    overdriveUser: null,
    mprt: false,

    colorTemp: 5,
    colorTempRed: 46,
    colorTempGreen: 48,
    colorTempBlue: 50,
    blackLevelRed: 50,
    blackLevelGreen: 50,
    blackLevelBlue: 50,
    gamma: 4,
    colorSpace: 0,
    colorDomain: 0,
    blueLightFilter: 0,
    dcr: false,
    hdr: 0,
    hdrActive: false,
    sixAxisHue: { red: 60, yellow: 55, green: 50, cyan: 50, blue: 50, magenta: 60 },
    sixAxisSaturation: { red: 80, yellow: 80, green: 75, cyan: 75, blue: 80, magenta: 80 },

    adaptiveSync: false,
    overclock: false,
    fpsCounter: false,
    gameTimer: 0,
    crosshair: 0,

    inputSource: 15,
    aspectRatio: 0,
    volume: 50,
    mute: false,
    indicatorLight: true,
    osdHPos: 50,
    osdVPos: 50,
    osdTimeout: 15,
    osdTransparency: 1,
    osdStyle: 3,
    osdLanguage: 1,
  };

  private telemetry: SyncTelemetry = {
    syncState: 'synced',
    lastFullSyncAt: new Date().toISOString(),
    lastExternalOsdChangeAt: null,
    lastExternalChangedKeys: [],
    avgBusLatencyMs: 36,
    queueDepth: 0,
    pollingMode: 'active',
    hardwareLocks: {},
  };

  private profiles: DisplayProfile[] = [
    {
      id: 'builtin-cs2-official',
      name: 'Z-CS2 职业浓彩',
      gameTag: 'CS2',
      description:
        '对标 NiKo / sh1ro + XL2586X FPS1 实战浓彩（对应物理玩家1）：Gamma 2.4 彻底撕掉 TN 灰雾 + 对比度 58 + 亮度 90 + 暗部 55 + 锐度 8，六轴高饱和 (R92/B95/Y78) 浓烈不发灰，兼容 OSD DAC 80–100。',
      author: 'Z-DECK',
      slot: 'gamer1',
      isBuiltIn: true,
      createdAt: '2026-12-02T00:00:00Z',
      updatedAt: '2026-12-02T00:00:00Z',
      settings: {
        displayMode: 1,
        colorSpace: 0,
        brightness: 90,
        contrast: 58,
        blackEqualizer: 55,
        sharpness: 8,
        gamma: 4,
        colorTemp: 5,
        colorTempRed: 48,
        colorTempGreen: 48,
        colorTempBlue: 50,
        overdrive: 3,
        mprt: false,
        adaptiveSync: false,
        blueLightFilter: 0,
        dcr: false,
        sixAxisHue: { red: 50, yellow: 50, green: 50, cyan: 50, blue: 50, magenta: 50 },
        sixAxisSaturation: { red: 92, yellow: 78, green: 84, cyan: 86, blue: 95, magenta: 90 },
      },
    },
    {
      id: 'builtin-cs2-vivid',
      name: 'Z-CS2 极致艳丽',
      gameTag: 'CS2',
      description:
        '对标 ZywOo / m0NESY (Color Vibrance 20 满血艳丽强索敌，对应物理玩家2)：Gamma 2.4 锁黑去雾 + 对比度 60 + 亮度 95 + 暗部 65 + 锐度 8，六轴近满饱和 (R100/B100/M98/Y90) 极强人物剥离，兼容 OSD DAC 80–100。',
      author: 'Z-DECK',
      slot: 'gamer2',
      isBuiltIn: true,
      createdAt: '2026-12-02T00:00:00Z',
      updatedAt: '2026-12-02T00:00:00Z',
      settings: {
        displayMode: 2,
        colorSpace: 0,
        brightness: 95,
        contrast: 60,
        blackEqualizer: 65,
        sharpness: 8,
        gamma: 4,
        colorTemp: 5,
        colorTempRed: 50,
        colorTempGreen: 48,
        colorTempBlue: 48,
        overdrive: 3,
        mprt: false,
        adaptiveSync: false,
        blueLightFilter: 0,
        dcr: false,
        sixAxisHue: { red: 52, yellow: 51, green: 50, cyan: 50, blue: 50, magenta: 52 },
        sixAxisSaturation: { red: 100, yellow: 90, green: 92, cyan: 94, blue: 100, magenta: 98 },
      },
    },
    {
      id: 'builtin-cs2-crisp',
      name: 'Z-CS2 锐利深黑',
      gameTag: 'CS2',
      description:
        '对标 donk / ropz 极高对比锋利枪法流（对应物理玩家3）：Gamma 2.4 + 对比度 64 + 亮度 92 + 暗部 45 + 锐度 9，压绿冰透冷白 R48/G46/B50，高红蓝 (R94/B96) 强压发灰感，头线与准星反差极强。',
      author: 'Z-DECK',
      slot: 'gamer3',
      isBuiltIn: true,
      createdAt: '2026-12-02T00:00:00Z',
      updatedAt: '2026-12-02T00:00:00Z',
      settings: {
        displayMode: 3,
        colorSpace: 0,
        brightness: 92,
        contrast: 64,
        blackEqualizer: 45,
        sharpness: 9,
        gamma: 4,
        colorTemp: 5,
        colorTempRed: 48,
        colorTempGreen: 46,
        colorTempBlue: 50,
        overdrive: 3,
        mprt: false,
        adaptiveSync: false,
        blueLightFilter: 0,
        dcr: false,
        sixAxisHue: { red: 50, yellow: 50, green: 50, cyan: 50, blue: 50, magenta: 50 },
        sixAxisSaturation: { red: 94, yellow: 72, green: 78, cyan: 84, blue: 96, magenta: 88 },
      },
    },
    {
      id: 'builtin-desktop',
      name: '桌面日常 · 清透标准',
      gameTag: 'Desktop',
      description:
        '正常日间办公与浏览调校：亮度 76 + Gamma 2.4 去雾 + 对比度 54 + 暗部 45 + 锐度 6，清透自然白 R50/G49/B49，六轴温和补彩 (60–66) 消除雾面 TN 灰淡感，不切模式与 VRR。',
      author: 'Z-DECK',
      slot: null,
      isBuiltIn: true,
      createdAt: '2026-12-02T00:00:00Z',
      updatedAt: '2026-12-02T00:00:00Z',
      settings: {
        colorSpace: 0,
        brightness: 76,
        contrast: 54,
        blackEqualizer: 45,
        sharpness: 6,
        gamma: 4,
        colorTemp: 5,
        colorTempRed: 50,
        colorTempGreen: 49,
        colorTempBlue: 49,
        overdrive: 2,
        mprt: false,
        blueLightFilter: 0,
        dcr: false,
        sixAxisHue: { red: 50, yellow: 50, green: 50, cyan: 50, blue: 50, magenta: 50 },
        sixAxisSaturation: { red: 64, yellow: 60, green: 60, cyan: 62, blue: 66, magenta: 62 },
      },
    },
    {
      id: 'builtin-val',
      name: 'VALORANT 鲜明索敌',
      gameTag: 'VALORANT',
      description: '定向拔高红/品红/黄描边分离度，适配 400Hz 动态清晰度与技能场景。',
      author: 'Z-DECK',
      slot: null,
      isBuiltIn: true,
      createdAt: '2026-12-02T00:00:00Z',
      updatedAt: '2026-12-02T00:00:00Z',
      settings: {
        displayMode: 2,
        colorSpace: 0,
        brightness: 88,
        contrast: 50,
        blackEqualizer: 65,
        sharpness: 7,
        gamma: 3,
        colorTemp: 5,
        colorTempRed: 50,
        colorTempGreen: 48,
        colorTempBlue: 48,
        overdrive: 3,
        mprt: false,
        adaptiveSync: false,
        blueLightFilter: 0,
        dcr: false,
        sixAxisHue: { red: 50, yellow: 50, green: 50, cyan: 50, blue: 50, magenta: 50 },
        sixAxisSaturation: { red: 88, yellow: 86, green: 72, cyan: 75, blue: 84, magenta: 92 },
      },
    },
  ];

  private autoGameRules: AutoGameRule[] = [
    {
      id: 'rule-cs2',
      processName: 'cs2.exe',
      displayName: 'Counter-Strike 2',
      profileId: 'builtin-cs2-official',
      enabled: true,
    },
    {
      id: 'rule-val',
      processName: 'VALORANT-Win64-Shipping.exe',
      displayName: 'VALORANT',
      profileId: 'builtin-val',
      enabled: true,
    },
  ];

  private hotkeys: HotkeyBinding[] = [
    { action: 'apply_gamer1', accelerator: 'Ctrl+Alt+1', enabled: true },
    { action: 'apply_gamer2', accelerator: 'Ctrl+Alt+2', enabled: true },
    { action: 'apply_gamer3', accelerator: 'Ctrl+Alt+3', enabled: true },
    { action: 'cycle_gamer_slots', accelerator: 'Ctrl+Alt+Tab', enabled: false },
    { action: 'black_eq_up', accelerator: 'Ctrl+Alt+Up', enabled: true },
    { action: 'black_eq_down', accelerator: 'Ctrl+Alt+Down', enabled: true },
    { action: 'brightness_up', accelerator: '', enabled: false },
    { action: 'brightness_down', accelerator: '', enabled: false },
    { action: 'toggle_mprt', accelerator: 'Ctrl+Alt+M', enabled: true },
    { action: 'toggle_window', accelerator: 'Ctrl+Alt+Z', enabled: true },
    { action: 'sync_now', accelerator: 'Ctrl+Alt+R', enabled: false },
  ];

  private preferences: AppPreferences = {
    launchAtStartup: true,
    startMinimizedToTray: true,
    closeToTray: true,
    alwaysOnTop: false,
    hudToastEnabled: true,
    hudToastPosition: 'top-right',
    hudToastDurationMs: 1600,
    osdSyncEnabled: true,
    syncPhysicalSlots: true,
    autoGameModeEnabled: true,
    defaultDesktopProfileId: 'builtin-desktop',
    displayModeLabels: { ...DEFAULT_DISPLAY_MODE_LABELS },
    language: 'zh-CN',
  };

  private logs: BusLogEntry[] = [
    {
      id: 1,
      timestamp: new Date().toISOString(),
      op: 'GET',
      vcpHex: '0xBD',
      featureKey: 'deviceId',
      actualValue: 1428,
      maxValue: 32224,
      latencyMs: 32,
      ok: true,
      note: 'Identified KTC 25M1 (SKG2513)',
    },
    {
      id: 2,
      timestamp: new Date().toISOString(),
      op: 'OSD_POLL',
      vcpHex: '0x2E',
      featureKey: 'blackEqualizer',
      actualValue: 65,
      maxValue: 100,
      latencyMs: 36,
      ok: true,
    },
    {
      id: 3,
      timestamp: new Date().toISOString(),
      op: 'OSD_POLL',
      vcpHex: '0xE0',
      featureKey: 'overdrive',
      actualValue: 3,
      maxValue: 6,
      latencyMs: 35,
      ok: true,
    },
  ];

  private emit(event: string, payload: unknown) {
    const msg: BridgeEvent = {
      kind: 'event',
      event,
      timestamp: new Date().toISOString(),
      payload,
    };
    this.listeners.forEach((fn) => fn(msg));
  }

  private pushLog(entry: Omit<BusLogEntry, 'id' | 'timestamp'>) {
    const full: BusLogEntry = {
      ...entry,
      id: ++this.logId,
      timestamp: new Date().toISOString(),
    };
    this.logs = [...this.logs.slice(-199), full];
    this.emit('bus.log', full);
  }

  private cloneFeatures(): MonitorFeatures {
    return {
      ...this.features,
      sixAxisHue: { ...this.features.sixAxisHue },
      sixAxisSaturation: { ...this.features.sixAxisSaturation },
    };
  }

  private setByKey(key: FeatureKey, value: number | boolean): { accepted: boolean; actual: number | boolean; lockedReason?: string } {
    // Simulate realistic KTC 25M1 hardware interlocks
    if (key === 'adaptiveSync' && value === true && this.features.mprt) {
      // Enabling Adaptive-Sync disables MPRT on hardware
      this.features.mprt = false;
      this.features.adaptiveSync = true;
      return { accepted: true, actual: true };
    }
    if (key === 'mprt' && value === true && this.features.adaptiveSync) {
      this.features.adaptiveSync = false;
      this.features.mprt = true;
      return { accepted: true, actual: true };
    }
    if (key === 'brightness' && this.features.dcr) {
      return {
        accepted: false,
        actual: this.features.brightness,
        lockedReason: 'DCR 动态对比度开启时，固件锁定手动亮度调节',
      };
    }

    if (key.startsWith('sixAxisHue.')) {
      const ch = key.split('.')[1] as keyof MonitorFeatures['sixAxisHue'];
      this.features.sixAxisHue[ch] = Number(value);
      return { accepted: true, actual: this.features.sixAxisHue[ch] };
    }
    if (key.startsWith('sixAxisSaturation.')) {
      const ch = key.split('.')[1] as keyof MonitorFeatures['sixAxisSaturation'];
      this.features.sixAxisSaturation[ch] = Number(value);
      return { accepted: true, actual: this.features.sixAxisSaturation[ch] };
    }

    (this.features as unknown as Record<string, unknown>)[key] = value;
    return { accepted: true, actual: value };
  }

  simulateExternalOsdChange = () => {
    const nextBq = this.features.blackEqualizer >= 80 ? 55 : this.features.blackEqualizer + 10;
    const nextBr = this.features.brightness >= 90 ? 75 : this.features.brightness + 5;
    this.features.blackEqualizer = nextBq;
    this.features.brightness = nextBr;
    const now = new Date().toISOString();
    this.telemetry = {
      ...this.telemetry,
      lastExternalOsdChangeAt: now,
      lastExternalChangedKeys: ['blackEqualizer', 'brightness'],
      lastFullSyncAt: now,
    };
    this.pushLog({
      op: 'OSD_POLL',
      vcpHex: '0x2E',
      featureKey: 'blackEqualizer',
      actualValue: nextBq,
      maxValue: 100,
      latencyMs: 34,
      ok: true,
      note: 'External physical OSD controller change detected',
    });
    this.emit('monitor.stateChanged', {
      source: 'osd_external',
      changedKeys: ['blackEqualizer', 'brightness'],
      features: this.cloneFeatures(),
      telemetry: { ...this.telemetry },
    });
  };

  async invoke<TResult = unknown, TParams = unknown>(method: string, params?: TParams): Promise<TResult> {
    await new Promise((r) => setTimeout(r, 35));
    const p = (params ?? {}) as Record<string, unknown>;

    switch (method) {
      case 'monitor.getBootstrap': {
        const res: BootstrapPayload = {
          monitor: { ...this.monitor },
          features: this.cloneFeatures(),
          telemetry: { ...this.telemetry },
          profiles: structuredClone(this.profiles),
          activeProfileId: this.activeProfileId,
          autoGameRules: structuredClone(this.autoGameRules),
          hotkeys: structuredClone(this.hotkeys),
          preferences: structuredClone(this.preferences),
          recentLogs: structuredClone(this.logs),
        };
        return res as TResult;
      }

      case 'monitor.syncAll': {
        this.telemetry = { ...this.telemetry, syncState: 'synced', lastFullSyncAt: new Date().toISOString() };
        this.pushLog({
          op: 'GET',
          vcpHex: 'ALL',
          featureKey: 'syncAll',
          latencyMs: 240,
          ok: true,
          note: 'Full 36-register verification complete',
        });
        return {
          monitor: { ...this.monitor },
          features: this.cloneFeatures(),
          telemetry: { ...this.telemetry },
        } as TResult;
      }

      case 'monitor.readCapabilities':
        return { monitor: { ...this.monitor }, capabilitiesRaw: this.monitor.capabilitiesRaw } as TResult;

      case 'monitor.setFeature': {
        const key = p.key as FeatureKey;
        const val = p.value as number | boolean;
        const outcome = this.setByKey(key, val);
        const vcpHex = FEATURE_VCP_HEX[key] ?? '0x??';
        if (!outcome.accepted && outcome.lockedReason) {
          this.telemetry.hardwareLocks[key] = {
            key,
            reason: outcome.lockedReason,
            detectedAt: new Date().toISOString(),
          };
        } else {
          delete this.telemetry.hardwareLocks[key];
        }
        this.pushLog({
          op: 'SET',
          vcpHex,
          featureKey: key,
          requestedValue: typeof val === 'boolean' ? (val ? 1 : 0) : val,
          actualValue: typeof outcome.actual === 'boolean' ? (outcome.actual ? 1 : 0) : outcome.actual,
          latencyMs: 38,
          ok: outcome.accepted,
          note: outcome.lockedReason,
        });
        const res: SetFeatureResult = {
          accepted: outcome.accepted,
          key,
          requestedValue: val,
          actualValue: outcome.actual,
          lockedReason: outcome.lockedReason,
          features: this.cloneFeatures(),
        };
        return res as TResult;
      }

      case 'monitor.setColorVibrance': {
        const lvl = Math.max(0, Math.min(20, Number(p.level ?? 10)));
        const sat = lvl * 5;
        this.features.sixAxisSaturation = {
          red: sat,
          yellow: sat,
          green: sat,
          cyan: sat,
          blue: sat,
          magenta: sat,
        };
        this.pushLog({
          op: 'SET',
          vcpHex: '0x59..5E',
          featureKey: 'colorVibrance',
          requestedValue: sat,
          actualValue: sat,
          latencyMs: 145,
          ok: true,
          note: `Batch 6-axis saturation = ${sat} (Lv.${lvl}/20)`,
        });
        return { features: this.cloneFeatures() } as TResult;
      }

      case 'monitor.resetSixAxis': {
        const target = String(p.target ?? 'both');
        if (target === 'hue' || target === 'both') {
          this.features.sixAxisHue = { red: 50, yellow: 50, green: 50, cyan: 50, blue: 50, magenta: 50 };
        }
        if (target === 'saturation' || target === 'both') {
          this.features.sixAxisSaturation = { red: 50, yellow: 50, green: 50, cyan: 50, blue: 50, magenta: 50 };
        }
        return { features: this.cloneFeatures() } as TResult;
      }

      case 'monitor.resetCurrentMode': {
        this.features.brightness = 80;
        this.features.contrast = 50;
        this.features.blackEqualizer = 50;
        this.features.sharpness = 5;
        this.pushLog({ op: 'SET', vcpHex: '0x0A', featureKey: 'resetCurrentMode', requestedValue: 1, actualValue: 1, latencyMs: 180, ok: true });
        return { features: this.cloneFeatures() } as TResult;
      }

      case 'monitor.factoryReset': {
        if (p.confirmed !== true) throw new Error('Factory reset requires explicit confirmation');
        this.features.brightness = 80;
        this.features.contrast = 50;
        this.features.blackEqualizer = 50;
        this.features.sharpness = 5;
        this.features.overdrive = 2;
        this.features.mprt = false;
        this.features.adaptiveSync = true;
        this.pushLog({ op: 'SET', vcpHex: '0x04', featureKey: 'factoryReset', requestedValue: 1, actualValue: 1, latencyMs: 420, ok: true });
        return { features: this.cloneFeatures() } as TResult;
      }

      case 'monitor.rawVcpGet': {
        const code = Number(p.vcpCode);
        return { vcpCode: code, current: 50, max: 100, vcpType: 1, latencyMs: 36 } as TResult;
      }

      case 'monitor.rawVcpSet': {
        const code = Number(p.vcpCode);
        if (code === 0x04 || code === 0xd6) throw new Error('Protected VCP code rejected (0x04 / 0xD6)');
        return { ok: true, readbackCurrent: Number(p.value) } as TResult;
      }

      case 'profiles.list':
        return { profiles: structuredClone(this.profiles), activeProfileId: this.activeProfileId } as TResult;

      case 'profiles.save': {
        const prof = p.profile as DisplayProfile;
        const idx = this.profiles.findIndex((x) => x.id === prof.id);
        const now = new Date().toISOString();
        const saved = { ...prof, updatedAt: now, createdAt: prof.createdAt || now };
        if (saved.slot) {
          this.profiles = this.profiles.map((x) => (x.slot === saved.slot && x.id !== saved.id ? { ...x, slot: null } : x));
        }
        if (idx >= 0) this.profiles[idx] = saved;
        else this.profiles.push(saved);
        return { profiles: structuredClone(this.profiles), saved } as TResult;
      }

      case 'profiles.captureCurrent': {
        const now = new Date().toISOString();
        const slot = (p.slot as ProfileSlot) ?? null;
        const keepMode = typeof p.includeDisplayMode === 'boolean' ? p.includeDisplayMode : slot !== null;
        const keepAspectVrr = typeof p.includeAspectAndVrr === 'boolean' ? p.includeAspectAndVrr : slot !== null;
        const snapshot: ProfileSnapshot = {
          ...(keepMode ? { displayMode: this.features.displayMode } : {}),
          brightness: this.features.brightness,
          contrast: this.features.contrast,
          blackEqualizer: this.features.blackEqualizer,
          sharpness: this.features.sharpness,
          overdrive: this.features.overdrive,
          overdriveUser: this.features.overdriveUser,
          mprt: this.features.mprt,
          colorTemp: this.features.colorTemp,
          colorTempRed: this.features.colorTempRed,
          colorTempGreen: this.features.colorTempGreen,
          colorTempBlue: this.features.colorTempBlue,
          gamma: this.features.gamma,
          colorSpace: this.features.colorSpace,
          blueLightFilter: this.features.blueLightFilter,
          dcr: this.features.dcr,
          ...(keepAspectVrr ? { adaptiveSync: this.features.adaptiveSync, aspectRatio: this.features.aspectRatio } : {}),
          sixAxisHue: { ...this.features.sixAxisHue },
          sixAxisSaturation: { ...this.features.sixAxisSaturation },
        };
        const overwriteId = p.overwriteProfileId as string | undefined;
        let saved: DisplayProfile;
        if (overwriteId) {
          const existing = this.profiles.find((x) => x.id === overwriteId);
          saved = {
            ...(existing ?? {
              id: overwriteId,
              name: String(p.name || 'Custom Profile'),
              slot,
              createdAt: now,
              updatedAt: now,
              settings: snapshot,
            }),
            name: String(p.name || existing?.name || 'Custom Profile'),
            gameTag: (p.gameTag as string | undefined) ?? existing?.gameTag,
            updatedAt: now,
            settings: snapshot,
          };
          this.profiles = this.profiles.map((x) => (x.id === overwriteId ? saved : x));
        } else {
          if (slot) {
            this.profiles = this.profiles.map((x) => (x.slot === slot ? { ...x, slot: null } : x));
          }
          saved = {
            id: `prof_${Date.now()}`,
            name: String(p.name || 'My KTC 25M1 Profile'),
            gameTag: p.gameTag as string | undefined,
            author: 'Local',
            slot,
            createdAt: now,
            updatedAt: now,
            settings: snapshot,
          };
          this.profiles.push(saved);
        }
        this.activeProfileId = saved.id;
        return { profiles: structuredClone(this.profiles), saved } as TResult;
      }

      case 'profiles.resetBuiltIn': {
        const prof = this.profiles.find((x) => x.id === p.id);
        if (!prof) throw new Error('Profile not found');
        const restored = { ...prof, userModified: false, updatedAt: new Date().toISOString() };
        this.profiles = this.profiles.map((x) => (x.id === prof.id ? restored : x));
        return { profiles: structuredClone(this.profiles), restored } as TResult;
      }

      case 'profiles.delete': {
        this.profiles = this.profiles.filter((x) => x.id !== p.id);
        if (this.activeProfileId === p.id) this.activeProfileId = null;
        return { profiles: structuredClone(this.profiles) } as TResult;
      }

      case 'profiles.assignSlot': {
        const id = String(p.id);
        const slot = (p.slot as ProfileSlot) ?? null;
        this.profiles = this.profiles.map((x) => {
          if (x.id === id) return { ...x, slot };
          if (slot && x.slot === slot) return { ...x, slot: null };
          return x;
        });
        return { profiles: structuredClone(this.profiles) } as TResult;
      }

      case 'profiles.apply': {
        const prof = this.profiles.find((x) => x.id === p.id);
        if (!prof) throw new Error('Profile not found');
        this.applySnapshotLocal(prof.settings);
        this.activeProfileId = prof.id;
        this.pushLog({
          op: 'SET',
          vcpHex: 'BATCH',
          featureKey: `profile:${prof.name}`,
          latencyMs: 280,
          ok: true,
          note: `Applied profile "${prof.name}"`,
        });
        const res: ApplyProfileResult = {
          appliedId: prof.id,
          mismatches: [],
          features: this.cloneFeatures(),
        };
        return res as TResult;
      }

      case 'profiles.previewStart': {
        if (!this.previewBackup) {
          this.previewBackup = {
            displayMode: this.features.displayMode,
            brightness: this.features.brightness,
            contrast: this.features.contrast,
            blackEqualizer: this.features.blackEqualizer,
            sharpness: this.features.sharpness,
            overdrive: this.features.overdrive,
            overdriveUser: this.features.overdriveUser,
            mprt: this.features.mprt,
            colorTemp: this.features.colorTemp,
            colorTempRed: this.features.colorTempRed,
            colorTempGreen: this.features.colorTempGreen,
            colorTempBlue: this.features.colorTempBlue,
            gamma: this.features.gamma,
            colorSpace: this.features.colorSpace,
            blueLightFilter: this.features.blueLightFilter,
            dcr: this.features.dcr,
            adaptiveSync: this.features.adaptiveSync,
            aspectRatio: this.features.aspectRatio,
            sixAxisHue: { ...this.features.sixAxisHue },
            sixAxisSaturation: { ...this.features.sixAxisSaturation },
          };
        }
        this.applySnapshotLocal(p.settings as ProfileSnapshot);
        return { previewActive: true, features: this.cloneFeatures() } as TResult;
      }

      case 'profiles.previewCommit':
      case 'profiles.previewDiscard': {
        this.previewBackup = null;
        this.emit('profiles.previewChanged', { previewActive: false, previewLabel: null });
        return { previewActive: false, features: this.cloneFeatures() } as TResult;
      }

      case 'profiles.previewRevert': {
        if (this.previewBackup) {
          this.applySnapshotLocal(this.previewBackup);
          this.previewBackup = null;
        }
        this.emit('profiles.previewChanged', { previewActive: false, previewLabel: null });
        return { previewActive: false, features: this.cloneFeatures() } as TResult;
      }

      case 'profiles.exportCode': {
        const prof = this.profiles.find((x) => x.id === p.id);
        if (!prof) throw new Error('Profile not found');
        const exportObj = {
          format: 'ktcz-v1',
          model: 'KTC-25M1',
          name: prof.name,
          gameTag: prof.gameTag,
          description: prof.description,
          author: prof.author ?? 'User',
          settings: prof.settings,
        };
        const json = JSON.stringify(exportObj, null, 2);
        const rawBytes = new TextEncoder().encode(JSON.stringify(exportObj));
        let payloadBytes = rawBytes;
        if (typeof CompressionStream !== 'undefined') {
          const cs = new CompressionStream('gzip');
          const writer = cs.writable.getWriter();
          void writer.write(rawBytes);
          void writer.close();
          payloadBytes = new Uint8Array(await new Response(cs.readable).arrayBuffer());
        }
        let bin = '';
        payloadBytes.forEach((b) => (bin += String.fromCharCode(b)));
        const b64 = btoa(bin).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
        return {
          shareCode: `KTCZ1:${b64}`,
          json,
          filename: `${prof.name.replace(/[^a-zA-Z0-9\u4e00-\u9fa5_-]/g, '_')}.ktcz`,
        } as TResult;
      }

      case 'profiles.parseShareCode': {
        const input = String(p.input ?? '').trim();
        let parsed: Record<string, unknown>;
        if (input.startsWith('KTCZ1:')) {
          let b64 = input.slice(6).replace(/-/g, '+').replace(/_/g, '/');
          while (b64.length % 4 !== 0) b64 += '=';
          const bin = atob(b64);
          let bytes = Uint8Array.from(bin, (c) => c.charCodeAt(0));
          // Detect gzip magic bytes 0x1F 0x8B; also stay compatible with legacy plain base64url codes
          if (bytes.length >= 2 && bytes[0] === 0x1f && bytes[1] === 0x8b && typeof DecompressionStream !== 'undefined') {
            const ds = new DecompressionStream('gzip');
            const writer = ds.writable.getWriter();
            void writer.write(bytes);
            void writer.close();
            bytes = new Uint8Array(await new Response(ds.readable).arrayBuffer());
          }
          parsed = JSON.parse(new TextDecoder().decode(bytes));
        } else {
          parsed = JSON.parse(input);
        }
        const now = new Date().toISOString();
        const profile: DisplayProfile = {
          id: `imp_${Date.now()}`,
          name: String(parsed.name || 'Imported Profile'),
          gameTag: parsed.gameTag ? String(parsed.gameTag) : undefined,
          description: parsed.description ? String(parsed.description) : undefined,
          author: parsed.author ? String(parsed.author) : 'Shared',
          slot: null,
          createdAt: now,
          updatedAt: now,
          settings: (parsed.settings as ProfileSnapshot) || {},
        };
        return { profile } as TResult;
      }

      case 'autogame.listRules':
        return {
          enabled: this.preferences.autoGameModeEnabled,
          defaultDesktopProfileId: this.preferences.defaultDesktopProfileId,
          currentMatchedProcess: null,
          rules: structuredClone(this.autoGameRules),
        } as TResult;

      case 'autogame.saveRule': {
        const rule = p.rule as AutoGameRule;
        const idx = this.autoGameRules.findIndex((x) => x.id === rule.id);
        if (idx >= 0) this.autoGameRules[idx] = rule;
        else this.autoGameRules.push(rule);
        return { rules: structuredClone(this.autoGameRules) } as TResult;
      }

      case 'autogame.deleteRule': {
        this.autoGameRules = this.autoGameRules.filter((x) => x.id !== p.id);
        return { rules: structuredClone(this.autoGameRules) } as TResult;
      }

      case 'autogame.setEnabled': {
        this.preferences.autoGameModeEnabled = Boolean(p.enabled);
        if ('defaultDesktopProfileId' in p) {
          this.preferences.defaultDesktopProfileId = (p.defaultDesktopProfileId as string | null) ?? null;
        }
        return {
          enabled: this.preferences.autoGameModeEnabled,
          defaultDesktopProfileId: this.preferences.defaultDesktopProfileId,
        } as TResult;
      }

      case 'autogame.listRunningApps': {
        const apps: RunningAppInfo[] = [
          { processName: 'cs2.exe', windowTitle: 'Counter-Strike 2', executablePath: 'D:\\SteamLibrary\\steamapps\\common\\Counter-Strike Global Offensive\\game\\bin\\win64\\cs2.exe' },
          { processName: 'VALORANT-Win64-Shipping.exe', windowTitle: 'VALORANT', executablePath: 'C:\\Riot Games\\VALORANT\\live\\ShooterGame\\Binaries\\Win64\\VALORANT-Win64-Shipping.exe' },
          { processName: 'r5apex.exe', windowTitle: 'Apex Legends', executablePath: 'D:\\SteamLibrary\\steamapps\\common\\Apex Legends\\r5apex.exe' },
          { processName: 'chrome.exe', windowTitle: 'Google Chrome', executablePath: 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe' },
        ];
        return { apps } as TResult;
      }

      case 'hotkeys.list':
        return { hotkeys: structuredClone(this.hotkeys) } as TResult;

      case 'hotkeys.update': {
        this.hotkeys = structuredClone(p.hotkeys as HotkeyBinding[]);
        return { hotkeys: structuredClone(this.hotkeys), conflicts: [] } as TResult;
      }

      case 'preferences.update': {
        this.preferences = { ...this.preferences, ...(p as Partial<AppPreferences>) };
        return { preferences: structuredClone(this.preferences) } as TResult;
      }

      case 'window.control':
        return { ok: true } as TResult;

      case 'hud.test':
        return { ok: true } as TResult;

      case 'features.resetBlackLevel': {
        this.features.blackLevelRed = 50;
        this.features.blackLevelGreen = 50;
        this.features.blackLevelBlue = 50;
        return { features: this.cloneFeatures() } as TResult;
      }

      case 'display.getLinkHealth':
      case 'display.triggerSelfHeal': {
        return {
          health: {
            monitor: {
              ...this.monitor,
              targetWidth: 1920,
              targetHeight: 1080,
              pixelClockHz: 935000000,
              hTotal: 2080,
              vTotal: 1125,
              vBlankUs: 100.1,
              bitsPerChannel: 8,
              colorEncoding: 'RGB',
              scalingMode: 'Identity',
              hdrSupported: true,
              wcgSupported: true,
              wcgActive: false,
              sdrWhiteLevelNits: 80,
            },
            timingReport: { horizontalRaw: 44440, verticalCentiHz: 39502, statusByte: 3, horizontalKhz: 444.4, verticalHz: 395.02, outOfRange: false, unstable: false, stable: true },
            nvidia: {
              available: true,
              displayName: '\\\\.\\DISPLAY1',
              digitalVibrance: 50,
              digitalVibranceMin: 0,
              digitalVibranceMax: 100,
              digitalVibranceDefault: 50,
              adaptiveSync: { available: true, disabledInDriver: false, frameSplittingDisabled: false, maxFrameIntervalUs: 0 },
              customModeCount: 0,
              activeTrialPresetId: null,
              trialExpiresAtUtc: null,
            },
            gpuLut: { available: true, config: { enabled: false, shadowLift: 0, contrastCurve: 0, gamma: 1.0 }, circadianWarmth: 0, maxDeviationFromIdentity: 0, externallyOverridden: false },
            mhc2: { available: true, enabled: false, profileFileName: 'KtcZDeck_25M1_sRGB_MHC2.icm', deviceKey: 'MOCK', matrix3x3: [1, 0, 0, 0, 1, 0, 0, 0, 1], note: '当前为显示器原生色域直通' },
            circadian: { enabled: false, pausedForGame: false, nightFactor: 0, targetBrightness: 76, targetWarmth: 0, phaseLabel: '日间', lastAppliedAt: null },
            selfHeal: { enabled: true, autoApplyOnStartup: true, lastHealAt: null, lastHealReason: null, lastHealProfileName: null, lastHealMismatchCount: 0, totalHealCount: 0 },
            currentMode: { width: 1920, height: 1080, refreshHz: 400, bitsPerPel: 32, fixedOutput: 0 },
            alerts: [{ code: 'healthy', severity: 'ok', title: 'DisplayPort 链路与驱动状态健康', detail: '原生 1920×1080 @ 399.57 Hz · 8 bpc RGB' }],
            isGpuScaled43: false,
            bandwidthGbps: 22.44,
          },
          qftPresets: [],
          modePresets: [],
        } as TResult;
      }

      case 'display.setGpuVibrance':
      case 'display.setGpuLut':
      case 'display.resetGpuLut':
      case 'display.setMhc2Srgb':
      case 'display.applyMode':
      case 'display.restoreNativeMode':
      case 'display.qftStartTrial':
      case 'display.qftConfirmTrial':
      case 'display.qftRevertTrial':
      case 'display.setCircadian':
        return { ok: true, message: 'Mock 模式已受理', ...(await this.invoke('display.getLinkHealth')) } as TResult;

      case 'diagnostics.getAppLogs':
        return {
          lines: [
            `${new Date().toISOString()} [INFO] [App] Mock mode active`,
            `${new Date().toISOString()} [INFO] [AutoGame] Seeded desktop context`,
          ],
          logPath: '%LOCALAPPDATA%\\KtcZDeck\\logs\\zdeck.log',
        } as TResult;

      case 'diagnostics.openLogFolder':
        return { ok: true, path: '%LOCALAPPDATA%\\KtcZDeck\\logs' } as TResult;

      default:
        throw new Error(`Unknown mock RPC method: ${method}`);
    }
  }

  private applySnapshotLocal(s: ProfileSnapshot) {
    if (s.displayMode !== undefined) this.features.displayMode = s.displayMode;
    if (s.mprt !== undefined) this.features.mprt = s.mprt;
    if (s.adaptiveSync !== undefined) this.features.adaptiveSync = s.adaptiveSync;
    if (s.dcr !== undefined) this.features.dcr = s.dcr;
    if (s.colorSpace !== undefined) this.features.colorSpace = s.colorSpace;
    if (s.colorTemp !== undefined) this.features.colorTemp = s.colorTemp;
    if (s.colorTempRed !== undefined) this.features.colorTempRed = s.colorTempRed;
    if (s.colorTempGreen !== undefined) this.features.colorTempGreen = s.colorTempGreen;
    if (s.colorTempBlue !== undefined) this.features.colorTempBlue = s.colorTempBlue;
    if (s.blackLevelRed !== undefined) this.features.blackLevelRed = s.blackLevelRed;
    if (s.blackLevelGreen !== undefined) this.features.blackLevelGreen = s.blackLevelGreen;
    if (s.blackLevelBlue !== undefined) this.features.blackLevelBlue = s.blackLevelBlue;
    if (s.gamma !== undefined) this.features.gamma = s.gamma;
    if (s.blueLightFilter !== undefined) this.features.blueLightFilter = s.blueLightFilter;
    if (s.brightness !== undefined) this.features.brightness = s.brightness;
    if (s.contrast !== undefined) this.features.contrast = s.contrast;
    if (s.blackEqualizer !== undefined) this.features.blackEqualizer = s.blackEqualizer;
    if (s.sharpness !== undefined) this.features.sharpness = s.sharpness;
    if (s.overdrive !== undefined) this.features.overdrive = s.overdrive;
    if (s.overdriveUser !== undefined) this.features.overdriveUser = s.overdriveUser;
    if (s.aspectRatio !== undefined) this.features.aspectRatio = s.aspectRatio;
    if (s.sixAxisHue) this.features.sixAxisHue = { ...this.features.sixAxisHue, ...s.sixAxisHue };
    if (s.sixAxisSaturation) {
      this.features.sixAxisSaturation = { ...this.features.sixAxisSaturation, ...s.sixAxisSaturation };
    }
  }

  subscribe(handler: EventHandler): () => void {
    this.listeners.add(handler);
    return () => this.listeners.delete(handler);
  }
}

let singletonBridge: HardwareBridge | null = null;

export function getBridge(): HardwareBridge {
  if (!singletonBridge) {
    singletonBridge = window.chrome?.webview ? new WebView2Bridge() : new MockHardwareBridge();
  }
  return singletonBridge;
}
