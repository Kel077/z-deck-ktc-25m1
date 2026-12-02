import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { Activity, RefreshCw, X } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import type { ProfileSlot } from '../../types/ipc';

export { LockBadge } from '../controls/RowLabel';

export function PageHeading({ title, english, children }: { title: string; english: string; children?: ReactNode }) {
  const heading = useRef<HTMLElement>(null);
  useLayoutEffect(() => {
    const viewport = heading.current?.closest('.zd-scroll');
    if (viewport) viewport.scrollTop = 0;
  }, []);
  return <header ref={heading} className="zd-heading">
    <div><h1>{title}</h1><div className="zd-heading-caption">{english}</div></div>
    {children && <div className="zd-heading-aside">{children}</div>}
  </header>;
}

export function HardwareUnavailable() {
  const { syncAll } = useMonitor();
  return <div className="zd-empty"><Activity size={18} />等待读取显示器状态
    <button type="button" className="zd-btn" onClick={() => void syncAll()}><RefreshCw />重新同步</button>
  </div>;
}

export function usePanelAction() {
  const { pushToast } = useMonitor();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const pending = useRef(false);
  const run = useCallback(async (label: string, action: () => Promise<unknown>) => {
    if (pending.current) return;
    pending.current = true;
    setBusy(true); setError('');
    try {
      await action();
    } catch (reason) {
      const detail = reason instanceof Error ? reason.message : String(reason);
      setError(detail);
      pushToast({ tone: 'error', title: label + '失败', detail });
    } finally {
      pending.current = false;
      setBusy(false);
    }
  }, [pushToast]);
  return { busy, run, error };
}

// Composite controls have their own RPC. Preserve the last drag value across a page change.
export function useCoalescedSlider(current: number, write: (value: number) => Promise<void>, label: string) {
  const { pushToast } = useMonitor();
  const [draft, setDraft] = useState<number | null>(null);
  const writer = useRef(write);
  writer.current = write;
  const state = useRef({ next: null as number | null, timer: 0, inFlight: null as Promise<void> | null, mounted: true });
  const flush = useCallback((): Promise<void> => {
    const queue = state.current;
    window.clearTimeout(queue.timer);
    if (queue.inFlight) return queue.inFlight;
    if (queue.next === null) return Promise.resolve();
    async function drain() {
      while (queue.next !== null) {
        const value = queue.next;
        queue.next = null;
        try {
          await writer.current(value);
        } catch (error) {
          pushToast({ tone: 'error', title: label + '写入失败', detail: String(error) });
        }
      }
    }
    queue.inFlight = drain().finally(() => {
      queue.inFlight = null;
      if (queue.mounted) setDraft(null);
    });
    return queue.inFlight;
  }, [label, pushToast]);
  useEffect(() => {
    const queue = state.current;
    queue.mounted = true;
    return () => {
      queue.mounted = false;
      window.clearTimeout(queue.timer);
      void flush();
    };
  }, [flush]);
  function change(value: number) {
    setDraft(value);
    state.current.next = value;
    window.clearTimeout(state.current.timer);
    state.current.timer = window.setTimeout(() => void flush(), 70);
  }
  return { value: draft ?? current, change, flush, editing: draft !== null };
}

export const GAMER_SLOTS = ['gamer1', 'gamer2', 'gamer3'] as const;
export function slotName(slot: ProfileSlot) {
  return slot ? 'GAMER ' + slot.slice(-1) : '未绑定槽位';
}

export function SlotSelect({ value, onChange, label = '绑定槽位', disabled }: {
  value: ProfileSlot; onChange: (slot: ProfileSlot) => void; label?: string; disabled?: boolean;
}) {
  return <select className="zd-input zd-select" aria-label={label} value={value ?? ''} disabled={disabled}
    onChange={e => onChange(GAMER_SLOTS.find(slot => slot === e.target.value) ?? null)}>
    <option value="">不绑定</option>
    {GAMER_SLOTS.map(slot => <option key={slot} value={slot}>{slotName(slot)}</option>)}
  </select>;
}

export function PanelDialog({ title, english, onClose, busy = false, error, children }: {
  title: string; english: string; onClose: () => void; busy?: boolean; error?: string; children: ReactNode;
}) {
  const dialog = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  useEffect(() => {
    const node = dialog.current;
    node?.showModal();
    return () => node?.close();
  }, []);
  return <dialog ref={dialog} className="zd-dialog" aria-labelledby={titleId}
    onCancel={e => { e.preventDefault(); if (!busy) onClose(); }}>
    <header className="zd-dialog-head">
      <div><h2 id={titleId}>{title}</h2><span>{english}</span></div>
      <button type="button" className="zd-dialog-close" aria-label="关闭弹窗" onClick={onClose} disabled={busy}><X size={13} strokeWidth={2.5} /></button>
    </header>
    {error && <p className="zd-notice" role="alert">{error}</p>}
    {children}
  </dialog>;
}
