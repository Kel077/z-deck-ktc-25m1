import { useRef, useState } from 'react';
import { Info, RotateCcw } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import { COLOR_DOMAIN_OPTIONS, COLOR_SPACE_OPTIONS, COLOR_TEMP_OPTIONS, GAMMA_OPTIONS, SIX_AXIS_META } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { Segmented, SegmentedRow } from '../components/controls/SegmentedRow';
import { SliderRow } from '../components/controls/SliderRow';
import { SwitchRow } from '../components/controls/SwitchRow';
import { ColorVibranceControl, FEATURE_DEBOUNCE_MS, PictureLevels, useHardwareBindings } from '../components/widgets/HardwareControls';
import { HardwareUnavailable, PageHeading, usePanelAction } from '../components/widgets/PanelUI';
import { SixAxisRadarWidget } from '../components/widgets/SixAxisRadarWidget';
import { BlackEqCurveWidget } from '../components/widgets/BlackEqCurveWidget';
import { AXIS_COLORS, GAIN_COLORS } from '../components/widgets/palette';

type AxisGroup = 'sixAxisSaturation' | 'sixAxisHue';
const gains = [
  ['colorTempRed', 'R', GAIN_COLORS.R], ['colorTempGreen', 'G', GAIN_COLORS.G], ['colorTempBlue', 'B', GAIN_COLORS.B],
] as const;
const axisModes = [{ value: 'sixAxisSaturation', label: '饱和度 SAT' }, { value: 'sixAxisHue', label: '色相 HUE' }] as const;

export function PictureColorPage() {
  const { features: f, resetSixAxis, setFeature } = useMonitor();
  const hw = useHardwareBindings();
  const [axis, setAxis] = useState<AxisGroup>('sixAxisSaturation');
  const flushVibrance = useRef<(() => Promise<void>) | null>(null);
  const axisDispatched = useRef(Promise.resolve());
  const { busy, run } = usePanelAction();
  if (!f) return <HardwareUnavailable />;
  const saturation = axis === 'sixAxisSaturation';
  return <div className="zd-page">
    <PageHeading title="画质与色彩" english="Picture & Color · 白平衡、色域与六轴调色">
      <span className={'zd-tag ' + (f.hdrActive ? 'orange' : 'subtle')}>{f.hdrActive ? 'HDR' : 'SDR'}</span>当前信号
    </PageHeading>
    <div className="zd-columns">
      <div className="zd-stack">
        <Card title="画质参数" caption="Picture Levels">
          <PictureLevels />
          <SwitchRow {...hw.toggle('dcr')} label="DCR" subLabel="动态对比度" checked={f.dcr} />
          <SwitchRow {...hw.feedback('hdr')} label="HDR" subLabel="显示器 HDR" onLabel="AUTO"
            checked={f.hdr === 1} onChange={on => setFeature('hdr', Number(on))}
            hint={'0x01 实际信号态 · ' + (f.hdrActive ? 'HDR 已激活' : 'SDR')} />
        </Card>
        <Card title="白平衡" caption="Color Temp & RGB Gain">
          <SegmentedRow {...hw.select('colorTemp')} label="Color Temp" subLabel="色温" value={f.colorTemp} options={COLOR_TEMP_OPTIONS} />
          {f.colorTemp !== 5 && <div className="zd-row"><div className="zd-callout"><Info size={14} />
            <span>当前非 User (#5) 档；直接拖动下方 RGB 增益时将自动切换至 User 档解锁。</span></div></div>}
          {gains.map(([key, label, color]) => <SliderRow key={key} {...hw.slider(key)}
            label={label + ' 增益'} subLabel={label === 'R' ? '红' : label === 'G' ? '绿' : '蓝'} value={f[key]} accentColor={color} />)}
        </Card>
        <Card title="色彩管理" caption="Gamma & Color Space">
          <SegmentedRow {...hw.select('gamma')} label="Gamma" subLabel="灰阶曲线" value={f.gamma} options={GAMMA_OPTIONS} />
          <SegmentedRow {...hw.select('colorSpace')} label="Color Space" subLabel="专业色域" value={f.colorSpace} options={COLOR_SPACE_OPTIONS} />
          <SegmentedRow {...hw.select('colorDomain')} label="Color Domain" subLabel="色彩格式" value={f.colorDomain} options={COLOR_DOMAIN_OPTIONS} />
          <SliderRow {...hw.slider('blueLightFilter')} label="Blue Light" subLabel="低蓝光" step={25} value={f.blueLightFilter} />
        </Card>
      </div>
      <div className="zd-stack">
        <SixAxisRadarWidget saturation={f.sixAxisSaturation} />
        <Card title="六轴调色台" caption="Color Mixer">
          <ColorVibranceControl flushRef={flushVibrance} disabled={busy} />
          <div className="zd-row zd-form" style={{ gap: 8 }}>
            <div className="zd-actions" style={{ flexWrap: 'nowrap' }}>
              <div className="min-w-0" style={{ flex: 1 }}>
                <Segmented ariaLabel="六轴调节类型" value={axis} options={axisModes} onChange={setAxis} />
              </div>
              <button type="button" className="zd-btn zd-small" title="将本组六轴重置为 50" disabled={busy || hw.feedback('colorSpace').disabled}
                onClick={() => void run('重置六轴', async () => {
                  // Enqueue the reset behind the last coalesced axis write in the hardware queue.
                  await axisDispatched.current;
                  if (saturation) await flushVibrance.current?.();
                  await resetSixAxis(saturation ? 'saturation' : 'hue');
                })}><RotateCcw />重置</button>
            </div>
            <span className="zd-label-sub" style={{ marginTop: 0 }}>寄存器 <code className="zd-vcp">{saturation ? 'SAT · 0x59–5E' : 'HUE · 0x9B–A0'}</code></span>
          </div>
          {SIX_AXIS_META.map(meta => {
            const binding = hw.slider(`${axis}.${meta.channel}`);
            return <SliderRow key={axis + meta.channel} {...binding} label={meta.label + ' · ' + meta.zh}
              vcpHex={saturation ? meta.satVcp : meta.hueVcp} accentColor={AXIS_COLORS[meta.channel].fill} value={f[axis][meta.channel]}
              disabled={busy || binding.disabled} onChange={value => {
                binding.onChange(value);
                axisDispatched.current = new Promise(resolve => window.setTimeout(resolve, FEATURE_DEBOUNCE_MS));
              }} />;
          })}
        </Card>
        <BlackEqCurveWidget blackEqualizer={f.blackEqualizer} gamma={f.gamma} contrast={f.contrast} />
      </div>
    </div>
  </div>;
}
