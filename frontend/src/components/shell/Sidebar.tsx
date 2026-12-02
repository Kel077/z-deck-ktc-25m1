import type { ComponentType, CSSProperties } from 'react';
import { Camera, Cpu, Crosshair, Download, Gamepad2, Gauge, Keyboard, Palette, Settings2, Share2 } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import { DEFAULT_DISPLAY_MODE_LABELS, OVERDRIVE_OPTIONS, type NavTabId } from '../../types/ipc';
import { useWindowDrag } from './useWindowDrag';

interface NavItem {
  id: NavTabId;
  label: string;
  icon: ComponentType<{ size?: number; strokeWidth?: number }>;
  tile: string;
}

const NAV_ITEMS: NavItem[] = [
  { id: 'quick', label: '快速总控', icon: Gauge, tile: 'linear-gradient(180deg,#45a2ff,#0a6ceb)' },
  { id: 'picture', label: '画质与色彩', icon: Palette, tile: 'linear-gradient(180deg,#ffb340,#ff8a00)' },
  { id: 'gaming', label: '动态与电竞', icon: Crosshair, tile: 'linear-gradient(180deg,#ff6b63,#ec3a2f)' },
  { id: 'display', label: '显卡与时序', icon: Cpu, tile: 'linear-gradient(180deg,#32c5ff,#007aff)' },
  { id: 'profiles', label: '配置与分享', icon: Share2, tile: 'linear-gradient(180deg,#4cd964,#26ae45)' },
  { id: 'autogame', label: '游戏跟随', icon: Gamepad2, tile: 'linear-gradient(180deg,#c77dff,#994bd8)' },
  { id: 'hotkeys', label: '全局快捷键', icon: Keyboard, tile: 'linear-gradient(180deg,#a3a3aa,#7a7a82)' },
  { id: 'system', label: '输入与系统', icon: Settings2, tile: 'linear-gradient(180deg,#7d7bf2,#5250d6)' },
];

function DeviceCard() {
  const { monitor, features, telemetry, preferences, flashedKeys, setFeature, setCaptureModalOpen, setImportModalOpen } = useMonitor();
  const syncing = telemetry?.syncState === 'syncing';
  const connected = !!monitor?.connected && !!monitor.ddcAvailable;
  const modeLabels = preferences?.displayModeLabels ?? DEFAULT_DISPLAY_MODE_LABELS;
  const od = OVERDRIVE_OPTIONS.find(option => option.value === features?.overdrive);
  const meta = [
    monitor && monitor.width > 0 ? monitor.width + '×' + monitor.height : null,
    monitor?.bitsPerChannel ? monitor.bitsPerChannel + 'bpc' : null,
    monitor?.connectorType ?? null,
    features ? (features.hdrActive ? 'HDR' : 'SDR') : null,
    monitor?.usageHours != null ? monitor.usageHours + ' h' : null,
  ].filter(Boolean).join(' · ');

  return <div className="zd-device">
    <div className="zd-device-head">
      <span className={'zd-dot' + (syncing ? ' sync' : connected ? '' : ' off')} />
      <span className="truncate">KTC {monitor?.modelName ?? '25M1'}</span>
      <span className="state">{syncing ? '同步中' : connected ? '已连接' : '离线'}</span>
    </div>
    <div className="zd-device-meta" title={monitor?.usageHours != null ? '累计通电小时 (VCP 0xC0)' : undefined}>{meta || '等待硬件信息'}</div>
    <dl className="zd-kv">
      <dt>暗部平衡</dt><dd>{features?.blackEqualizer ?? '—'}</dd>
      <dt>MPRT 插黑</dt><dd className={features?.mprt ? 'zd-info' : 'zd-muted'}>{features ? (features.mprt ? 'ON' : 'OFF') : '—'}</dd>
      <dt>亮度</dt><dd>{features?.brightness ?? '—'}</dd>
      <dt>响应 OD</dt><dd className="truncate">{od?.label ?? '—'}</dd>
    </dl>
    <label className={'zd-device-mode' + (flashedKeys.has('displayMode') ? ' zd-flash' : '')}>
      <span>情景模式<code className="zd-vcp">0xDC</code></span>
      <select className="zd-input zd-select" aria-label="硬件情景模式" value={features?.displayMode ?? 1}
        disabled={!features} onChange={e => setFeature('displayMode', Number(e.target.value))}>
        {[1, 2, 3, 4, 5, 6, 7, 8].map(idx => <option key={idx} value={idx}>#{idx} {modeLabels[String(idx)] ?? 'Mode ' + idx}</option>)}
      </select>
    </label>
    <div className="zd-device-actions">
      <button type="button" className="zd-btn" onClick={() => setCaptureModalOpen(true)}><Camera />抓取当前配置</button>
      <button type="button" className="zd-btn" onClick={() => setImportModalOpen(true)}><Download />导入分享码</button>
    </div>
  </div>;
}

export function Sidebar() {
  const { activeTab, setActiveTab, preferences, autoGameRules, linkHealth, isMock } = useMonitor();
  const dragProps = useWindowDrag();
  const activeRules = autoGameRules.filter(rule => rule.enabled).length;
  const linkWarnCount = linkHealth?.alerts.filter(a => a.severity !== 'ok').length ?? 0;

  return <aside className="zd-sidebar">
    <div className="zd-brand" {...dragProps}>
      <span className="zd-app-icon" aria-hidden="true">Z</span>
      <div className="min-w-0">
        <div className="zd-brand-name">Z-Deck{isMock && <span className="zd-tag orange">MOCK</span>}</div>
        <div className="zd-brand-sub">KTC 25M1 控制中心</div>
      </div>
    </div>
    <nav className="zd-nav" aria-label="功能导航">
      {NAV_ITEMS.map(({ id, label, icon: Icon, tile }) => {
        const active = activeTab === id;
        return <button key={id} type="button" aria-current={active ? 'page' : undefined}
          className={'zd-nav-item' + (active ? ' active' : '')} onClick={() => setActiveTab(id)}>
          <span className="zd-nav-tile" style={{ '--tile': tile } as CSSProperties}><Icon size={12} strokeWidth={2.4} /></span>
          <span className="truncate">{label}</span>
          {id === 'autogame' && preferences?.autoGameModeEnabled &&
            <span className="zd-nav-count" title="已启用的游戏规则">{activeRules}</span>}
          {id === 'display' && linkWarnCount > 0 &&
            <span className="zd-nav-count warn" title="链路健康提醒">{linkWarnCount}</span>}
        </button>;
      })}
    </nav>
    <div className="zd-sidebar-spacer" {...dragProps} />
    <DeviceCard />
  </aside>;
}
