import { useLayoutEffect, useRef, useState, type CSSProperties } from 'react';
import { Eraser, Terminal, X } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import type { BusLogEntry } from '../../types/ipc';

const ops = ['GET', 'SET', 'VERIFY', 'CASCADE', 'OSD_POLL'] as const;
const clock = new Intl.DateTimeFormat('zh-CN', { hour: '2-digit', minute: '2-digit', second: '2-digit', fractionalSecondDigits: 3, hour12: false });

export function BusConsoleDrawer() {
  const { consoleOpen, setConsoleOpen, logs } = useMonitor();
  const [filter, setFilter] = useState('ALL');
  const [lastCleared, setLastCleared] = useState<BusLogEntry | null>(null);
  const viewport = useRef<HTMLDivElement>(null);
  const following = useRef(true);
  const start = lastCleared ? logs.indexOf(lastCleared) + 1 : 0;
  const entries = logs.slice(start).filter(log => filter === 'ALL' || log.op === filter);
  useLayoutEffect(() => {
    const el = viewport.current;
    if (consoleOpen && following.current && el) el.scrollTop = el.scrollHeight;
  }, [consoleOpen, logs, filter, lastCleared]);
  return <aside className={'zd-drawer' + (consoleOpen ? ' open' : '')} inert={!consoleOpen} aria-hidden={!consoleOpen} aria-label="DDC/CI 总线监视器">
    <div className="zd-drawer-content">
      <header className="zd-drawer-head">
        <div className="zd-drawer-title">
          <span className="zd-nav-tile" style={{ '--tile': 'linear-gradient(180deg,#5b5b63,#2c2c32)' } as CSSProperties}><Terminal size={11} strokeWidth={2.4} /></span>
          DDC/CI 总线日志<span>VCP 读写监视器</span><span className="zd-tag subtle tnum">{entries.length}</span>
        </div>
        <div className="zd-actions">
          <select className="zd-input zd-select" value={filter} aria-label="筛选操作类型"
            onChange={e => { following.current = true; setFilter(e.target.value); }}>
            <option value="ALL">全部操作</option>{ops.map(op => <option key={op}>{op}</option>)}</select>
          <button type="button" className="zd-btn zd-small" onClick={() => { following.current = true; setLastCleared(logs.at(-1) ?? null); }}><Eraser />清空视图</button>
          <button type="button" className="zd-btn zd-small zd-icon zd-plain" aria-label="关闭总线监视器" onClick={() => { following.current = true; setConsoleOpen(false); }}><X /></button>
        </div>
      </header>
      <div ref={viewport} className="zd-drawer-body" onScroll={e => {
        const el = e.currentTarget;
        following.current = el.scrollHeight - el.scrollTop - el.clientHeight < 12;
      }}>
        {consoleOpen && <table className="zd-table"><thead><tr>{['时间', '操作', 'VCP', '字段', '请求', '回读', '延迟', '状态'].map(label => <th key={label}>{label}</th>)}</tr></thead>
          <tbody>{entries.map((entry, i) => <tr key={entry.timestamp + '/' + entry.id + '/' + i} title={entry.note}>
            <td>{Number.isNaN(Date.parse(entry.timestamp)) ? '—' : clock.format(new Date(entry.timestamp))}</td>
            <td><span className={'zd-tag zd-op op-' + entry.op}>{entry.op}</span></td><td>{entry.vcpHex}</td><td>{entry.featureKey}</td>
            <td>{entry.requestedValue ?? '—'}</td><td>{entry.actualValue ?? '—'}</td><td>{Math.round(entry.latencyMs)} ms</td>
            <td><span className={entry.ok ? 'zd-ok' : 'zd-bad'}>{entry.ok ? 'OK' : 'FAIL'}</span></td>
          </tr>)}</tbody></table>}
        {!entries.length && <p className="zd-empty">等待{filter === 'ALL' ? '' : ' ' + filter + ' '}总线记录</p>}
      </div>
    </div>
  </aside>;
}
