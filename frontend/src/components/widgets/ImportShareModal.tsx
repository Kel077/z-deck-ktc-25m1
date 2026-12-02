import { useEffect, useRef, useState } from 'react';
import { Download, Eye, FileUp } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import type { DisplayProfile, ProfileSlot } from '../../types/ipc';
import { PanelDialog, SlotSelect, slotName, usePanelAction } from './PanelUI';
import { ProfileDiff } from './ProfileDiff';
import { parseProfileInput } from './shareInput';

function ImportDialog({ onClose }: { onClose: () => void }) {
  const { parseShareCode, saveProfile, startPreview, profiles, monitor, features, isMock } = useMonitor();
  const [input, setInput] = useState('');
  const [slot, setSlot] = useState<ProfileSlot>(null);
  const [result, setResult] = useState<{ source: string; profile?: DisplayProfile; error?: string } | null>(null);
  const [fileError, setFileError] = useState('');
  const fileGeneration = useRef(0);
  const fileInput = useRef<HTMLInputElement>(null);
  const { run, busy, error } = usePanelAction();
  const source = input.trim();
  const parsed = result?.source === source ? result.profile : undefined;
  const occupying = slot && profiles.find(p => p.slot === slot);

  useEffect(() => {
    if (!source) return;
    let active = true;
    const timer = window.setTimeout(async () => {
      try {
        const profile = await parseProfileInput(source, isMock, parseShareCode);
        if (active) {
          // Saving an imported copy must never overwrite a matching local ID or inherit a slot.
          const now = new Date().toISOString();
          const id = 'import-' + (crypto.randomUUID?.() ?? crypto.getRandomValues(new Uint32Array(4)).join('-'));
          setResult({ source, profile: { ...profile, id, slot: null, isBuiltIn: false, createdAt: now, updatedAt: now } });
        }
      } catch (error) {
        if (active) setResult({ source, error: error instanceof Error ? error.message : String(error) });
      }
    }, 180);
    return () => { active = false; window.clearTimeout(timer); };
  }, [source, isMock, parseShareCode]);

  async function loadFile(file?: File) {
    if (!file) return;
    const generation = ++fileGeneration.current;
    setInput(''); setResult(null); setFileError('');
    try {
      const contents = await file.text();
      if (generation === fileGeneration.current) {
        if (!contents.trim()) throw new Error('文件内容为空。');
        setInput(contents);
      }
    } catch (error) {
      if (generation === fileGeneration.current) setFileError(String(error));
    }
  }
  return <PanelDialog title="导入分享配置" english="Setting to Share" onClose={onClose} busy={busy} error={error}>
    <div className="zd-dialog-body zd-form">
      <label className="zd-field">分享码或配置 JSON
        <textarea autoFocus className="zd-input zd-mono" rows={3} spellCheck={false} placeholder="KTCZ1:…"
          value={input} disabled={busy} onChange={e => { fileGeneration.current++; setFileError(''); setResult(null); setInput(e.target.value); }} />
      </label>
      <div className="zd-actions">
        <input ref={fileInput} type="file" className="hidden" accept=".ktcz,.json,application/json" aria-label="上传配置文件"
          onChange={e => { const file = e.currentTarget.files?.[0]; e.currentTarget.value = ''; void loadFile(file); }} />
        <button type="button" className="zd-btn" disabled={busy} onClick={() => fileInput.current?.click()}><FileUp />选择 .ktcz / .json 文件</button>
        {source && result?.source !== source && <span className="zd-note" role="status">正在解析…</span>}
      </div>
      {(fileError || (result?.source === source && result.error)) && <p className="zd-notice" role="alert">{fileError || result?.error}</p>}
      {parsed && <>
        <div className="zd-between"><strong style={{ fontSize: 14, fontWeight: 650 }}>{parsed.name}</strong>
          {parsed.gameTag && <span className="zd-tag blue">{parsed.gameTag}</span>}</div>
        <div className="zd-boxed"><ProfileDiff settings={parsed.settings} /></div>
        <label className="zd-field">保存到配置库并绑定槽位<SlotSelect value={slot} onChange={setSlot} disabled={busy} /></label>
        {occupying && <p className="zd-notice">保存后，{slotName(slot)} 将由「{occupying.name}」换绑至「{parsed.name}」。</p>}
      </>}
    </div>
    <footer className="zd-dialog-foot">
      <button type="button" className="zd-btn" disabled={busy || !parsed || !features || !monitor?.connected || !monitor.ddcAvailable} onClick={() => {
        if (parsed) void run('实时预览', async () => { await startPreview(parsed.settings, parsed.name, { ...parsed, slot }); onClose(); });
      }}><Eye />实时预览</button>
      <button type="button" className="zd-btn zd-primary" disabled={busy || !parsed} onClick={() => {
        if (parsed) void run('导入配置', async () => { if (await saveProfile({ ...parsed, slot })) onClose(); });
      }}><Download />直接导入并保存</button>
    </footer>
  </PanelDialog>;
}

export function ImportShareModal() {
  const { importModalOpen, setImportModalOpen } = useMonitor();
  return importModalOpen ? <ImportDialog onClose={() => setImportModalOpen(false)} /> : null;
}
