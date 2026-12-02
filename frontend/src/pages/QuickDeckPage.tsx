import { useEffect, useRef, useState } from 'react';
import { RefreshCw, RotateCcw, Save } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import { DEFAULT_DISPLAY_MODE_LABELS, FEATURE_LABELS_ZH } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { SliderRow } from '../components/controls/SliderRow';
import { SwitchRow } from '../components/controls/SwitchRow';
import { BlackEqCurveWidget } from '../components/widgets/BlackEqCurveWidget';
import { MotionSyncControls, OverdriveControls, PictureLevels, useHardwareBindings } from '../components/widgets/HardwareControls';
import { HardwareUnavailable, PageHeading, slotName, usePanelAction } from '../components/widgets/PanelUI';
import { countSnapshotDiff } from '../components/widgets/ProfileDiff';
import { ResetMonitorDialog } from '../components/widgets/ResetMonitorDialog';

export function QuickDeckPage() {
  const {
    features: f, preferences, profiles, activeProfileId, telemetry, preview,
    setFeature, syncAll, captureCurrentProfile,
  } = useMonitor();
  const hw = useHardwareBindings();
  const { busy, run } = usePanelAction();
  const [reset, setReset] = useState(false);
  const lastReticle = useRef(1);
  useEffect(() => { if (f?.crosshair) lastReticle.current = f.crosshair; }, [f?.crosshair]);
  if (!f) return <HardwareUnavailable />;
  const active = profiles.find(p => p.id === activeProfileId);
  const modeName = preferences?.displayModeLabels[f.displayMode] ?? DEFAULT_DISPLAY_MODE_LABELS[f.displayMode];
  const locks = Object.values(telemetry?.hardwareLocks ?? {});
  const diffCount = active && !preview.active ? countSnapshotDiff(active.settings, f) : 0;

  return <div className="zd-page">
    <PageHeading title="快速总控" english="Quick Deck · 常用竞技参数一屏直达">
      <span className="zd-tag subtle">#{f.displayMode} · {modeName}</span>
    </PageHeading>
    <div className="zd-columns quick">
      <div className="zd-stack">
        <Card title="核心竞技参数" caption="Esports Core"><PictureLevels vibrance /></Card>
        <Card title="动态清晰度" caption="Motion Clarity"><OverdriveControls /><MotionSyncControls compactHint /></Card>
      </div>
      <div className="zd-stack">
        <BlackEqCurveWidget blackEqualizer={f.blackEqualizer} gamma={f.gamma} contrast={f.contrast} />
        <Card title="当前配置态势" caption="Active Profile">
          <div className="zd-pad zd-form">
            <div>
              <div className="zd-between">
                <span className="zd-eyebrow">{active?.slot ? slotName(active.slot) : active ? 'PROFILE' : 'LIVE HARDWARE'}</span>
                <div className="zd-actions" style={{ gap: 4 }}>
                  {preview.active && <span className="zd-tag orange">实时预览</span>}
                  {diffCount > 0 && <span className="zd-tag orange">已微调 {diffCount} 项</span>}
                </div>
              </div>
              <div className="zd-hero-name">{preview.active ? preview.label : active?.name ?? '当前硬件自由调校'}</div>
            </div>
            <dl className="zd-data">
              <dt>硬件模式</dt><dd>#{f.displayMode} · {modeName}</dd>
              <dt>硬件锁定</dt><dd className={locks.length ? 'zd-warn' : 'zd-muted'}>{locks.length ? locks.length + ' 项' : '无已报告锁定'}</dd>
            </dl>
            {locks.length > 0 && <ul className="zd-notice">{locks.map(lock => <li key={lock.key}>{FEATURE_LABELS_ZH[lock.key] ?? lock.key} · {lock.reason}</li>)}</ul>}
            <div className="zd-actions">
              {active && diffCount > 0 && !preview.active && (
                <button type="button" className="zd-btn zd-primary" disabled={busy || hw.feedback('brightness').disabled}
                  title="将当前微调后的显示器参数保存覆盖到该配置"
                  onClick={() => void run('保存微调', () => captureCurrentProfile({
                    name: active.name,
                    gameTag: active.gameTag,
                    slot: active.slot,
                    overwriteProfileId: active.id,
                    includeDisplayMode: active.slot !== null ? true : active.settings.displayMode !== undefined && active.id !== 'builtin-desktop',
                    includeAspectAndVrr: active.slot !== null ? true : (active.settings.aspectRatio !== undefined || active.settings.adaptiveSync !== undefined) && active.id !== 'builtin-desktop',
                  }))}><Save />保存微调</button>
              )}
              <button type="button" className="zd-btn" disabled={telemetry?.syncState === 'syncing'} onClick={() => void syncAll(false)}><RefreshCw />同步 OSD</button>
              <button type="button" className="zd-btn" disabled={hw.feedback('displayMode').disabled} onClick={() => setReset(true)}><RotateCcw />复位模式</button>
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
