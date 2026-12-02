import type { ReactNode } from 'react';
import { Lock } from 'lucide-react';
import type { FeatureLockInfo } from '../../types/ipc';

export function LockBadge({ lockInfo }: { lockInfo?: FeatureLockInfo }) {
  return lockInfo ? <span className="zd-tag orange" title={lockInfo.reason}><Lock />硬件锁定</span> : null;
}

/** Two-line macOS settings label: title on top, Chinese/secondary label + VCP register below. */
export function RowLabel({ label, subLabel, vcpHex, lockInfo, extra }: {
  label: ReactNode; subLabel?: ReactNode; vcpHex?: string; lockInfo?: FeatureLockInfo; extra?: ReactNode;
}) {
  return <div className="zd-label">
    <div className="zd-label-title"><span>{label}</span><LockBadge lockInfo={lockInfo} /></div>
    {(subLabel || vcpHex || extra) && <div className="zd-label-sub">
      {subLabel && <span>{subLabel}</span>}
      {vcpHex && <code className="zd-vcp">{vcpHex}</code>}
      {extra}
    </div>}
  </div>;
}
