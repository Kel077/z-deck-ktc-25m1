import { useRef, useState } from 'react';
import { Info, RotateCcw, Sparkles } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import { COLOR_DOMAIN_OPTIONS, COLOR_SPACE_OPTIONS, COLOR_TEMP_OPTIONS, GAMMA_OPTIONS, SIX_AXIS_META, type GpuLutConfig } from '../types/ipc';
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
const blackLevels = [
  ['blackLevelRed', '黑电平 R', GAIN_COLORS.R], ['blackLevelGreen', '黑电平 G', GAIN_COLORS.G], ['blackLevelBlue', '黑电平 B', GAIN_COLORS.B],
] as const;
const axisModes = [{ value: 'sixAxisSaturation', label: '饱和度 SAT' }, { value: 'sixAxisHue', label: '色相 HUE' }] as const;

export function PictureColorPage() {
  const {
    features: f,
    linkHealth,
    resetSixAxis,
    resetBlackLevel,
    setFeature,
    setGpuVibrance,
    setGpuLut,
    resetGpuLut,
    setMhc2Srgb,
  } = useMonitor();
  const hw = useHardwareBindings();
  const [axis, setAxis] = useState<AxisGroup>('sixAxisSaturation');
  const flushVibrance = useRef<(() => Promise<void>) | null>(null);
  const axisDispatched = useRef(Promise.resolve());
  const { busy, run } = usePanelAction();
  if (!f) return <HardwareUnavailable />;
  const saturation = axis === 'sixAxisSaturation';
  const nv = linkHealth?.nvidia;
  const dvc = nv?.digitalVibrance ?? 50;
  const lut: GpuLutConfig = linkHealth?.gpuLut.config ?? { enabled: false, shadowLift: 0, contrastCurve: 0, gamma: 1.0 };
  const mhc2 = linkHealth?.mhc2;
  const updateLut = (patch: Partial<GpuLutConfig>) => void run('应用 GPU LUT', () => setGpuLut({ ...lut, ...patch }, true));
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
          <div className="zd-row">
            <details className="zd-details">
              <summary>暗部 RGB 黑电平偏移 <code className="zd-vcp">0x6C / 0x6E / 0x70</code>（0–255 · 进阶）</summary>
              <div className="zd-form" style={{ marginTop: 8 }}>
                <div className="zd-between">
                  <span className="zd-note" style={{ fontSize: 11.5 }}>25M1 原厂 OSD 未暴露的近黑白平衡通道，默认 50/50/50。</span>
                  <button type="button" className="zd-btn zd-small" disabled={busy || hw.feedback('blackLevelRed').disabled}
                    onClick={() => void run('重置黑电平', () => resetBlackLevel())}><RotateCcw />重置 50</button>
                </div>
                {blackLevels.map(([key, label, color]) => (
                  <SliderRow key={key} {...hw.slider(key)} max={255} label={label} subLabel="暗部偏移" value={f[key] ?? 50} accentColor={color} />
                ))}
              </div>
            </details>
          </div>
        </Card>
        <Card title="色彩管理" caption="Gamma & Color Space">
          <SegmentedRow {...hw.select('gamma')} label="Gamma" subLabel="灰阶曲线" value={f.gamma} options={GAMMA_OPTIONS} />
          <SegmentedRow {...hw.select('colorSpace')} label="Color Space" subLabel="专业色域" value={f.colorSpace} options={COLOR_SPACE_OPTIONS} />
          {f.colorSpace === 1 && <div className="zd-row"><div className="zd-callout"><Info size={14} />
            <span>注意：25M1 固件自带 sRGB 模式会强制切入模式 #4 并误开 MPRT。桌面日常推荐保持 <b>Native</b> 并改用右侧「Windows MHC2 桌面真 sRGB」。</span></div></div>}
          <SegmentedRow {...hw.select('colorDomain')} label="Color Domain" subLabel="色彩格式" value={f.colorDomain} options={COLOR_DOMAIN_OPTIONS} />
          <SliderRow {...hw.slider('blueLightFilter')} label="Blue Light" subLabel="低蓝光" step={25} value={f.blueLightFilter} />
        </Card>
      </div>
      <div className="zd-stack">
        <Card title="RTX 5090 软硬协同画质" caption="NVAPI DVC · GPU LUT · MHC2 sRGB"
          right={<span className="zd-tag blue"><Sparkles size={12} />零注入合规</span>}>
          <SliderRow label="NVIDIA 数字振动" subLabel="NVAPI DVC · 瞬时生效"
            min={0} max={100} value={dvc} recommendedValue={50} disabled={busy || !nv?.available}
            secondaryValue={nv?.available ? (dvc === 50 ? '默认' : `${dvc > 50 ? '+' : ''}${dvc - 50}`) : '需 NVIDIA'}
            onChange={v => void run('设置数字振动', () => setGpuVibrance(v))} />
          <SwitchRow label="桌面真 sRGB（Windows MHC2 硬件矩阵）" subLabel="Native 模式下精准压红校绿，不锁亮度与 OD"
            tone="green" checked={Boolean(mhc2?.enabled)} disabled={busy || !mhc2?.available}
            hint={mhc2?.note ?? '通过 Windows WCS 硬件 CSC 管线生效，进入游戏 Profile 时自动切回原生直通。'}
            onChange={on => void run('切换 MHC2 sRGB', () => setMhc2Srgb(on, true))} />
          <SwitchRow label="GPU 1D LUT 暗部与对比曲线" subLabel="显卡输出端 16-bit 曲线 · 零帧延迟"
            tone="green" checked={lut.enabled} disabled={busy}
            hint={linkHealth?.gpuLut.externallyOverridden ? '检测到其他软件改写了 Gamma Ramp，可拖动滑块重新应用。' : '在硬件暗部平衡基础上微调 0–20% 极暗细节与 S 曲线对比度。'}
            onChange={enabled => updateLut({ enabled })} />
          {lut.enabled && <>
            <SliderRow label="暗部微提亮" subLabel="Shadow Lift (0–20%)" min={0} max={30} value={lut.shadowLift}
              onChange={shadowLift => updateLut({ shadowLift })} />
            <SliderRow label="S 曲线对比增强" subLabel="Contrast Curve" min={-20} max={30} value={lut.contrastCurve}
              onChange={contrastCurve => updateLut({ contrastCurve })} />
            <SliderRow label="GPU Gamma" subLabel="0.75–1.35" min={75} max={135} value={Math.round(lut.gamma * 100)}
              secondaryValue={lut.gamma.toFixed(2)}
              onChange={v => updateLut({ gamma: Number((v / 100).toFixed(2)) })} />
            <div className="zd-row zd-between">
              <span className="zd-note" style={{ fontSize: 11 }}>退出应用或切至无 LUT 游戏配置时自动恢复直通曲线。</span>
              <button type="button" className="zd-btn zd-small" disabled={busy}
                onClick={() => void run('重置 GPU LUT', () => resetGpuLut(true))}><RotateCcw />复位曲线</button>
            </div>
          </>}
        </Card>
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
