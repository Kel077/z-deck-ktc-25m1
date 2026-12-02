import type { FeatureLockInfo } from '../../types/ipc';
import { RowLabel } from './RowLabel';

export interface SegmentedOption<T extends string | number> {
  value: T;
  label: string;
  sub?: string;
  badge?: string;
  dot?: string;
}

/** macOS segmented control: translucent groove + floating white selection. */
export function Segmented<T extends string | number>({ value, options, onChange, disabled = false, columns, ariaLabel }: {
  value: T; options: ReadonlyArray<SegmentedOption<T>>; onChange: (value: T) => void;
  disabled?: boolean; columns?: number; ariaLabel?: string;
}) {
  const grid = columns ? { gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))`, gridAutoFlow: 'row' as const } : undefined;
  return <div className="zd-seg" role="group" aria-label={ariaLabel} style={grid}>
    {options.map(opt => <button key={String(opt.value)} type="button" aria-pressed={opt.value === value}
      disabled={disabled} title={opt.badge ? opt.label + ' · ' + opt.badge : undefined} onClick={() => onChange(opt.value)}>
      <span className="zd-seg-label">
        {opt.dot && <i className="zd-seg-dot" style={{ backgroundColor: opt.dot }} />}{opt.label}
      </span>
      {opt.sub && <small>{opt.sub}</small>}
      {opt.badge && <em className="zd-seg-badge">{opt.badge}</em>}
    </button>)}
  </div>;
}

interface SegmentedRowProps<T extends string | number> {
  label: string;
  subLabel?: string;
  vcpHex?: string;
  value: T;
  options: ReadonlyArray<SegmentedOption<T>>;
  disabled?: boolean;
  flashed?: boolean;
  lockInfo?: FeatureLockInfo;
  columns?: number;
  onChange: (value: T) => void;
}

export function SegmentedRow<T extends string | number>({
  label, subLabel, vcpHex, value, options, disabled = false, flashed = false, lockInfo, columns, onChange,
}: SegmentedRowProps<T>) {
  // Long choice sets need the full row width; short ones sit inline beside the label like macOS settings.
  const stacked = columns !== undefined || options.length > 5 || (options.length > 4 && options.some(option => option.sub));
  return <div className={'zd-row zd-seg-row' + (stacked ? ' stack' : '') + (flashed ? ' zd-flash' : '')}>
    <RowLabel label={label} subLabel={subLabel} vcpHex={vcpHex} lockInfo={lockInfo} />
    <Segmented value={value} options={options} onChange={onChange} disabled={disabled} columns={columns} ariaLabel={label} />
  </div>;
}
