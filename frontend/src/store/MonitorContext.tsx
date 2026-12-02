import React, { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { getBridge, RpcError } from '../bridge/bridge';
import {
  AppPreferences,
  ApplyProfileResult,
  AutoGameRule,
  BootstrapPayload,
  BridgeEvent,
  BusLogEntry,
  CircadianConfig,
  DisplayModePreset,
  DisplayProfile,
  FEATURE_LABELS_ZH,
  FeatureKey,
  GpuLutConfig,
  HotkeyBinding,
  LinkHealthSnapshot,
  MonitorFeatures,
  MonitorIdentity,
  MonitorStateChangedPayload,
  NavTabId,
  ProfileSlot,
  ProfileSnapshot,
  QftPreset,
  SetFeatureResult,
  SyncTelemetry,
} from '../types/ipc';

export interface UiToast {
  id: string;
  tone: 'info' | 'success' | 'warn' | 'error';
  title: string;
  detail?: string;
}

export type WindowCommand =
  | 'minimize'
  | 'maximize'
  | 'hide_to_tray'
  | 'close'
  | 'toggle_topmost'
  | 'start_drag'
  | 'resize_left'
  | 'resize_right'
  | 'resize_top'
  | 'resize_top_left'
  | 'resize_top_right'
  | 'resize_bottom'
  | 'resize_bottom_left'
  | 'resize_bottom_right';

export interface PreviewState {
  active: boolean;
  label: string;
  profileDraft?: DisplayProfile;
}

interface HostStateSyncPayload {
  monitor: MonitorIdentity;
  features: MonitorFeatures;
  telemetry: SyncTelemetry;
  profiles: DisplayProfile[];
  activeProfileId: string | null;
  applyingProfileId?: string | null;
  currentMatchedProcess?: string | null;
  previewActive?: boolean;
  previewLabel?: string | null;
  recentLogs?: BusLogEntry[];
  isMaximized?: boolean;
}

interface MonitorContextValue {
  loading: boolean;
  isMock: boolean;
  activeTab: NavTabId;
  setActiveTab: (tab: NavTabId) => void;
  consoleOpen: boolean;
  setConsoleOpen: (open: boolean) => void;
  importModalOpen: boolean;
  setImportModalOpen: (open: boolean) => void;
  captureModalOpen: boolean;
  setCaptureModalOpen: (open: boolean) => void;
  isMaximized: boolean;

  monitor: MonitorIdentity | null;
  features: MonitorFeatures | null;
  telemetry: SyncTelemetry | null;
  profiles: DisplayProfile[];
  activeProfileId: string | null;
  autoGameRules: AutoGameRule[];
  currentMatchedProcess: string | null;
  hotkeys: HotkeyBinding[];
  preferences: AppPreferences | null;
  logs: BusLogEntry[];
  flashedKeys: Set<string>;
  busyKeys: Set<string>;
  applyingProfileId: string | null;
  preview: PreviewState;
  toasts: UiToast[];
  linkHealth: LinkHealthSnapshot | null;
  qftPresets: QftPreset[];
  modePresets: DisplayModePreset[];

  pushToast: (toast: Omit<UiToast, 'id'>) => void;
  dismissToast: (id: string) => void;
  syncAll: (force?: boolean) => Promise<void>;
  refreshLinkHealth: () => Promise<LinkHealthSnapshot | null>;
  setGpuVibrance: (level: number) => Promise<void>;
  setGpuLut: (config: GpuLutConfig, persistDesktop?: boolean) => Promise<void>;
  resetGpuLut: (persistDesktop?: boolean) => Promise<void>;
  setMhc2Srgb: (enabled: boolean, persistDesktop?: boolean) => Promise<void>;
  applyDisplayMode: (params: { presetId?: string; width?: number; height?: number; refreshHz?: number; gpuStretched?: boolean }) => Promise<void>;
  restoreNativeDisplayMode: () => Promise<void>;
  startQftTrial: (presetId: string, rollbackSeconds?: number) => Promise<void>;
  confirmQftTrial: (saveToDriver?: boolean) => Promise<void>;
  revertQftTrial: () => Promise<void>;
  setCircadian: (config: CircadianConfig) => Promise<void>;
  triggerSelfHeal: () => Promise<void>;
  resetBlackLevel: () => Promise<void>;
  readCapabilities: () => Promise<string | null>;
  setFeature: (key: FeatureKey, value: number | boolean, opts?: { debounceMs?: number }) => void;
  setColorVibrance: (level: number) => Promise<void>;
  resetSixAxis: (target: 'hue' | 'saturation' | 'both') => Promise<void>;
  resetCurrentMode: () => Promise<void>;
  factoryReset: () => Promise<void>;
  applyProfile: (id: string) => Promise<ApplyProfileResult | null>;
  applySlot: (slot: Exclude<ProfileSlot, null>) => Promise<void>;
  saveProfile: (profile: DisplayProfile) => Promise<DisplayProfile | null>;
  captureCurrentProfile: (params: {
    name: string;
    gameTag?: string;
    slot?: ProfileSlot;
    overwriteProfileId?: string;
    includeDisplayMode?: boolean;
    includeAspectAndVrr?: boolean;
    includeGpuSettings?: boolean;
  }) => Promise<DisplayProfile | null>;
  resetBuiltInProfile: (id: string) => Promise<DisplayProfile | null>;
  deleteProfile: (id: string) => Promise<void>;
  assignProfileSlot: (id: string, slot: ProfileSlot) => Promise<void>;
  startPreview: (settings: ProfileSnapshot, label: string, profileDraft?: DisplayProfile) => Promise<void>;
  commitPreview: () => Promise<void>;
  discardPreview: () => Promise<void>;
  revertPreview: () => Promise<void>;
  exportProfileCode: (id: string) => Promise<{ shareCode: string; json: string; filename: string }>;
  parseShareCode: (input: string) => Promise<DisplayProfile>;
  saveAutoGameRule: (rule: AutoGameRule) => Promise<void>;
  deleteAutoGameRule: (id: string) => Promise<void>;
  setAutoGameEnabled: (enabled: boolean, defaultDesktopProfileId?: string | null) => Promise<void>;
  updateHotkeys: (hotkeys: HotkeyBinding[]) => Promise<Array<{ action: string; reason: string }>>;
  updatePreferences: (patch: Partial<AppPreferences>) => Promise<void>;
  windowControl: (command: WindowCommand) => Promise<void>;
  testHud: (title?: string, subtitle?: string) => Promise<void>;
  getAppLogs: () => Promise<{ lines: string[]; logPath: string }>;
  openLogFolder: () => Promise<void>;
  simulateExternalOsd?: () => void;
}

const MonitorContext = createContext<MonitorContextValue | null>(null);

function applyOptimisticFeature(prev: MonitorFeatures, key: FeatureKey, value: number | boolean): MonitorFeatures {
  if (key.startsWith('sixAxisHue.')) {
    const ch = key.split('.')[1] as keyof MonitorFeatures['sixAxisHue'];
    return { ...prev, sixAxisHue: { ...prev.sixAxisHue, [ch]: Number(value) } };
  }
  if (key.startsWith('sixAxisSaturation.')) {
    const ch = key.split('.')[1] as keyof MonitorFeatures['sixAxisSaturation'];
    return { ...prev, sixAxisSaturation: { ...prev.sixAxisSaturation, [ch]: Number(value) } };
  }
  return { ...prev, [key]: value } as MonitorFeatures;
}

export const MonitorProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const bridge = useMemo(() => getBridge(), []);

  const [loading, setLoading] = useState(true);
  const [activeTab, setActiveTab] = useState<NavTabId>('quick');
  const [consoleOpen, setConsoleOpen] = useState(false);
  const [importModalOpen, setImportModalOpen] = useState(false);
  const [captureModalOpen, setCaptureModalOpen] = useState(false);
  const [isMaximized, setIsMaximized] = useState(false);

  const [monitor, setMonitor] = useState<MonitorIdentity | null>(null);
  const [features, setFeatures] = useState<MonitorFeatures | null>(null);
  const [telemetry, setTelemetry] = useState<SyncTelemetry | null>(null);
  const [profiles, setProfiles] = useState<DisplayProfile[]>([]);
  const [activeProfileId, setActiveProfileId] = useState<string | null>(null);
  const [autoGameRules, setAutoGameRules] = useState<AutoGameRule[]>([]);
  const [currentMatchedProcess, setCurrentMatchedProcess] = useState<string | null>(null);
  const [hotkeys, setHotkeys] = useState<HotkeyBinding[]>([]);
  const [preferences, setPreferences] = useState<AppPreferences | null>(null);
  const [logs, setLogs] = useState<BusLogEntry[]>([]);
  const [flashedKeys, setFlashedKeys] = useState<Set<string>>(new Set());
  const [busyKeys, setBusyKeys] = useState<Set<string>>(new Set());
  const [applyingProfileId, setApplyingProfileId] = useState<string | null>(null);
  const [preview, setPreview] = useState<PreviewState>({ active: false, label: '' });
  const [toasts, setToasts] = useState<UiToast[]>([]);
  const [linkHealth, setLinkHealth] = useState<LinkHealthSnapshot | null>(null);
  const [qftPresets, setQftPresets] = useState<QftPreset[]>([]);
  const [modePresets, setModePresets] = useState<DisplayModePreset[]>([]);

  // Per-key serialized write queue + optimistic value protection prevents slider jitter/snap-back during polling or fast drags.
  const debounceTimers = useRef<Map<FeatureKey, number>>(new Map());
  const inFlightKeys = useRef<Set<FeatureKey>>(new Set());
  const pendingWrites = useRef<Map<FeatureKey, number | boolean>>(new Map());
  const optimisticValues = useRef<Map<FeatureKey, number | boolean>>(new Map());
  const flashTimers = useRef<Map<string, number>>(new Map());

  const mergeIncomingFeatures = useCallback((incoming: MonitorFeatures): MonitorFeatures => {
    if (optimisticValues.current.size === 0) return incoming;
    let merged = incoming;
    for (const [key, value] of optimisticValues.current.entries()) {
      if (debounceTimers.current.has(key) || inFlightKeys.current.has(key) || pendingWrites.current.has(key)) {
        merged = applyOptimisticFeature(merged, key, value);
      }
    }
    return merged;
  }, []);

  const pushToast = useCallback((toast: Omit<UiToast, 'id'>) => {
    const id = `t_${Date.now()}_${Math.random().toString(36).slice(2, 6)}`;
    setToasts((prev) => [...prev.slice(-3), { ...toast, id }]);
    window.setTimeout(() => {
      setToasts((prev) => prev.filter((x) => x.id !== id));
    }, 3400);
  }, []);

  const dismissToast = useCallback((id: string) => {
    setToasts((prev) => prev.filter((x) => x.id !== id));
  }, []);

  const triggerExternalFlash = useCallback((keys: string[]) => {
    if (!keys.length) return;
    setFlashedKeys((prev) => {
      const next = new Set(prev);
      keys.forEach((k) => next.add(k));
      return next;
    });
    keys.forEach((k) => {
      const existing = flashTimers.current.get(k);
      if (existing) window.clearTimeout(existing);
      const t = window.setTimeout(() => {
        setFlashedKeys((prev) => {
          const next = new Set(prev);
          next.delete(k);
          return next;
        });
        flashTimers.current.delete(k);
      }, 1500);
      flashTimers.current.set(k, t);
    });
  }, []);

  useEffect(() => {
    let mounted = true;
    bridge
      .invoke<BootstrapPayload>('monitor.getBootstrap')
      .then((data) => {
        if (!mounted) return;
        setMonitor(data.monitor);
        setFeatures(mergeIncomingFeatures(data.features));
        setTelemetry(data.telemetry);
        setProfiles(data.profiles);
        setActiveProfileId(data.activeProfileId);
        setApplyingProfileId(data.applyingProfileId ?? null);
        setAutoGameRules(data.autoGameRules);
        setHotkeys(data.hotkeys);
        setPreferences(data.preferences);
        setLogs(data.recentLogs || []);
        setCurrentMatchedProcess(data.currentMatchedProcess ?? null);
        setIsMaximized(Boolean(data.isMaximized));
        if (data.previewActive) {
          setPreview({ active: true, label: data.previewLabel || '实时预览' });
        }
        setLoading(false);
        bridge
          .invoke<{ health: LinkHealthSnapshot; qftPresets: QftPreset[]; modePresets: DisplayModePreset[] }>('display.getLinkHealth')
          .then((res) => {
            if (!mounted) return;
            setLinkHealth(res.health);
            setQftPresets(res.qftPresets ?? []);
            setModePresets(res.modePresets ?? []);
          })
          .catch(() => {});
      })
      .catch((err) => {
        if (!mounted) return;
        setLoading(false);
        pushToast({ tone: 'error', title: '初始化硬件通信失败', detail: String(err.message || err) });
      });

    const unsub = bridge.subscribe((ev: BridgeEvent) => {
      if (ev.event === 'host.stateSync') {
        const p = ev.payload as HostStateSyncPayload;
        setMonitor(p.monitor);
        setFeatures(mergeIncomingFeatures(p.features));
        setTelemetry(p.telemetry);
        if (p.profiles) setProfiles(p.profiles);
        setActiveProfileId(p.activeProfileId ?? null);
        setApplyingProfileId(p.applyingProfileId ?? null);
        setCurrentMatchedProcess(p.currentMatchedProcess ?? null);
        setIsMaximized(Boolean(p.isMaximized));
        if (p.recentLogs) setLogs(p.recentLogs);
        setPreview((prev) =>
          p.previewActive
            ? { active: true, label: p.previewLabel || prev.label || '实时预览', profileDraft: prev.profileDraft }
            : { active: false, label: '' }
        );
      } else if (ev.event === 'link.healthChanged') {
        const snap = ev.payload as LinkHealthSnapshot;
        setLinkHealth(snap);
        if (snap?.monitor) setMonitor(snap.monitor);
      } else if (ev.event === 'window.stateChanged') {
        const p = ev.payload as { maximized: boolean };
        setIsMaximized(Boolean(p.maximized));
      } else if (ev.event === 'monitor.stateChanged') {
        const p = ev.payload as MonitorStateChangedPayload;
        setFeatures(mergeIncomingFeatures(p.features));
        setTelemetry(p.telemetry);
        if (p.source === 'osd_external' && p.changedKeys?.length) {
          triggerExternalFlash(p.changedKeys);
          const names = p.changedKeys
            .slice(0, 3)
            .map((k) => FEATURE_LABELS_ZH[k] ?? k)
            .join('、');
          pushToast({
            tone: 'info',
            title: '已同步实体 OSD 外部变更',
            detail: `${names}${p.changedKeys.length > 3 ? ` 等 ${p.changedKeys.length} 项` : ''}`,
          });
        }
      } else if (ev.event === 'monitor.connectionChanged') {
        const p = ev.payload as { monitor: MonitorIdentity; telemetry: SyncTelemetry };
        setMonitor(p.monitor);
        setTelemetry(p.telemetry);
      } else if (ev.event === 'profiles.activeChanged') {
        const p = ev.payload as {
          activeProfileId: string | null;
          profileName?: string | null;
          displayMode?: number;
          source?: string;
          syncing?: boolean;
        };
        setActiveProfileId(p.activeProfileId);
        setApplyingProfileId(p.syncing && p.activeProfileId ? p.activeProfileId : null);
        if (p.source === 'physical_sync' && p.profileName) {
          pushToast({
            tone: 'success',
            title: `物理快捷键 #${p.displayMode ?? ''} 已联动同步`,
            detail: `已自动套用「${p.profileName}」全部参数`,
          });
        }
      } else if (ev.event === 'profiles.previewChanged') {
        const p = ev.payload as { previewActive: boolean; previewLabel?: string | null };
        setPreview((prev) =>
          p.previewActive
            ? { active: true, label: p.previewLabel || prev.label || '实时预览', profileDraft: prev.profileDraft }
            : { active: false, label: '' }
        );
      } else if (ev.event === 'autogame.switched') {
        const p = ev.payload as { processName: string | null; profileId: string; profileName: string };
        setCurrentMatchedProcess(p.processName);
        setActiveProfileId(p.profileId);
        pushToast({
          tone: 'success',
          title: p.processName ? `Auto Game Mode · ${p.processName}` : 'Auto Game Mode · 已恢复桌面配置',
          detail: `已切换至「${p.profileName}」`,
        });
      } else if (ev.event === 'hotkey.triggered') {
        const p = ev.payload as { action: string; summary: string };
        pushToast({ tone: 'info', title: '全局快捷键已触发', detail: p.summary });
      } else if (ev.event === 'bus.log') {
        const entry = ev.payload as BusLogEntry;
        setLogs((prev) => [...prev.slice(-249), entry]);
      }
    });

    return () => {
      mounted = false;
      unsub();
    };
  }, [bridge, mergeIncomingFeatures, pushToast, triggerExternalFlash]);

  const syncAll = useCallback(
    async (force = true) => {
      let prevState: SyncTelemetry['syncState'] = 'synced';
      try {
        setTelemetry((prev) => {
          if (prev) prevState = prev.syncState;
          return prev ? { ...prev, syncState: 'syncing' } : prev;
        });
        const res = await bridge.invoke<{
          monitor: MonitorIdentity;
          features: MonitorFeatures;
          telemetry: SyncTelemetry;
        }>('monitor.syncAll', { force });
        setMonitor(res.monitor);
        setFeatures(mergeIncomingFeatures(res.features));
        setTelemetry(res.telemetry);
        pushToast({ tone: 'success', title: '硬件同步完成', detail: `${res.monitor.modelName} · ${Math.round(res.monitor.refreshRateHz)}Hz` });
      } catch (err) {
        setTelemetry((prev) => (prev && prev.syncState === 'syncing' ? { ...prev, syncState: prevState === 'syncing' ? 'degraded' : prevState } : prev));
        pushToast({ tone: 'error', title: '同步失败', detail: String((err as Error).message) });
      }
    },
    [bridge, mergeIncomingFeatures, pushToast]
  );

  const readCapabilities = useCallback(async () => {
    try {
      const res = await bridge.invoke<{ monitor: MonitorIdentity; capabilitiesRaw: string | null }>('monitor.readCapabilities');
      setMonitor(res.monitor);
      pushToast({ tone: 'success', title: '已读取并缓存 MCCS Capabilities' });
      return res.capabilitiesRaw;
    } catch (err) {
      pushToast({ tone: 'error', title: '读取 Capabilities 失败', detail: String((err as Error).message) });
      return null;
    }
  }, [bridge, pushToast]);

  const drainFeatureKey = useCallback(
    async (key: FeatureKey) => {
      if (inFlightKeys.current.has(key)) return;
      inFlightKeys.current.add(key);
      setBusyKeys((prev) => new Set(prev).add(key));
      let lastRes: SetFeatureResult | null = null;
      try {
        while (pendingWrites.current.has(key)) {
          const nextValue = pendingWrites.current.get(key)!;
          pendingWrites.current.delete(key);
          try {
            const res = await bridge.invoke<SetFeatureResult>('monitor.setFeature', { key, value: nextValue });
            lastRes = res;
            if (!res.accepted && !res.superseded && !pendingWrites.current.has(key)) {
              pushToast({
                tone: 'warn',
                title: `${FEATURE_LABELS_ZH[key] ?? key} 已被硬件锁定`,
                detail: res.lockedReason || `固件回读维持 ${String(res.actualValue)}`,
              });
            }
          } catch (err) {
            if (err instanceof RpcError && err.code === 'CANCELLED') continue;
            pushToast({ tone: 'error', title: `写入 ${FEATURE_LABELS_ZH[key] ?? key} 失败`, detail: String((err as Error).message) });
          }
        }
      } finally {
        inFlightKeys.current.delete(key);
        if (!debounceTimers.current.has(key) && !pendingWrites.current.has(key)) {
          optimisticValues.current.delete(key);
        }
        setBusyKeys((prev) => {
          const next = new Set(prev);
          next.delete(key);
          return next;
        });
        if (lastRes) {
          setFeatures(mergeIncomingFeatures(lastRes.features));
        }
      }
    },
    [bridge, mergeIncomingFeatures, pushToast]
  );

  const setFeature = useCallback(
    (key: FeatureKey, value: number | boolean, opts?: { debounceMs?: number }) => {
      optimisticValues.current.set(key, value);
      setFeatures((prev) => (prev ? applyOptimisticFeature(prev, key, value) : prev));
      const existing = debounceTimers.current.get(key);
      if (existing) window.clearTimeout(existing);

      const delay = opts?.debounceMs ?? 0;
      if (delay <= 0) {
        debounceTimers.current.delete(key);
        pendingWrites.current.set(key, value);
        void drainFeatureKey(key);
      } else {
        const t = window.setTimeout(() => {
          debounceTimers.current.delete(key);
          pendingWrites.current.set(key, value);
          void drainFeatureKey(key);
        }, delay);
        debounceTimers.current.set(key, t);
      }
    },
    [drainFeatureKey]
  );

  const setColorVibrance = useCallback(
    async (level: number) => {
      const sat = Math.max(0, Math.min(20, Math.round(level))) * 5;
      setFeatures((prev) =>
        prev
          ? {
              ...prev,
              sixAxisSaturation: { red: sat, yellow: sat, green: sat, cyan: sat, blue: sat, magenta: sat },
            }
          : prev
      );
      try {
        const res = await bridge.invoke<{ features: MonitorFeatures }>('monitor.setColorVibrance', { level });
        setFeatures(mergeIncomingFeatures(res.features));
      } catch (err) {
        if (err instanceof RpcError && err.code === 'CANCELLED') return;
        pushToast({ tone: 'error', title: '调整色彩鲜艳度失败', detail: String((err as Error).message) });
      }
    },
    [bridge, mergeIncomingFeatures, pushToast]
  );

  const resetSixAxis = useCallback(
    async (target: 'hue' | 'saturation' | 'both') => {
      const res = await bridge.invoke<{ features: MonitorFeatures }>('monitor.resetSixAxis', { target });
      setFeatures(mergeIncomingFeatures(res.features));
      pushToast({ tone: 'success', title: '六轴色彩已重置' });
    },
    [bridge, mergeIncomingFeatures, pushToast]
  );

  const resetCurrentMode = useCallback(async () => {
    const res = await bridge.invoke<{ features: MonitorFeatures }>('monitor.resetCurrentMode');
    setFeatures(mergeIncomingFeatures(res.features));
    pushToast({ tone: 'success', title: '当前模式参数已复位并重新同步' });
  }, [bridge, mergeIncomingFeatures, pushToast]);

  const factoryReset = useCallback(async () => {
    const res = await bridge.invoke<{ features: MonitorFeatures }>('monitor.factoryReset', { confirmed: true });
    setFeatures(mergeIncomingFeatures(res.features));
    pushToast({ tone: 'warn', title: '显示器已恢复出厂设置并完成回读' });
  }, [bridge, mergeIncomingFeatures, pushToast]);

  const applyProfile = useCallback(
    async (id: string) => {
      setApplyingProfileId(id);
      try {
        const res = await bridge.invoke<ApplyProfileResult>('profiles.apply', { id, showHud: false });
        setFeatures(mergeIncomingFeatures(res.features));
        setActiveProfileId(res.appliedId);
        const prof = profiles.find((p) => p.id === id);
        if (res.mismatches?.length) {
          pushToast({
            tone: 'warn',
            title: `已应用「${prof?.name ?? id}」（${res.mismatches.length} 项受硬件限制）`,
            detail: res.mismatches.map((m) => FEATURE_LABELS_ZH[m.key] ?? m.key).join('、'),
          });
        } else {
          pushToast({ tone: 'success', title: `已应用配置「${prof?.name ?? id}」`, detail: '全部寄存器写入并回读核验通过' });
        }
        return res;
      } catch (err) {
        pushToast({ tone: 'error', title: '应用配置失败', detail: String((err as Error).message) });
        return null;
      } finally {
        setApplyingProfileId(null);
      }
    },
    [bridge, mergeIncomingFeatures, profiles, pushToast]
  );

  const applySlot = useCallback(
    async (slot: Exclude<ProfileSlot, null>) => {
      const found = profiles.find((p) => p.slot === slot);
      if (!found) {
        pushToast({ tone: 'warn', title: `槽位 ${slot.toUpperCase()} 尚未绑定配置` });
        return;
      }
      await applyProfile(found.id);
    },
    [applyProfile, profiles, pushToast]
  );

  const saveProfile = useCallback(
    async (profile: DisplayProfile) => {
      const res = await bridge.invoke<{ profiles: DisplayProfile[]; saved: DisplayProfile }>('profiles.save', { profile });
      setProfiles(res.profiles);
      pushToast({ tone: 'success', title: `配置「${res.saved.name}」已保存` });
      return res.saved;
    },
    [bridge, pushToast]
  );

  const captureCurrentProfile = useCallback(
    async (params: {
      name: string;
      gameTag?: string;
      slot?: ProfileSlot;
      overwriteProfileId?: string;
      includeDisplayMode?: boolean;
      includeAspectAndVrr?: boolean;
    }) => {
      const res = await bridge.invoke<{ profiles: DisplayProfile[]; saved: DisplayProfile }>('profiles.captureCurrent', params);
      setProfiles(res.profiles);
      setActiveProfileId(res.saved.id);
      pushToast({ tone: 'success', title: `已抓取当前硬件状态为「${res.saved.name}」` });
      return res.saved;
    },
    [bridge, pushToast]
  );

  const resetBuiltInProfile = useCallback(
    async (id: string) => {
      const res = await bridge.invoke<{ profiles: DisplayProfile[]; restored: DisplayProfile }>('profiles.resetBuiltIn', { id });
      setProfiles(res.profiles);
      pushToast({ tone: 'success', title: `「${res.restored.name}」已恢复官方默认参数` });
      return res.restored;
    },
    [bridge, pushToast]
  );

  const deleteProfile = useCallback(
    async (id: string) => {
      const res = await bridge.invoke<{ profiles: DisplayProfile[] }>('profiles.delete', { id });
      setProfiles(res.profiles);
      if (activeProfileId === id) setActiveProfileId(null);
      pushToast({ tone: 'info', title: '已删除配置' });
    },
    [activeProfileId, bridge, pushToast]
  );

  const assignProfileSlot = useCallback(
    async (id: string, slot: ProfileSlot) => {
      const res = await bridge.invoke<{ profiles: DisplayProfile[] }>('profiles.assignSlot', { id, slot });
      setProfiles(res.profiles);
      pushToast({ tone: 'success', title: slot ? `已绑定至 ${slot.toUpperCase()}` : '已解除槽位绑定' });
    },
    [bridge, pushToast]
  );

  const startPreview = useCallback(
    async (settings: ProfileSnapshot, label: string, profileDraft?: DisplayProfile) => {
      const res = await bridge.invoke<{ previewActive: boolean; features: MonitorFeatures }>('profiles.previewStart', {
        settings,
        label,
        gameTag: profileDraft?.gameTag,
        slot: profileDraft?.slot,
      });
      setFeatures(mergeIncomingFeatures(res.features));
      setPreview({ active: true, label, profileDraft });
      pushToast({ tone: 'info', title: `实时预览：${label}`, detail: '点击顶部横幅可一键保留、保存或还原原设置' });
    },
    [bridge, mergeIncomingFeatures, pushToast]
  );

  const commitPreview = useCallback(async () => {
    try {
      const res = await bridge.invoke<{ previewActive: boolean; features: MonitorFeatures }>('profiles.previewCommit');
      setFeatures(mergeIncomingFeatures(res.features));
      setPreview({ active: false, label: '' });
      pushToast({ tone: 'success', title: '已保留当前预览画面' });
    } catch (err) {
      pushToast({ tone: 'error', title: '提交预览失败', detail: String((err as Error).message) });
    }
  }, [bridge, mergeIncomingFeatures, pushToast]);

  const discardPreview = useCallback(async () => {
    try {
      const res = await bridge.invoke<{ previewActive: boolean; features: MonitorFeatures }>('profiles.previewDiscard');
      setFeatures(mergeIncomingFeatures(res.features));
      setPreview({ active: false, label: '' });
      pushToast({ tone: 'info', title: '已退出预览状态' });
    } catch (err) {
      pushToast({ tone: 'error', title: '退出预览失败', detail: String((err as Error).message) });
    }
  }, [bridge, mergeIncomingFeatures, pushToast]);

  const revertPreview = useCallback(async () => {
    try {
      const res = await bridge.invoke<{ previewActive: boolean; features: MonitorFeatures }>('profiles.previewRevert');
      setFeatures(mergeIncomingFeatures(res.features));
      setPreview({ active: false, label: '' });
      pushToast({ tone: 'info', title: '已撤销预览并还原原始显示器设置' });
    } catch (err) {
      pushToast({
        tone: 'warn',
        title: '部分硬件项未能还原',
        detail: `${String((err as Error).message)}（可点击“保留当前”结束预览）`,
      });
    }
  }, [bridge, mergeIncomingFeatures, pushToast]);

  const exportProfileCode = useCallback(
    (id: string) => bridge.invoke<{ shareCode: string; json: string; filename: string }>('profiles.exportCode', { id }),
    [bridge]
  );

  const parseShareCode = useCallback(
    async (input: string) => {
      const res = await bridge.invoke<{ profile: DisplayProfile }>('profiles.parseShareCode', { input });
      return res.profile;
    },
    [bridge]
  );

  const saveAutoGameRule = useCallback(
    async (rule: AutoGameRule) => {
      const res = await bridge.invoke<{ rules: AutoGameRule[] }>('autogame.saveRule', { rule });
      setAutoGameRules(res.rules);
      pushToast({ tone: 'success', title: `已保存游戏规则：${rule.displayName}` });
    },
    [bridge, pushToast]
  );

  const deleteAutoGameRule = useCallback(
    async (id: string) => {
      const res = await bridge.invoke<{ rules: AutoGameRule[] }>('autogame.deleteRule', { id });
      setAutoGameRules(res.rules);
    },
    [bridge]
  );

  const setAutoGameEnabled = useCallback(
    async (enabled: boolean, defaultDesktopProfileId?: string | null) => {
      const res = await bridge.invoke<{ enabled: boolean; defaultDesktopProfileId: string | null }>(
        'autogame.setEnabled',
        { enabled, ...(defaultDesktopProfileId !== undefined ? { defaultDesktopProfileId } : {}) }
      );
      setPreferences((prev) =>
        prev
          ? {
              ...prev,
              autoGameModeEnabled: res.enabled,
              defaultDesktopProfileId: res.defaultDesktopProfileId,
            }
          : prev
      );
    },
    [bridge]
  );

  const updateHotkeys = useCallback(
    async (nextHotkeys: HotkeyBinding[]) => {
      const res = await bridge.invoke<{
        hotkeys: HotkeyBinding[];
        conflicts: Array<{ action: string; reason: string }>;
      }>('hotkeys.update', { hotkeys: nextHotkeys });
      setHotkeys(res.hotkeys);
      if (res.conflicts.length) {
        pushToast({ tone: 'warn', title: '部分快捷键存在系统冲突', detail: res.conflicts.map((c) => c.reason).join('；') });
      } else {
        pushToast({ tone: 'success', title: '全局快捷键已更新并生效' });
      }
      return res.conflicts;
    },
    [bridge, pushToast]
  );

  const updatePreferences = useCallback(
    async (patch: Partial<AppPreferences>) => {
      const res = await bridge.invoke<{ preferences: AppPreferences }>('preferences.update', patch);
      setPreferences(res.preferences);
    },
    [bridge]
  );

  const windowControl = useCallback(
    async (command: WindowCommand) => {
      if (command === 'toggle_topmost' && preferences) {
        setPreferences({ ...preferences, alwaysOnTop: !preferences.alwaysOnTop });
      }
      try {
        await bridge.invoke('window.control', { command });
      } catch (err) {
        pushToast({ tone: 'error', title: '窗口操作失败', detail: String((err as Error).message) });
      }
    },
    [bridge, preferences, pushToast]
  );

  const testHud = useCallback(
    async (title = 'GAMER 1 · CS2 战术高可见度', subtitle = 'Black eQualizer 70 · MPRT OFF · 400Hz') => {
      await bridge.invoke('hud.test', { title, subtitle });
      pushToast({ tone: 'info', title: `悬浮 HUD 预览：${title}`, detail: subtitle });
    },
    [bridge, pushToast]
  );

  const getAppLogs = useCallback(
    () => bridge.invoke<{ lines: string[]; logPath: string }>('diagnostics.getAppLogs'),
    [bridge]
  );

  const openLogFolder = useCallback(async () => {
    try {
      await bridge.invoke('diagnostics.openLogFolder');
    } catch (err) {
      pushToast({ tone: 'error', title: '打开日志目录失败', detail: String((err as Error).message) });
    }
  }, [bridge, pushToast]);

  const refreshLinkHealth = useCallback(async () => {
    try {
      const res = await bridge.invoke<{ health: LinkHealthSnapshot; qftPresets: QftPreset[]; modePresets: DisplayModePreset[] }>('display.getLinkHealth');
      setLinkHealth(res.health);
      if (res.qftPresets?.length) setQftPresets(res.qftPresets);
      if (res.modePresets?.length) setModePresets(res.modePresets);
      if (res.health?.monitor) setMonitor(res.health.monitor);
      return res.health;
    } catch {
      return null;
    }
  }, [bridge]);

  const setGpuVibrance = useCallback(
    async (level: number) => {
      const res = await bridge.invoke<{ level: number; health: LinkHealthSnapshot }>('display.setGpuVibrance', { level });
      if (res.health) setLinkHealth(res.health);
    },
    [bridge]
  );

  const setGpuLut = useCallback(
    async (config: GpuLutConfig, persistDesktop = true) => {
      const res = await bridge.invoke<{ health: LinkHealthSnapshot }>('display.setGpuLut', { config, persistDesktop });
      if (res.health) setLinkHealth(res.health);
    },
    [bridge]
  );

  const resetGpuLut = useCallback(
    async (persistDesktop = true) => {
      const res = await bridge.invoke<{ health: LinkHealthSnapshot }>('display.resetGpuLut', { persistDesktop });
      if (res.health) setLinkHealth(res.health);
      pushToast({ tone: 'success', title: 'GPU 1D LUT 已复位为直通曲线' });
    },
    [bridge, pushToast]
  );

  const setMhc2Srgb = useCallback(
    async (enabled: boolean, persistDesktop = true) => {
      const res = await bridge.invoke<{ health: LinkHealthSnapshot }>('display.setMhc2Srgb', { enabled, persistDesktop });
      if (res.health) setLinkHealth(res.health);
      pushToast({
        tone: 'success',
        title: enabled ? '已开启桌面真 sRGB（Windows MHC2）' : '已切回显示器原生色域直通',
        detail: enabled ? '显示器保持 Native 模式，不锁亮度与 OD；进游戏自动直通。' : undefined,
      });
    },
    [bridge, pushToast]
  );

  const applyDisplayMode = useCallback(
    async (params: { presetId?: string; width?: number; height?: number; refreshHz?: number; gpuStretched?: boolean }) => {
      const res = await bridge.invoke<{ message: string; health: LinkHealthSnapshot }>('display.applyMode', params);
      if (res.health) {
        setLinkHealth(res.health);
        setMonitor(res.health.monitor);
      }
      pushToast({ tone: 'success', title: res.message || '显示模式已切换' });
    },
    [bridge, pushToast]
  );

  const restoreNativeDisplayMode = useCallback(async () => {
    const res = await bridge.invoke<{ message: string; health: LinkHealthSnapshot }>('display.restoreNativeMode');
    if (res.health) {
      setLinkHealth(res.health);
      setMonitor(res.health.monitor);
    }
    pushToast({ tone: 'success', title: res.message || '已恢复原生 1920×1080 @ 400 Hz' });
  }, [bridge, pushToast]);

  const startQftTrial = useCallback(
    async (presetId: string, rollbackSeconds = 15) => {
      const res = await bridge.invoke<{ message: string; health: LinkHealthSnapshot }>('display.qftStartTrial', { presetId, rollbackSeconds });
      if (res.health) {
        setLinkHealth(res.health);
        setMonitor(res.health.monitor);
      }
      pushToast({ tone: 'info', title: '已进入 QFT 时序试用', detail: res.message });
    },
    [bridge, pushToast]
  );

  const confirmQftTrial = useCallback(
    async (saveToDriver = false) => {
      const res = await bridge.invoke<{ message: string; health: LinkHealthSnapshot }>('display.qftConfirmTrial', { saveToDriver });
      if (res.health) setLinkHealth(res.health);
      pushToast({ tone: 'success', title: '已确认保留时序', detail: res.message });
    },
    [bridge, pushToast]
  );

  const revertQftTrial = useCallback(async () => {
    const res = await bridge.invoke<{ message: string; health: LinkHealthSnapshot }>('display.qftRevertTrial');
    if (res.health) {
      setLinkHealth(res.health);
      setMonitor(res.health.monitor);
    }
    pushToast({ tone: 'info', title: '已回滚至原生 400 Hz', detail: res.message });
  }, [bridge, pushToast]);

  const setCircadian = useCallback(
    async (config: CircadianConfig) => {
      const res = await bridge.invoke<{ preferences: AppPreferences; health: LinkHealthSnapshot }>('display.setCircadian', { config });
      if (res.preferences) setPreferences(res.preferences);
      if (res.health) setLinkHealth(res.health);
    },
    [bridge]
  );

  const triggerSelfHeal = useCallback(async () => {
    const res = await bridge.invoke<{ health: LinkHealthSnapshot }>('display.triggerSelfHeal', { reason: 'manual' });
    if (res.health) setLinkHealth(res.health);
    pushToast({ tone: 'success', title: 'RAM 参数自愈核验完成' });
  }, [bridge, pushToast]);

  const resetBlackLevel = useCallback(async () => {
    const res = await bridge.invoke<{ features: MonitorFeatures }>('features.resetBlackLevel');
    setFeatures(mergeIncomingFeatures(res.features));
    pushToast({ tone: 'success', title: '暗部 RGB 黑电平已重置为 50 / 50 / 50' });
  }, [bridge, mergeIncomingFeatures, pushToast]);

  const value: MonitorContextValue = {
    loading,
    isMock: bridge.isMock,
    activeTab,
    setActiveTab,
    consoleOpen,
    setConsoleOpen,
    importModalOpen,
    setImportModalOpen,
    captureModalOpen,
    setCaptureModalOpen,
    isMaximized,
    monitor,
    features,
    telemetry,
    profiles,
    activeProfileId,
    autoGameRules,
    currentMatchedProcess,
    hotkeys,
    preferences,
    logs,
    flashedKeys,
    busyKeys,
    applyingProfileId,
    preview,
    toasts,
    linkHealth,
    qftPresets,
    modePresets,
    pushToast,
    dismissToast,
    syncAll,
    refreshLinkHealth,
    setGpuVibrance,
    setGpuLut,
    resetGpuLut,
    setMhc2Srgb,
    applyDisplayMode,
    restoreNativeDisplayMode,
    startQftTrial,
    confirmQftTrial,
    revertQftTrial,
    setCircadian,
    triggerSelfHeal,
    resetBlackLevel,
    readCapabilities,
    setFeature,
    setColorVibrance,
    resetSixAxis,
    resetCurrentMode,
    factoryReset,
    applyProfile,
    applySlot,
    saveProfile,
    captureCurrentProfile,
    resetBuiltInProfile,
    deleteProfile,
    assignProfileSlot,
    startPreview,
    commitPreview,
    discardPreview,
    revertPreview,
    exportProfileCode,
    parseShareCode,
    saveAutoGameRule,
    deleteAutoGameRule,
    setAutoGameEnabled,
    updateHotkeys,
    updatePreferences,
    windowControl,
    testHud,
    getAppLogs,
    openLogFolder,
    simulateExternalOsd: bridge.simulateExternalOsdChange,
  };

  return <MonitorContext.Provider value={value}>{children}</MonitorContext.Provider>;
};

export function useMonitor() {
  const ctx = useContext(MonitorContext);
  if (!ctx) throw new Error('useMonitor must be used within MonitorProvider');
  return ctx;
}
