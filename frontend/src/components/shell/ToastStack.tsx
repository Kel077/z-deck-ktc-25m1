import type { CSSProperties } from 'react';
import { AlertTriangle, Check, Info, X } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';

const TONES = {
  success: { color: 'var(--green)', icon: Check },
  warn: { color: 'var(--orange)', icon: AlertTriangle },
  error: { color: 'var(--red)', icon: X },
  info: { color: 'var(--accent)', icon: Info },
} as const;

export function ToastStack() {
  const { toasts, dismissToast } = useMonitor();
  if (!toasts.length) return null;
  return <div className="zd-toasts" aria-live="polite">
    {toasts.map(toast => {
      const tone = TONES[toast.tone] ?? TONES.info;
      const Icon = tone.icon;
      return <div key={toast.id} className="zd-toast" role={toast.tone === 'error' ? 'alert' : 'status'}>
        <span className="zd-toast-icon" style={{ '--tone': tone.color } as CSSProperties}><Icon strokeWidth={3} /></span>
        <div className="zd-toast-text">
          <strong>{toast.title}</strong>
          {toast.detail && <p>{toast.detail}</p>}
        </div>
        <button type="button" className="zd-toast-close" aria-label="关闭通知" onClick={() => dismissToast(toast.id)}><X size={12} /></button>
      </div>;
    })}
  </div>;
}
