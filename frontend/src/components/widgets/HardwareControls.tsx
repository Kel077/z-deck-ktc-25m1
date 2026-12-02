import { useImperativeHandle, type Ref } from 'react';
import { Info } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import { FEATURE_VCP_HEX, OVERDRIVE_OPTIONS, SIX_AXIS_META, type FeatureKey, type SixAxisValues } from '../../types/ipc';
import { SegmentedRow } from '../controls/SegmentedRow';
import { SliderRow } from '../controls/SliderRow';
import { SwitchRow } from '../controls/SwitchRow';
import { useCoalescedSlider } from './PanelUI';

export const FEATURE_DEBOUNCE_MS = 70;

export function useHardwareBindings() {
  const { flashedKeys, telemetry, monitor, setFeature } = useMonitor();
  function feedback(key: FeatureKey) {
    return {
      vcpHex: FEATURE_VCP_HEX[key],
      flashed: flashedKeys.has(key),
      lockInfo: telemetry?.hardwareLocks[key],
      disabled: !monitor?.connected || !monitor.ddcAvailable,
    };
  }
  return {
    feedback,
    slider: (key: FeatureKey) => ({
      ...feedback(key), min: 0, max: 100,
      onChange: (value: number) => setFeature(key, value, { debounceMs: FEATURE_DEBOUNCE_MS }),
    }),
    select: (key: FeatureKey) => ({
      ...feedback(key), onChange: (value: number) => setFeature(key, value),
    }),
    toggle: (key: FeatureKey) => ({
      ...feedback(key), onChange: (value: boolean) => setFeature(key, value),
    }),
  };
}

export function vibranceOf(axes?: Partial<SixAxisValues>) {
  if (!axes) return null;
  const values = SIX_AXIS_META.map(({ channel }) => axes[channel]);
  if (!values.every((value): value is number => typeof value === 'number')) return null;
  const mean = values.reduce((sum, value) => sum + value, 0) / values.length;
  return { level: Math.round(mean / 5), mean, custom: values.some(value => value !== values[0]) };
}

export function ColorVibranceControl({ flushRef, disabled = false }: { flushRef?: Ref<() => Promise<void>>; disabled?: boolean }) {
  const { features, setColorVibrance, flashedKeys, telemetry, monitor, syncAll } = useMonitor();
  const vibrance = vibranceOf(features?.sixAxisSaturation);
  const slider = useCoalescedSlider(vibrance?.level ?? 0, async level => {
    try { await setColorVibrance(level); }
    catch (error) { await syncAll(); throw error; }
  }, 'Color Vibrance');
  useImperativeHandle(flushRef, () => slider.flush, [slider.flush]);
  if (!vibrance) return null;
  const keys = SIX_AXIS_META.map(({ channel }) => 'sixAxisSaturation.' + channel);
  return <SliderRow label="Color Vibrance" subLabel="色彩鲜艳度" vcpHex="0x59–5E"
    min={0} max={20} step={1} value={slider.value} onChange={slider.change}
    secondaryValue={!slider.editing && vibrance.custom ? '自定义' : undefined}
    flashed={keys.some(key => flashedKeys.has(key))}
    lockInfo={keys.map(key => telemetry?.hardwareLocks[key]).find(Boolean)}
    disabled={disabled || !monitor?.connected || !monitor.ddcAvailable} />;
}

export function PictureLevels({ vibrance = false }: { vibrance?: boolean }) {
  const { features: f } = useMonitor();
  const hw = useHardwareBindings();
  if (!f) return null;
  return <>
    <SliderRow {...hw.slider('blackEqualizer')} label="Black eQualizer" subLabel="暗部平衡"
      step={5} value={f.blackEqualizer} secondaryValue={'Lv.' + Math.round(f.blackEqualizer / 5) + '/20'} recommendedValue={65} />
    {vibrance && <ColorVibranceControl />}
    <SliderRow {...hw.slider('brightness')} label="Brightness" subLabel="亮度" value={f.brightness} />
    <SliderRow {...hw.slider('contrast')} label="Contrast" subLabel="对比度" value={f.contrast} />
    <SliderRow {...hw.slider('sharpness')} label="Sharpness" subLabel="锐度" value={f.sharpness} max={10} recommendedValue={6} />
  </>;
}

export function OverdriveControls() {
  const { features: f, syncAll } = useMonitor();
  const hw = useHardwareBindings();
  if (!f) return null;
  return <>
    <SegmentedRow {...hw.select('overdrive')} label="Overdrive (AMA)" subLabel="响应速度"
      options={OVERDRIVE_OPTIONS} value={f.overdrive} />
    {f.overdrive === 6 && (f.overdriveUser !== null
      ? <SliderRow {...hw.slider('overdriveUser')} label="User OD" subLabel="自定义响应速度" value={f.overdriveUser} />
      : <div className="zd-row"><div className="zd-callout"><Info size={14} />
          <span className="min-w-0">实测 25M1 固件不支持 <code className="zd-vcp">0xBF</code> DDC 回读（写入无法验证）；已切入 User 档，0–100 精细数值请在实体 OSD 微调。</span>
          <button type="button" className="zd-btn zd-small ml-auto" onClick={() => void syncAll(true)}>重新探测</button>
        </div></div>)}
  </>;
}

export function MotionSyncControls({ compactHint = false }: { compactHint?: boolean }) {
  const { features: f } = useMonitor();
  const hw = useHardwareBindings();
  if (!f) return null;
  return <>
    <SwitchRow {...hw.toggle('mprt')} label="MPRT (低亮插黑)" subLabel="独立于实体 OSD DAC 80–100" checked={f.mprt}
      hint={compactHint
        ? '开启会显著变暗；若需高亮 DAC 80–100 请保持此处关闭并在实体 OSD 开启。'
        : '25M1 的 0xE1 仅控制底层低占空比 MPRT（开启会明显变暗）；如需高亮 DAC 80–100，请保持此处关闭并直接在显示器 OSD 设置 DAC 档位，切换预设不会覆盖它。'} />
    <SwitchRow {...hw.toggle('adaptiveSync')} label="Adaptive-Sync" subLabel="FreeSync / G-Sync" checked={f.adaptiveSync} />
  </>;
}
