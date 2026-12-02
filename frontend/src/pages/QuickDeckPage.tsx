import { useEffect, useRef, useState } from 'react';
import { Activity, RefreshCw, RotateCcw } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import { DEFAULT_DISPLAY_MODE_LABELS, FEATURE_LABELS_ZH } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { SliderRow } from '../components/controls/SliderRow';
import { SwitchRow } from '../components/controls/SwitchRow';
import { BlackEqCurveWidget } from '../components/widgets/BlackEqCurveWidget';
import { MotionSyncControls, OverdriveControls, PictureLevels, useHardwareBindings } from '../components/widgets/HardwareControls';
import { HardwareUnavailable, PageHeading, slotName } from '../components/widgets/PanelUI';
import { ResetMonitorDialog } from '../components/widgets/ResetMonitorDialog';

export function QuickDeckPage() {
  const { features: f, monitor, preferences, profiles, activeProfileId, telemetry, preview, setFeature, syncAll } = useMonitor();
  const hw = useHardwareBindings();
  const [reset, setReset] = useState(false);
  const lastReticle = useRef(1);
  useEffect(() => { if (f?.crosshair) lastReticle.current = f.crosshair; }, [f?.crosshair]);
  if (!f) return <HardwareUnavailable />;
  const active = profiles.find(p => p.id === activeProfileId);
  const modeName = preferences?.displayModeLabels[f.displayMode] ?? DEFAULT_DISPLAY_MODE_LABELS[f.displayMode];
  const locks = Object.values(telemetry?.hardwareLocks ?? {});
  return <div className="zd-page">
    <PageHeading title="快速总控" english="Quick Deck · 常用竞技参数一屏直达">
      <span className="zd-tag blue"><Activity />{monitor?.refreshRateHz ? Math.round(monitor.refreshRateHz) : '—'} Hz</span><span>当前刷新率</span>
    </PageHeading>
    <div className="zd-columns quick">
      <div className="zd-stack">
        <Card title="核心竞技参数" caption="Esports Core"><PictureLevels vibrance /></Card>
        <Card title="动态清晰度" caption="Motion Clarity"><OverdriveControls /><MotionSyncControls /></Card>
      </div>
      <div className="zd-stack">
        <BlackEqCurveWidget blackEqualizer={f.blackEqualizer} gamma={f.gamma} contrast={f.contrast} />
        <Card title="当前配置态势" caption="Active Profile">
          <div className="zd-pad zd-form">
            <div>
              <div className="zd-between"><span className="zd-eyebrow">{active?.slot ? slotName(active.slot) : 'PROFILE'}</span>
                {preview.active && <span className="zd-tag orange">实时预览</span>}</div>
              <div className="zd-hero-name">{preview.active ? preview.label : active?.name ?? '当前硬件调校'}</div>
            </div>
            <dl className="zd-data"><dt>硬件模式</dt><dd>#{f.displayMode} · {modeName}</dd>
              <dt>硬件锁定</dt><dd className={locks.length ? 'zd-warn' : 'zd-muted'}>{locks.length ? locks.length + ' 项' : '无已报告锁定'}</dd></dl>
            {locks.length > 0 && <ul className="zd-notice">{locks.map(lock => <li key={lock.key}>{FEATURE_LABELS_ZH[lock.key] ?? lock.key} · {lock.reason}</li>)}</ul>}
            <div className="zd-actions">
              <button type="button" className="zd-btn" disabled={telemetry?.syncState === 'syncing'} onClick={() => void syncAll()}><RefreshCw />同步当前 OSD</button>
              <button type="button" className="zd-btn" disabled={hw.feedback('displayMode').disabled} onClick={() => setReset(true)}><RotateCcw />复位当前模式</button>
            </div>
          </div>
        </Card>
        <Card title="硬件辅助快控" caption="Quick Tools">
          <SwitchRow {...hw.toggle('fpsCounter')} label="FPS 计数器" checked={f.fpsCounter} />
          <SwitchRow {...hw.feedback('crosshair')} label="硬件准星" subLabel={f.crosshair ? '样式 #' + f.crosshair : undefined}
            checked={f.crosshair > 0} onChange={on => setFeature('crosshair', on ? lastReticle.current : 0)} />
          <SwitchRow {...hw.toggle('mute')} label="静音" checked={f.mute} />
          <SliderRow {...hw.slider('volume')} label="音量" value={f.volume} />
        </Card>
      </div>
    </div>
    {reset && <ResetMonitorDialog onClose={() => setReset(false)} />}
  </div>;
}
