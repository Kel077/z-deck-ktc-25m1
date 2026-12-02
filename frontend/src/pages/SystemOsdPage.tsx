import { useState } from 'react';
import { AlertTriangle, FileText, FolderOpen, RefreshCw, RotateCcw, Save } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import {
  ASPECT_RATIO_OPTIONS, DEFAULT_DISPLAY_MODE_LABELS, INPUT_SOURCE_OPTIONS, OSD_STYLE_OPTIONS,
  type AppPreferences, type MonitorIdentity,
} from '../types/ipc';
import { Card } from '../components/controls/Card';
import { SegmentedRow } from '../components/controls/SegmentedRow';
import { SliderRow } from '../components/controls/SliderRow';
import { SwitchRow } from '../components/controls/SwitchRow';
import { useHardwareBindings } from '../components/widgets/HardwareControls';
import { HardwareUnavailable, LockBadge, PageHeading, usePanelAction } from '../components/widgets/PanelUI';
import { RawVcpTools } from '../components/widgets/RawVcpTools';
import { ResetMonitorDialog } from '../components/widgets/ResetMonitorDialog';

const styles = [...OSD_STYLE_OPTIONS, { value: 4, label: '#4' }, { value: 5, label: '#5' }];
const preferenceSwitches = [
  ['launchAtStartup', '开机自动启动', undefined],
  ['startMinimizedToTray', '启动时静默进入托盘', undefined],
  ['closeToTray', '关闭窗口时最小化到托盘', '最小化按钮保留在任务栏，关闭按钮隐藏至托盘'],
  ['osdSyncEnabled', 'OSD 双向同步', '实体 OSD 改动实时回写到面板'],
  ['syncPhysicalSlots', '物理控制器 1/2/3 键联动 GAMER 槽位', '游戏内按实体键自动补刷对应槽位（含 400Hz 防黑屏护盾）'],
] as const satisfies ReadonlyArray<readonly [keyof AppPreferences, string, string | undefined]>;

function formatRefreshRate(hz: number): string {
  if (!hz || hz <= 0) return '—';
  const rounded = Math.round(hz);
  return Math.abs(hz - rounded) > 0.05 ? `${rounded} Hz (${hz.toFixed(2)} Hz)` : `${rounded} Hz`;
}

function ModeLabels() {
  const { preferences, updatePreferences } = useMonitor();
  const { busy, run } = usePanelAction();
  const [edits, setEdits] = useState<Record<string, string>>({});
  const saved = { ...DEFAULT_DISPLAY_MODE_LABELS, ...preferences?.displayModeLabels };
  const labels = { ...saved, ...edits };
  return <Card title="硬件模式标签" caption="Mode Labels" right={<code className="zd-vcp">0xDC</code>}>
    <form className="zd-pad zd-form" onSubmit={e => {
      e.preventDefault();
      const next = Object.fromEntries(Object.entries(labels).map(([i, name]) => [i, name.trim() || DEFAULT_DISPLAY_MODE_LABELS[i]]));
      void run('保存模式标签', async () => { await updatePreferences({ displayModeLabels: next }); setEdits({}); });
    }}>
      <div className="zd-mode-grid">{Object.keys(DEFAULT_DISPLAY_MODE_LABELS).map(id => <label key={id} className="zd-mode-name">
        <code className="zd-vcp">#{id}</code><input aria-label={'硬件模式 #' + id + ' 显示名'} className="zd-input" disabled={busy}
          value={labels[id]} placeholder={DEFAULT_DISPLAY_MODE_LABELS[id]} onChange={e => setEdits({ ...edits, [id]: e.target.value })} />
      </label>)}</div>
      <div className="zd-actions"><button className="zd-btn" disabled={busy || !Object.keys(edits).length}><Save />保存标签</button></div>
    </form>
  </Card>;
}

function MonitorInfo({ monitor }: { monitor: MonitorIdentity }) {
  const { readCapabilities } = useMonitor();
  const { busy, run } = usePanelAction();
  const offline = !monitor.connected || !monitor.ddcAvailable;
  return <Card title="硬件信息" caption="Monitor Identity">
    <div className="zd-pad zd-form">
      <dl className="zd-data"><dt>型号 / 厂商</dt><dd>{monitor.modelName} · {monitor.manufacturer}</dd>
        <dt>设备路径</dt><dd className="zd-mono select-text" style={{ fontSize: 11 }}>{monitor.devicePath}</dd>
        <dt>EDID / PnP ID</dt><dd className="zd-mono select-text" style={{ fontSize: 11 }}>{monitor.id}</dd>
        <dt>分辨率 / 刷新率</dt><dd>{monitor.width} × {monitor.height} · {formatRefreshRate(monitor.refreshRateHz)}</dd>
        <dt>累计通电 · 0xC0</dt><dd>{monitor.usageHours === null ? '未读出' : monitor.usageHours + ' h'}</dd></dl>
      <details className="zd-details"><summary>MCCS Capabilities（按需读取并本地缓存）</summary>
        <div className="zd-form" style={{ marginTop: 8 }}>
          <textarea className="zd-input zd-mono" style={{ fontSize: 11 }} rows={3} readOnly aria-label="MCCS Capabilities 原始串"
            value={monitor.capabilitiesRaw || '默认跳过启动读取以避免 400Hz AUX 分段干扰；点击下方按钮可按需读取并本地缓存。'} />
          <div className="zd-actions">
            <button type="button" className="zd-btn zd-small" disabled={busy || offline}
              onClick={() => void run('读取 Capabilities', readCapabilities)}>
              <RefreshCw className={busy ? 'zd-spin' : undefined} />{monitor.capabilitiesRaw ? '重新读取 Capabilities' : '按需读取 Capabilities'}
            </button>
          </div>
        </div>
      </details>
    </div>
  </Card>;
}

function AppLogsViewer() {
  const { getAppLogs, openLogFolder } = useMonitor();
  const [logText, setLogText] = useState<string | null>(null);
  const [logPath, setLogPath] = useState<string>('');
  const { busy, run } = usePanelAction();

  return <div className="zd-pad zd-form">
    <div className="zd-between">
      <strong style={{ fontSize: 12.5, fontWeight: 650 }}>运行诊断日志</strong>
      <div className="zd-actions" style={{ gap: 6 }}>
        <button type="button" className="zd-btn zd-small" disabled={busy}
          onClick={() => void run('加载运行日志', async () => {
            const res = await getAppLogs();
            setLogPath(res.logPath);
            setLogText(res.lines.length ? res.lines.join('\n') : '暂无日志记录。');
          })}><FileText />{logText ? '刷新日志' : '查看最近日志'}</button>
        <button type="button" className="zd-btn zd-small" onClick={() => void openLogFolder()}><FolderOpen />打开目录</button>
      </div>
    </div>
    {logPath && <div className="zd-note zd-mono break-all" style={{ fontSize: 10.5 }}>{logPath}</div>}
    {logText !== null && <pre className="zd-log-box">{logText}</pre>}
  </div>;
}

function PortGlyph({ dp }: { dp: boolean }) {
  return <svg aria-hidden="true" viewBox="0 0 40 22" width="34" height="19" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinejoin="round">
    {dp ? <><path d="M4 4h25l6 6v8H4z" /><path d="M9 9h16m-16 4h20" /></> :
      <><path d="M3 5h34v8l-5 5H8l-5-5z" /><path d="M8 9h24m-22 3h20" /></>}
  </svg>;
}

function InputPorts() {
  const { features, monitor, setFeature } = useMonitor();
  const hw = useHardwareBindings();
  const [pending, setPending] = useState<number | null>(null);
  const input = hw.feedback('inputSource');
  const current = INPUT_SOURCE_OPTIONS.find(p => p.value === features?.inputSource);
  const next = INPUT_SOURCE_OPTIONS.find(p => p.value === pending);
  return <Card title="信号源切换" caption="Input Source" right={<code className="zd-vcp">0x60</code>}>
    <div className={'zd-pad zd-form' + (input.flashed ? ' zd-flash' : '')}>
      <div className="zd-between"><span className="zd-note">当前连接 · <strong>{current?.label ?? monitor?.connectorType ?? '未知接口'}</strong></span>
        <LockBadge lockInfo={input.lockInfo} /></div>
      {!current && <p className="zd-note" style={{ fontSize: 11.5 }}>25M1 固件不通过 <code className="zd-vcp">0x60</code> 回报当前端口编号（已由系统识别为 {monitor?.connectorType ?? 'DisplayPort'}），下方仍可直接点击切换。</p>}
      <div className="zd-key-grid zd-ports" role="group" aria-label="输入信号源">
        {INPUT_SOURCE_OPTIONS.map(port => <button type="button" className={'zd-key' + (port === current ? ' selected' : '')} key={port.value}
          aria-pressed={port === current} disabled={input.disabled || port === current} onClick={() => setPending(port.value)}>
          <span className="zd-key-glyph"><PortGlyph dp={port.value < 17} /></span>
          <b>{port.label}</b><code className="zd-vcp">{port.vcp}</code>
        </button>)}
      </div>
      {next && <div className="zd-notice" role="group" aria-label="确认信号源切换">
        切至 {next.label} 可能中断当前画面和 DDC/CI 连接。
        <div className="zd-actions" style={{ marginTop: 6 }}><button type="button" className="zd-btn zd-small zd-destructive" disabled={input.disabled}
          onClick={() => { setFeature('inputSource', next.value); setPending(null); }}>确认切换至 {next.label}</button>
          <button type="button" className="zd-btn zd-small" onClick={() => setPending(null)}>取消</button></div>
      </div>}
    </div>
  </Card>;
}

export function SystemOsdPage() {
  const { features: f, monitor, preferences, updatePreferences } = useMonitor();
  const hw = useHardwareBindings();
  const { run, busy } = usePanelAction();
  const [reset, setReset] = useState<'mode' | 'factory' | null>(null);
  if (!f || !monitor || !preferences) return <HardwareUnavailable />;
  const offline = !monitor.connected || !monitor.ddcAvailable;
  return <div className="zd-page">
    <PageHeading title="输入与系统" english="Input & System · 信号源、实体 OSD 与应用偏好">
      <span className="zd-tag subtle">{monitor.connectorType}</span>{monitor.modelName}
    </PageHeading>
    <div className="zd-columns">
      <div className="zd-stack">
        <InputPorts />
        <Card title="画面比例与音频" caption="Display & Audio">
          <SegmentedRow {...hw.select('aspectRatio')} label="画面比例" subLabel="Aspect Ratio" options={ASPECT_RATIO_OPTIONS} value={f.aspectRatio} />
          <SliderRow {...hw.slider('volume')} label="输出音量" subLabel="Volume" value={f.volume} />
          <SwitchRow {...hw.toggle('mute')} label="静音" subLabel="Mute" checked={f.mute} />
          <SwitchRow {...hw.toggle('indicatorLight')} label="电源指示灯" subLabel="Power LED" checked={f.indicatorLight} />
        </Card>
        <Card title="实体菜单配置" caption="Hardware OSD">
          <SliderRow {...hw.slider('osdHPos')} label="水平位置" subLabel="H-Position" value={f.osdHPos} />
          <SliderRow {...hw.slider('osdVPos')} label="垂直位置" subLabel="V-Position" value={f.osdVPos} />
          <SliderRow {...hw.slider('osdTimeout')} label="显示时间" subLabel="Timeout" value={f.osdTimeout} min={5} max={60} step={5} unit="s" />
          <SliderRow {...hw.slider('osdTransparency')} label="透明度" subLabel="Transparency" value={f.osdTransparency} max={5} secondaryValue={f.osdTransparency * 20 + '%'} />
          <SegmentedRow {...hw.select('osdStyle')} label="OSD 主题风格" subLabel="Theme" options={styles} value={f.osdStyle} />
        </Card>
        <ModeLabels />
      </div>
      <div className="zd-stack">
        <Card title="桌面应用偏好" caption="Windows Preferences">
          {preferenceSwitches.map(([key, label, sub]) => <SwitchRow key={key} label={label} subLabel={sub} tone="green" checked={preferences[key]} disabled={busy}
            onChange={enabled => void run('更新偏好', () => updatePreferences({ [key]: enabled }))} />)}
        </Card>
        <MonitorInfo monitor={monitor} />
        <Card title="服务与诊断" caption="危险操作与排障" tone="warn" right={<AlertTriangle size={14} className="zd-warn" />}>
          <div className="zd-pad zd-actions">
            <button type="button" className="zd-btn" disabled={offline} onClick={() => setReset('mode')}><RotateCcw />复位当前模式 · 0x0A</button>
            <button type="button" className="zd-btn zd-danger" disabled={offline} onClick={() => setReset('factory')}>恢复出厂设置 · 0x04</button>
          </div>
          <AppLogsViewer />
          <RawVcpTools />
        </Card>
      </div>
    </div>
    {reset && <ResetMonitorDialog factory={reset === 'factory'} onClose={() => setReset(null)} />}
  </div>;
}
