import type { CSSProperties } from 'react';
import { Minus, Plus } from 'lucide-react';
import type { FeatureLockInfo } from '../../types/ipc';
import { RowLabel } from './RowLabel';

interface SliderRowProps {
  label: string;
  subLabel?: string;
  vcpHex?: string;
  value: number;
  min: number;
  max: number;
  step?: number;
  unit?: string;
  secondaryValue?: string;
  accentColor?: string;
  recommendedValue?: number;
  recommendedLabel?: string;
  disabled?: boolean;
  flashed?: boolean;
  lockInfo?: FeatureLockInfo;
  onChange: (value: number) => void;
}

export function SliderRow({
  label, subLabel, vcpHex, value, min, max, step = 1, unit = '', secondaryValue, accentColor,
  recommendedValue, recommendedLabel, disabled = false, flashed = false, lockInfo, onChange,
}: SliderRowProps) {
  const clamped = Math.max(min, Math.min(max, value));
  const ratio = max > min ? (clamped - min) / (max - min) : 0;
  const recRatio = recommendedValue !== undefined && max > min
    ? Math.max(0, Math.min(1, (recommendedValue - min) / (max - min))) : null;
  const recTitle = recRatio !== null ? recommendedLabel || '推荐值 ' + recommendedValue : undefined;
  const trackStyle = { '--p': String(ratio), ...(accentColor ? { '--fill': accentColor } : {}) } as CSSProperties;

  function nudge(direction: 1 | -1) {
    if (disabled) return;
    const next = Math.max(min, Math.min(max, clamped + direction * step));
    if (next !== clamped) onChange(next);
  }

  return <div className={'zd-row zd-slider-row' + (flashed ? ' zd-flash' : '')}>
    <RowLabel label={label} subLabel={subLabel} vcpHex={vcpHex} lockInfo={lockInfo}
      extra={secondaryValue && <span className="zd-tag subtle tnum">{secondaryValue}</span>} />
    <div className="zd-track" style={trackStyle}>
      <input type="range" className="zd-range" aria-label={label} title={recTitle}
        min={min} max={max} step={step} value={clamped} disabled={disabled}
        onChange={e => onChange(Number(e.target.value))} />
      {recRatio !== null && <span className="zd-rec" aria-hidden="true" style={{ '--r': String(recRatio) } as CSSProperties} />}
    </div>
    <div className="zd-value">
      <button type="button" className="zd-step" aria-label={'减少 ' + label}
        disabled={disabled || clamped <= min} onClick={() => nudge(-1)}><Minus strokeWidth={2.5} /></button>
      <output className="zd-readout">{clamped}{unit && <small>{unit}</small>}</output>
      <button type="button" className="zd-step" aria-label={'增加 ' + label}
        disabled={disabled || clamped >= max} onClick={() => nudge(1)}><Plus strokeWidth={2.5} /></button>
    </div>
  </div>;
}
