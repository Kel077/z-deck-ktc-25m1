import { useEffect, useState } from 'react';
import { Activity, AlertTriangle, CheckCircle2, Cpu, Monitor, RefreshCw, RotateCcw, ShieldCheck, Sparkles, SunMoon, Zap } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import type { CircadianConfig } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { SliderRow } from '../components/controls/SliderRow';
import { SwitchRow } from '../components/controls/SwitchRow';
import { HardwareUnavailable, PageHeading, usePanelAction } from '../components/widgets/PanelUI';

const DESKTOP_HZ_OPTIONS = [
  { value: 0, label: '保持原生 400 Hz（不切换）' },
  { value: 360, label: '360 Hz' },
  { value: 240, label: '240 Hz（桌面节能推荐）' },
  { value: 120, label: '120 Hz（低功耗）' },
];

export function DisplayProPage() {
  const {
    monitor,
    preferences,
    linkHealth,
    qftPresets,
    modePresets,
    refreshLinkHealth,
    applyDisplayMode,
    restoreNativeDisplayMode,
    startQftTrial,
    confirmQftTrial,
    revertQftTrial,
    setCircadian,
    triggerSelfHeal,
    updatePreferences,
  } = useMonitor();
  const { busy, run } = usePanelAction();
  const [nowMs, setNowMs] = useState(() => Date.now());

  useEffect(() => {
    void refreshLinkHealth();
  }, [refreshLinkHealth]);

  const activeTrialId = linkHealth?.nvidia.activeTrialPresetId ?? null;
  const trialExpiresAt = linkHealth?.nvidia.trialExpiresAtUtc ? Date.parse(linkHealth.nvidia.trialExpiresAtUtc) : null;
  useEffect(() => {
    if (!activeTrialId || !trialExpiresAt) return;
    const t = window.setInterval(() => setNowMs(Date.now()), 250);
    return () => window.clearInterval(t);
  }, [activeTrialId, trialExpiresAt]);

  if (!monitor || !preferences) return <HardwareUnavailable />;

  const mon = linkHealth?.monitor ?? monitor;
  const timing = linkHealth?.timingReport ?? null;
  const nv = linkHealth?.nvidia ?? null;
  const heal = linkHealth?.selfHeal ?? null;
  const circ = linkHealth?.circadian ?? null;
  const circCfg: CircadianConfig = preferences.circadian ?? {
    enabled: false,
    dayStartHour: 8,
    nightStartHour: 20,
    transitionMinutes: 60,
    dayBrightness: 76,
    nightBrightness: 42,
    nightWarmth: 40,
    pauseInGame: true,
  };
  const secondsLeft = trialExpiresAt ? Math.max(0, Math.ceil((trialExpiresAt - nowMs) / 1000)) : 0;
  const experimentalUnlocked = Boolean(preferences.experimentalTimingUnlocked);
  const pclkMhz = mon.pixelClockHz ? (mon.pixelClockHz / 1_000_000).toFixed(1) : '—';
  const bpc = mon.bitsPerChannel || 8;
  const hasWarnOrError = Boolean(linkHealth?.alerts.some(a => a.severity !== 'ok'));

  const updateCirc = (patch: Partial<CircadianConfig>) =>
    void run('更新昼夜护眼', () => setCircadian({ ...circCfg, ...patch }));

  return <div className="zd-page">
    <PageHeading title="显卡与时序" english="RTX 5090 & DP Timing · 链路监控、QFT 消隐与无黑屏 4:3">
      <button type="button" className="zd-btn zd-small" disabled={busy}
        onClick={() => void run('刷新链路状态', async () => { await refreshLinkHealth(); })}>
        <RefreshCw className={busy ? 'zd-spin' : undefined} />刷新检测
      </button>
    </PageHeading>

    {activeTrialId && <div className="zd-trial-banner" role="alert">
      <div className="min-w-0">
        <strong>正在试用时序「{qftPresets.find(p => p.id === activeTrialId)?.name ?? activeTrialId}」</strong>
        <p className="zd-note" style={{ marginTop: 2 }}>
          若画面正常请点击确认；否则 <b>{secondsLeft} 秒</b> 后自动回滚并强制恢复原生 400 Hz。
        </p>
      </div>
      <div className="zd-actions shrink-0">
        <button type="button" className="zd-btn zd-primary zd-small" disabled={busy}
          onClick={() => void run('确认保留时序', () => confirmQftTrial(false))}>确认保留（本次会话）</button>
        <button type="button" className="zd-btn zd-small" disabled={busy}
          onClick={() => void run('保存到驱动', () => confirmQftTrial(true))}>保存到 NVIDIA 驱动</button>
        <button type="button" className="zd-btn zd-small zd-destructive" disabled={busy}
          onClick={() => void run('回滚时序', () => revertQftTrial())}>立即回滚</button>
      </div>
    </div>}

    <div className="zd-columns">
      <div className="zd-stack">
        <Card title="DisplayPort 链路健康监控" caption="QueryDisplayConfig + NVAPI + GetTimingReport"
          right={<span className={'zd-tag ' + (hasWarnOrError ? 'orange' : 'green')}>
            {hasWarnOrError ? <AlertTriangle size={12} /> : <CheckCircle2 size={12} />}
            {hasWarnOrError ? '需关注' : '健康'}
          </span>}>
          <div className="zd-pad zd-form" style={{ gap: 10 }}>
            <div className="zd-metric-grid">
              <div className="zd-metric-cell">
                <span>真实刷新率</span>
                <strong className="tnum">{mon.refreshRateHz ? `${mon.refreshRateHz.toFixed(2)} Hz` : '—'}</strong>
              </div>
              <div className="zd-metric-cell">
                <span>像素时钟 / 带宽</span>
                <strong className="tnum">{pclkMhz} MHz · {linkHealth ? `${linkHealth.bandwidthGbps.toFixed(1)} Gbps` : '—'}</strong>
              </div>
              <div className="zd-metric-cell">
                <span>总时序 / VBlank</span>
                <strong className="tnum">{mon.hTotal ? `${mon.hTotal}×${mon.vTotal}` : '—'} · {mon.vBlankUs ? `${mon.vBlankUs.toFixed(0)} µs` : '—'}</strong>
              </div>
              <div className="zd-metric-cell">
                <span>位深 / 缩放</span>
                <strong className="tnum">{bpc} bpc {mon.colorEncoding ?? 'RGB'} · {mon.scalingMode ?? 'Identity'}</strong>
              </div>
            </div>

            {linkHealth?.alerts.map(alert => (
              <div key={alert.code} className={'zd-health-row ' + alert.severity}>
                <div className="zd-between" style={{ gap: 8 }}>
                  <strong>{alert.title}</strong>
                  <span className="zd-note" style={{ fontSize: 11 }}>{alert.code}</span>
                </div>
                <p>{alert.detail}</p>
              </div>
            ))}

            <dl className="zd-link-kv">
              <div>
                <dt>GPU 源 → 显示器目标</dt>
                <dd className="tnum">{mon.width}×{mon.height} → {mon.targetWidth || mon.width}×{mon.targetHeight || mon.height}</dd>
              </div>
              <div>
                <dt>显示器时序报告 (DDC)</dt>
                <dd className="tnum">{timing
                  ? `${timing.horizontalKhz.toFixed(1)} kHz / ${timing.verticalHz.toFixed(2)} Hz · 0x${timing.statusByte.toString(16).toUpperCase().padStart(2, '0')} (${timing.stable ? '锁定' : '未稳'})`
                  : '等待读取'}</dd>
              </div>
              <div>
                <dt>NVIDIA Adaptive-Sync</dt>
                <dd>{nv?.adaptiveSync.available
                  ? (nv.adaptiveSync.disabledInDriver ? '驱动侧已禁用' : '驱动侧就绪')
                  : (nv?.available ? '不可用' : '未检测到 NVAPI')}</dd>
              </div>
              <div>
                <dt>Windows HDR / ACM</dt>
                <dd>{mon.windowsHdrEnabled ? 'HDR 已开启' : (mon.wcgActive ? 'WCG/ACM 已开启' : 'SDR 直通')} · 白电平 {mon.sdrWhiteLevelNits ? `${mon.sdrWhiteLevelNits} nit` : '80 nit'}</dd>
              </div>
            </dl>
            <p className="zd-note" style={{ fontSize: 11 }}>
              注：显示器自报场频 <code className="zd-vcp">0xAE</code> 在 400 Hz 下读作 395.02 Hz 仅是主控行频量化误差（444.4 kHz ÷ 1125），真实刷新率以上方 DisplayConfig 为准。
            </p>
          </div>
        </Card>

        <Card title="CS2 4:3 无黑屏助手 & 刷新率切换" caption="GPU 缩放 · 零 DP 重握手"
          right={<span className="zd-tag blue"><Monitor size={12} />FACEIT 安全</span>}>
          <div className="zd-pad zd-form" style={{ gap: 10 }}>
            <p className="zd-note">
              实测通过 GPU 拉伸（<code className="zd-vcp">DMDFO_STRETCH</code>）切换 1280×960@400 Hz 时显示器仍接收 1920×1080 原生信号，<b>零重握手、零黑屏、不丢失显示器 RAM 参数</b>，且动态生效不污染注册表。
            </p>
            <div className="zd-preset-grid">
              {modePresets.map(preset => {
                const active = mon.width === preset.width && mon.height === preset.height && Math.abs(mon.refreshRateHz - preset.refreshHz) < 3;
                return <button key={preset.id} type="button" disabled={busy}
                  className={'zd-preset-btn' + (active ? ' active' : '')}
                  onClick={() => void run('切换显示模式', () => applyDisplayMode({ presetId: preset.id }))}>
                  <div className="zd-between">
                    <strong>{preset.label}</strong>
                    {preset.gpuStretched && <span className="zd-tag blue" style={{ fontSize: 10 }}>GPU拉伸</span>}
                  </div>
                  <span>{preset.description}</span>
                </button>;
              })}
            </div>
            <div className="zd-between" style={{ gap: 10, paddingTop: 4 }}>
              <label className="zd-field" style={{ flex: 1 }}>
                离开游戏返回桌面时的刷新率策略
                <select className="zd-input zd-select" disabled={busy} value={preferences.desktopRefreshHz ?? 0}
                  onChange={e => void run('更新桌面刷新率策略', () => updatePreferences({ desktopRefreshHz: Number(e.target.value) }))}>
                  {DESKTOP_HZ_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
                </select>
              </label>
              <button type="button" className="zd-btn" style={{ alignSelf: 'flex-end' }} disabled={busy}
                onClick={() => void run('恢复原生 400 Hz', () => restoreNativeDisplayMode())}>
                <RotateCcw />恢复原生 400 Hz
              </button>
            </div>
          </div>
        </Card>
      </div>

      <div className="zd-stack">
        <Card title="QFT 大垂直消隐时序管理器" caption="Quick Frame Transport · 降频闪串扰"
          right={<span className="zd-tag subtle"><Zap size={12} />NVAPI</span>}>
          <div className="zd-pad zd-form" style={{ gap: 10 }}>
            <p className="zd-note">
              25M1 主控按输入行频直接驱动面板。保持 935 MHz / 444.4 kHz（400 Hz 扫描速度）并拉长 <code className="zd-vcp">VTotal</code>，可将 240 Hz 的 VBlank 从 233 µs 拉长 <b>7.6 倍至 1762 µs</b>，配合实体 OSD 的 DAC 80–100 可显著扩展暗场恢复窗（可用 <code className="zd-vcp">testufo.com/crosstalk</code> 目测对比）。
            </p>
            {!nv?.available && <div className="zd-notice">未检测到 NVIDIA NVAPI 驱动，QFT 时序试用仅支持 NVIDIA 显卡。</div>}
            <div className="zd-qft-list">
              {qftPresets.filter(p => !p.experimental).map(p => (
                <div key={p.id} className={'zd-qft-card' + (activeTrialId === p.id ? ' active' : '')}>
                  <div className="min-w-0" style={{ flex: 1 }}>
                    <div className="zd-actions" style={{ gap: 6, flexWrap: 'nowrap' }}>
                      <strong className="truncate">{p.name}</strong>
                      <span className="zd-tag blue tnum shrink-0">{p.vBlankGain > 1 ? `${p.vBlankGain}× VBlank` : '原生'}</span>
                    </div>
                    <div className="zd-mono" style={{ fontSize: 11, color: 'var(--text-3)', marginTop: 2 }}>
                      VT {p.vTotal} · VBlank {p.nativeVBlankUs}→{p.qftVBlankUs} µs · 935 MHz
                    </div>
                  </div>
                  <button type="button" className="zd-btn zd-small shrink-0" disabled={busy || !nv?.available}
                    onClick={() => void run('启动 QFT 试用', () => startQftTrial(p.id, 15))}>
                    {p.id === 'native-400' ? '恢复原生' : '试用 15s'}
                  </button>
                </div>
              ))}
            </div>

            <div className="zd-divider" />
            <SwitchRow label="解锁高阶实验时序（400 Hz 超规范大消隐）" subLabel=">940 MHz 像素时钟 · 行扫描超频"
              checked={experimentalUnlocked} disabled={busy}
              hint="默认锁定。仅推荐搭配优质 DP 1.4 线材目测 TestUFO 使用，若出现闪点请立刻回滚。"
              onChange={v => void run('更新实验开关', () => updatePreferences({ experimentalTimingUnlocked: v }))} />

            {experimentalUnlocked && <div className="zd-qft-list">
              {qftPresets.filter(p => p.experimental).map(p => (
                <div key={p.id} className={'zd-qft-card exp' + (activeTrialId === p.id ? ' active' : '')}>
                  <div className="min-w-0" style={{ flex: 1 }}>
                    <div className="zd-actions" style={{ gap: 6, flexWrap: 'nowrap' }}>
                      <strong className="truncate">{p.name}</strong>
                      <span className="zd-tag orange tnum shrink-0">{p.vBlankGain}× VBlank</span>
                    </div>
                    <div className="zd-note" style={{ fontSize: 11, marginTop: 2 }}>{p.warning ?? p.subtitle}</div>
                    <div className="zd-mono" style={{ fontSize: 10.5, color: 'var(--text-3)', marginTop: 2 }}>
                      {(p.pixelClock10kHz / 100).toFixed(1)} MHz · VT {p.vTotal} · {p.nativeVBlankUs}→{p.qftVBlankUs} µs
                    </div>
                  </div>
                  <button type="button" className="zd-btn zd-small shrink-0" disabled={busy || !nv?.available}
                    onClick={() => void run('试用 400Hz 实验消隐', () => startQftTrial(p.id, 15))}>
                    试用 15s
                  </button>
                </div>
              ))}
            </div>}
          </div>
        </Card>

        <Card title="RAM 防丢失自愈 & 昼夜平滑护眼" caption="Self-Heal & Circadian Rhythm"
          right={<span className="zd-tag subtle"><ShieldCheck size={12} />0 NVRAM 磨损</span>}>
          <SwitchRow label="时序/唤醒/重连自动补刷当前配置" subLabel="25M1 DDC 写入仅存 RAM，重握手会重载出厂值"
            tone="green" checked={preferences.selfHealEnabled ?? true} disabled={busy}
            onChange={v => void run('更新自愈开关', () => updatePreferences({ selfHealEnabled: v }))} />
          <SwitchRow label="启动时自动校验并修复 RAM 漂移" subLabel="仅补写与目标配置不一致的寄存器"
            tone="green" checked={preferences.autoApplyOnStartup ?? true} disabled={busy}
            onChange={v => void run('更新启动自愈', () => updatePreferences({ autoApplyOnStartup: v }))} />
          <div className="zd-row zd-between" style={{ gap: 10 }}>
            <span className="zd-note" style={{ fontSize: 11.5 }}>
              {heal?.lastHealAt
                ? `最近自愈：${heal.lastHealProfileName}（${heal.lastHealReason}，累计 ${heal.totalHealCount} 次）`
                : '尚无自愈补刷记录（切换刷新率或重握手后自动触发）'}
            </span>
            <button type="button" className="zd-btn zd-small shrink-0" disabled={busy}
              onClick={() => void run('立即执行自愈', () => triggerSelfHeal())}><Sparkles />立即自愈</button>
          </div>

          <div className="zd-divider" />
          <SwitchRow label="平滑昼夜节律护眼" subLabel="按时间自动渐变亮度 (0x10) 与 GPU 16-bit 暖色温"
            tone="green" checked={circCfg.enabled} disabled={busy}
            hint={circ?.enabled
              ? `当前阶段：${circ.phaseLabel}${circ.pausedForGame ? '（游戏中已自动暂停）' : ` · 目标亮度 ${circ.targetBrightness} / 暖色 ${circ.targetWarmth}%`}`
              : '因 25M1 DDC 写入只在 RAM，平滑调光零 NVRAM 磨损；进入游戏自动暂停。'}
            onChange={enabled => updateCirc({ enabled })} />
          {circCfg.enabled && <>
            <div className="zd-row zd-grid-2">
              <label className="zd-field">日出开始（时）
                <input type="number" className="zd-input tnum" min={0} max={23} value={circCfg.dayStartHour}
                  onChange={e => updateCirc({ dayStartHour: Math.max(0, Math.min(23, Number(e.target.value) || 0)) })} />
              </label>
              <label className="zd-field">日落开始（时）
                <input type="number" className="zd-input tnum" min={0} max={23} value={circCfg.nightStartHour}
                  onChange={e => updateCirc({ nightStartHour: Math.max(0, Math.min(23, Number(e.target.value) || 0)) })} />
              </label>
            </div>
            <SliderRow label="日间目标亮度" subLabel="Day Brightness" value={circCfg.dayBrightness} min={10} max={100}
              onChange={dayBrightness => updateCirc({ dayBrightness })} />
            <SliderRow label="夜间目标亮度" subLabel="Night Brightness" value={circCfg.nightBrightness} min={5} max={100}
              onChange={nightBrightness => updateCirc({ nightBrightness })} />
            <SliderRow label="夜间平滑暖色温" subLabel="GPU 16-bit LUT" value={circCfg.nightWarmth} min={0} max={100} unit="%"
              onChange={nightWarmth => updateCirc({ nightWarmth })} />
            <SwitchRow label="游戏时自动暂停护眼暖色与调光" subLabel="进游戏瞬间恢复精准竞技画面"
              tone="green" checked={circCfg.pauseInGame} disabled={busy}
              onChange={pauseInGame => updateCirc({ pauseInGame })} />
          </>}
        </Card>
      </div>
    </div>
  </div>;
}
