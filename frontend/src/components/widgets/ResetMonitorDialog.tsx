import { useState } from 'react';
import { useMonitor } from '../../store/MonitorContext';
import { PanelDialog, usePanelAction } from './PanelUI';

export function ResetMonitorDialog({ factory = false, onClose }: { factory?: boolean; onClose: () => void }) {
  const { factoryReset, resetCurrentMode, features } = useMonitor();
  const [confirmation, setConfirmation] = useState('');
  const { run, busy, error } = usePanelAction();
  const label = factory ? '恢复出厂设置' : '复位当前模式';
  return <PanelDialog title={label} english={factory ? 'Factory Reset · 0x04' : 'Mode Reset · 0x0A'} onClose={onClose} busy={busy} error={error}>
    <form onSubmit={e => {
      e.preventDefault();
      if (factory && confirmation !== 'RESET') return;
      void run(label, async () => { await (factory ? factoryReset() : resetCurrentMode()); onClose(); });
    }}>
      <div className="zd-dialog-body zd-form">
        <p className="zd-note">{factory ? '显示器会清除当前硬件调校并恢复出厂默认值。' :
          '将模式 #' + (features?.displayMode ?? '—') + ' 的硬件参数恢复为固件默认值。'}</p>
        {factory && <label className="zd-field">输入 RESET 确认恢复出厂设置
          <input className="zd-input zd-mono" autoComplete="off" value={confirmation} onChange={e => setConfirmation(e.target.value)} /></label>}
      </div>
      <footer className="zd-dialog-foot">
        <button type="button" className="zd-btn" onClick={onClose} disabled={busy}>取消</button>
        <button className="zd-btn zd-destructive" disabled={busy || (factory && confirmation !== 'RESET')}>确认{label}</button>
      </footer>
    </form>
  </PanelDialog>;
}
