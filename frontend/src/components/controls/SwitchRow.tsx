import type { FeatureLockInfo } from '../../types/ipc';
import { RowLabel } from './RowLabel';

/** macOS capsule switch. Blue for hardware state, green for app-level "enable" toggles. */
export function Switch({ checked, onChange, disabled, label, tone = 'blue', size }: {
  checked: boolean; onChange: (checked: boolean) => void; disabled?: boolean; label?: string;
  tone?: 'blue' | 'green'; size?: 'sm';
}) {
  return <button type="button" role="switch" aria-checked={checked} aria-label={label} disabled={disabled}
    className={'zd-switch' + (tone === 'green' ? ' green' : '') + (size === 'sm' ? ' sm' : '')}
    onClick={() => onChange(!checked)} />;
}

interface SwitchRowProps {
  label: string;
  subLabel?: string;
  hint?: string;
  vcpHex?: string;
  checked: boolean;
  disabled?: boolean;
  flashed?: boolean;
  lockInfo?: FeatureLockInfo;
  onLabel?: string;
  offLabel?: string;
  tone?: 'blue' | 'green';
  onChange: (checked: boolean) => void;
}

export function SwitchRow({
  label, subLabel, hint, vcpHex, checked, disabled = false, flashed = false, lockInfo,
  onLabel, offLabel, tone, onChange,
}: SwitchRowProps) {
  const showState = onLabel !== undefined || offLabel !== undefined;
  return <div className={'zd-row zd-switch-row' + (flashed ? ' zd-flash' : '')}>
    <div className="min-w-0">
      <RowLabel label={label} subLabel={subLabel} vcpHex={vcpHex} lockInfo={lockInfo} />
      {hint && <p className="zd-hint">{hint}</p>}
    </div>
    <div className="zd-switch-ctl">
      {showState && <span className="zd-switch-state">{checked ? onLabel ?? 'ON' : offLabel ?? 'OFF'}</span>}
      <Switch checked={checked} disabled={disabled} label={label} tone={tone} onChange={onChange} />
    </div>
  </div>;
}
