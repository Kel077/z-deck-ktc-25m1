import { Copy, Loader2, Minus, Monitor, Pin, PinOff, RefreshCw, Square, X } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import type { ProfileSlot } from '../../types/ipc';
import { useWindowDrag } from './useWindowDrag';

const SLOTS: Array<{ slot: Exclude<ProfileSlot, null>; code: string; hwIndex: number }> = [
  { slot: 'gamer1', code: 'GAMER 1', hwIndex: 1 },
  { slot: 'gamer2', code: 'GAMER 2', hwIndex: 2 },
  { slot: 'gamer3', code: 'GAMER 3', hwIndex: 3 },
];

function SlotSwitcher() {
  const { profiles, activeProfileId, applyingProfileId, applySlot } = useMonitor();
  return <div className="zd-slots-seg" role="group" aria-label="GAMER 槽位快捷切换">
    {SLOTS.map(({ slot, code, hwIndex }) => {
      const bound = profiles.find(p => p.slot === slot);
      const active = !!bound && activeProfileId === bound.id;
      const applying = !!bound && applyingProfileId === bound.id;
      const tag = bound?.gameTag ? bound.gameTag + ' · ' : '';
      return <button key={slot} type="button" aria-pressed={active} disabled={applyingProfileId !== null}
        className={'zd-slot-btn' + (active ? ' active' : '') + (applying ? ' applying' : '') + (bound ? '' : ' unbound')}
        title={bound ? `点击应用 ${bound.name}（${tag}对应物理玩家 ${hwIndex}）` : `槽位 ${code} 未绑定（对应物理玩家 ${hwIndex}）`}
        onClick={() => void applySlot(slot)}>
        <span className="zd-slot-code">
          {applying && <Loader2 size={10} className="zd-spin shrink-0" />}
          <span className="zd-slot-label">{code}</span>
          <em>· 玩{hwIndex}</em>
        </span>
        <span className="zd-slot-name">{bound ? bound.name : '未绑定'}</span>
      </button>;
    })}
  </div>;
}

export function Toolbar() {
  const { monitor, telemetry, preferences, profiles, activeProfileId, isMaximized, syncAll, windowControl } = useMonitor();
  const dragProps = useWindowDrag();
  const syncing = telemetry?.syncState === 'syncing';
  const connected = monitor?.connected && monitor?.ddcAvailable;
  const hz = monitor && monitor.refreshRateHz > 0 ? Math.round(monitor.refreshRateHz) : null;
  const activeNonSlot = profiles.find(p => p.id === activeProfileId && !p.slot);

  return <header className="zd-toolbar" {...dragProps}>
    <div className="zd-toolbar-left">
      <div className="zd-pill" role="status">
        <span className={'zd-dot' + (syncing ? ' sync' : connected ? '' : ' off')} />
        <span>{syncing ? '同步中…' : !connected ? 'DDC 离线' : 'OSD 实时同步'}</span>
        <span className="zd-pill-sep" />
        <span className="zd-pill-hz">{hz ?? '---'} Hz</span>
        {telemetry && <span className="zd-pill-latency">{Math.round(telemetry.avgBusLatencyMs)} ms</span>}
        <button type="button" className="zd-pill-btn" title="立即强制从显示器硬件全量同步" aria-label="立即全量同步"
          onClick={() => void syncAll(true)}><RefreshCw size={13} className={syncing ? 'zd-spin' : undefined} /></button>
      </div>
    </div>

    <SlotSwitcher />

    <div className="zd-toolbar-right">
      {activeNonSlot && <div className="zd-desk-badge" title={'当前激活配置：' + activeNonSlot.name}>
        <Monitor size={13} aria-label="非槽位桌面配置" /><b>{activeNonSlot.name}</b>
      </div>}
      <div className="zd-winctl">
        <button type="button" className={'zd-winbtn' + (preferences?.alwaysOnTop ? ' on' : '')}
          title={preferences?.alwaysOnTop ? '取消窗口置顶' : '窗口置顶'} aria-pressed={!!preferences?.alwaysOnTop}
          onClick={() => void windowControl('toggle_topmost')}>
          {preferences?.alwaysOnTop ? <Pin size={13.5} /> : <PinOff size={13.5} />}
        </button>
        <button type="button" className="zd-winbtn" title="最小化到任务栏" aria-label="最小化"
          onClick={() => void windowControl('minimize')}><Minus size={14.5} /></button>
        <button type="button" className="zd-winbtn" title={isMaximized ? '还原窗口' : '最大化'} aria-label={isMaximized ? '还原窗口' : '最大化'}
          onClick={() => void windowControl('maximize')}>
          {isMaximized ? <Copy size={12} /> : <Square size={12} />}
        </button>
        <button type="button" className="zd-winbtn close" title={preferences?.closeToTray ? '隐藏到系统托盘' : '退出'}
          aria-label={preferences?.closeToTray ? '隐藏到系统托盘' : '退出'}
          onClick={() => void windowControl(preferences?.closeToTray ? 'hide_to_tray' : 'close')}><X size={14.5} /></button>
      </div>
    </div>
  </header>;
}
