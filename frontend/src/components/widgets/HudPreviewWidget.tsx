import { useEffect, useState, type CSSProperties } from 'react';
import { MonitorPlay } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import { Card } from '../controls/Card';
import { SegmentedRow } from '../controls/SegmentedRow';
import { SliderRow } from '../controls/SliderRow';
import { SwitchRow } from '../controls/SwitchRow';
import { slotName, useCoalescedSlider, usePanelAction } from './PanelUI';

const positions = [
  { value: 'top-right', label: '右上角' }, { value: 'bottom-right', label: '右下角' }, { value: 'top-center', label: '顶部居中' },
] as const;
const taskbarIcons = ['#007AFF', '#34C759', '#FF9500', '#AF52DE'];

export function HudPreviewWidget() {
  const { preferences: p, updatePreferences, features, profiles, activeProfileId, monitor, testHud } = useMonitor();
  const { busy, run } = usePanelAction();
  const duration = useCoalescedSlider(p?.hudToastDurationMs ?? 1600, value => updatePreferences({ hudToastDurationMs: value }), 'HUD 时长');
  const [test, setTest] = useState(0);
  const [faded, setFaded] = useState(false);
  useEffect(() => {
    setFaded(false);
    if (!test) return;
    const timer = window.setTimeout(() => setFaded(true), duration.value);
    return () => window.clearTimeout(timer);
  }, [test, duration.value]);
  if (!p) return null;
  const active = profiles.find(profile => profile.id === activeProfileId);
  const title = active ? (active.slot ? slotName(active.slot) + ' · ' : '') + active.name : 'KTC 25M1 · 当前配置';
  const subtitle = 'Black eQualizer ' + (features?.blackEqualizer ?? '—') + ' · MPRT ' + (features ? (features.mprt ? 'ON' : 'OFF') : '—') + ' · ' + (monitor?.refreshRateHz ? Math.round(monitor.refreshRateHz) : '—') + 'Hz';
  function refreshPreview() { setTest(0); setFaded(false); }
  return <Card title="桌面悬浮提示" caption="Desktop HUD">
    <SwitchRow label="启用悬浮 HUD" subLabel="切换配置时在桌面角落弹出" tone="green" checked={p.hudToastEnabled} disabled={busy}
      onChange={enabled => { refreshPreview(); void run('更新 HUD', () => updatePreferences({ hudToastEnabled: enabled })); }} />
    <SegmentedRow label="显示位置" options={positions} value={p.hudToastPosition} disabled={busy}
      onChange={position => { refreshPreview(); void run('更新 HUD 位置', () => updatePreferences({ hudToastPosition: position })); }} />
    <SliderRow label="显示时长" min={800} max={3000} step={100} value={duration.value} unit="ms"
      onChange={value => { refreshPreview(); duration.change(value); }} />
    <div className="zd-pad zd-form">
      <div className="zd-hud-monitor" aria-label={'桌面 HUD 预览 · ' + positions.find(pos => pos.value === p.hudToastPosition)?.label}>
        <div className="zd-hud-screen">
          <div className="zd-taskbar" aria-hidden="true">{taskbarIcons.map(color => <i key={color} style={{ '--c': color } as CSSProperties} />)}</div>
          {(p.hudToastEnabled || test > 0) && !faded &&
            <div key={test} className={'zd-toast-model ' + p.hudToastPosition + (test ? ' playing' : '')}
              style={{ '--hud-duration': duration.value + 'ms' } as CSSProperties}>
              <i aria-hidden="true" /><div><strong>{title}</strong><span>{subtitle}</span></div>
            </div>}
          {!p.hudToastEnabled && (!test || faded) && <span className="zd-hud-off">HUD 已关闭</span>}
        </div>
        <div className="zd-hud-chin"><span /></div>
      </div>
      <div className="zd-between">
        <span className="zd-eyebrow">桌面预览 · {duration.value} ms</span>
        <button type="button" className="zd-btn" disabled={busy} onClick={() => void run('测试桌面 HUD', async () => {
          await duration.flush();
          setFaded(false); setTest(n => n + 1); await testHud(title, subtitle);
        })}><MonitorPlay />在桌面上测试弹出</button>
      </div>
    </div>
  </Card>;
}
