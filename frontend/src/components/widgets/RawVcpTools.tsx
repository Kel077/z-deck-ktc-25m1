import { useState } from 'react';
import { getBridge } from '../../bridge/bridge';
import { useMonitor } from '../../store/MonitorContext';
import { FEATURE_VCP_HEX, INPUT_SOURCE_OPTIONS, SIX_AXIS_META } from '../../types/ipc';
import { LockBadge, usePanelAction } from './PanelUI';

const writable = new Map<number, string>();
for (const [key, hex] of Object.entries(FEATURE_VCP_HEX)) writable.set(Number(hex), key);
for (const meta of SIX_AXIS_META) {
  writable.set(Number(meta.satVcp), 'sixAxisSaturation.' + meta.channel);
  writable.set(Number(meta.hueVcp), 'sixAxisHue.' + meta.channel);
}

export function RawVcpTools() {
  const { monitor, flashedKeys, telemetry } = useMonitor();
  const [code, setCode] = useState('0x10');
  const [rawValue, setRawValue] = useState('');
  const [message, setMessage] = useState('');
  const [confirmInput, setConfirmInput] = useState(false);
  const { run, busy } = usePanelAction();
  const vcpCode = /^(0x)?[0-9a-f]{1,2}$/i.test(code.trim()) ? parseInt(code.trim(), 16) : NaN;
  const value = /^\d+$/.test(rawValue.trim()) ? Number(rawValue.trim()) : NaN;
  const hex = Number.isFinite(vcpCode) ? '0x' + vcpCode.toString(16).toUpperCase().padStart(2, '0') : '';
  const key = writable.get(vcpCode);
  const targetPort = INPUT_SOURCE_OPTIONS.find(p => p.value === value);
  const offline = !monitor?.connected || !monitor.ddcAvailable;
  const readable = !!hex && ![0x04, 0x0A].includes(vcpCode);
  const canWrite = !!key && value >= 0 && value <= 65535 && (vcpCode !== 0x60 || !!targetPort);
  function clearResult() { setMessage(''); setConfirmInput(false); }
  function read() {
    if (!readable) return;
    setMessage('');
    void run('读取 VCP', async () => {
      const result = await getBridge().invoke<{ current: number; max: number; vcpType: number; latencyMs: number }>('monitor.rawVcpGet', { vcpCode });
      setMessage(`GET ${hex} · 当前 ${result.current} / 最大 ${result.max} · 类型 ${result.vcpType} · ${result.latencyMs} ms`);
    });
  }
  function write() {
    if (!canWrite || vcpCode === 0x04 || vcpCode === 0xD6) return;
    if (vcpCode === 0x60 && !confirmInput) { setConfirmInput(true); return; }
    clearResult();
    void run('写入 VCP', async () => {
      const result = await getBridge().invoke<{ ok: boolean; readbackCurrent?: number }>('monitor.rawVcpSet', { vcpCode, value });
      setMessage(`SET ${hex} · 请求 ${value} → 回读 ${result.readbackCurrent ?? '—'} · ${result.ok ? 'OK' : 'FAIL'}`);
    });
  }
  return <div className={'zd-pad zd-form' + (key && flashedKeys.has(key) ? ' zd-flash' : '')}>
    <div className="zd-between"><strong style={{ fontSize: 12.5, fontWeight: 650 }}>原始 VCP 单步诊断</strong>
      <LockBadge lockInfo={key ? telemetry?.hardwareLocks[key] : undefined} /></div>
    <div className="zd-form-pair">
      <label className="zd-field">地址（十六进制）<input className="zd-input zd-mono" value={code} disabled={busy} spellCheck={false}
        onChange={e => { setCode(e.target.value); clearResult(); }} /></label>
      <label className="zd-field">写入值（十进制）<input className="zd-input zd-mono" value={rawValue} disabled={busy}
        inputMode="numeric" placeholder="0–65535" onChange={e => { setRawValue(e.target.value); clearResult(); }} /></label>
    </div>
    <p className="zd-note">仅白名单寄存器可写。禁止直接写入 <code className="zd-vcp">0x04</code>（出厂复位）和 <code className="zd-vcp">0xD6</code>（电源）。</p>
    {hex && !key && <span className="zd-warn" style={{ fontSize: 12 }}>{hex} 不在诊断写入白名单。</span>}
    {confirmInput && <p className="zd-notice">即将切换到 {targetPort?.label}。当前信号和 DDC/CI 连接可能中断。</p>}
    <div className="zd-actions"><button type="button" className="zd-btn" disabled={offline || busy || !readable} onClick={read}>读取 GET</button>
      <button type="button" className={'zd-btn' + (confirmInput ? ' zd-destructive' : '')} disabled={offline || busy || !canWrite} onClick={write}>
        {confirmInput ? '确认切换输入源' : '写入 SET'}</button>
      {confirmInput && <button type="button" className="zd-btn" onClick={clearResult}>取消</button>}</div>
    {message && <output className="zd-raw-output">{message}</output>}
  </div>;
}
