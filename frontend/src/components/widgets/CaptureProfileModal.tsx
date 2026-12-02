import { useState } from 'react';
import { Camera } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import { type DisplayProfile, type ProfileSlot } from '../../types/ipc';
import { PanelDialog, SlotSelect, slotName, usePanelAction } from './PanelUI';
import { ProfileMetrics } from './ProfileDiff';

export function CaptureProfileDialog({ onClose, initialSlot = null, overwrite }: {
  onClose: () => void; initialSlot?: ProfileSlot; overwrite?: DisplayProfile;
}) {
  const { features, monitor, profiles, captureCurrentProfile, assignProfileSlot } = useMonitor();
  const [targetId, setTargetId] = useState(overwrite?.id ?? '');
  const [name, setName] = useState(overwrite?.name ?? '');
  const [tag, setTag] = useState(overwrite?.gameTag ?? '');
  const [slot, setSlot] = useState<ProfileSlot>(overwrite?.slot ?? initialSlot);
  const initialHasMode = overwrite ? overwrite.settings.displayMode !== undefined : (initialSlot !== null);
  const initialHasAspectVrr = overwrite
    ? (overwrite.settings.aspectRatio !== undefined || overwrite.settings.adaptiveSync !== undefined)
    : (initialSlot !== null);
  const [includeDisplayMode, setIncludeDisplayMode] = useState(initialHasMode);
  const [includeAspectAndVrr, setIncludeAspectAndVrr] = useState(initialHasAspectVrr);
  const [includeGpuSettings, setIncludeGpuSettings] = useState(Boolean(overwrite?.settings.gpuVibrance !== undefined || overwrite?.settings.gpuLut));
  const { busy, run, error } = usePanelAction();
  const occupying = slot && profiles.find(p => p.slot === slot && p.id !== targetId);

  function selectTarget(id: string) {
    const profile = profiles.find(p => p.id === id);
    const nextSlot = profile?.slot ?? initialSlot;
    setTargetId(id);
    setName(profile?.name ?? '');
    setTag(profile?.gameTag ?? '');
    setSlot(nextSlot);
    setIncludeDisplayMode(profile ? profile.settings.displayMode !== undefined : nextSlot !== null);
    setIncludeAspectAndVrr(profile
      ? (profile.settings.aspectRatio !== undefined || profile.settings.adaptiveSync !== undefined)
      : nextSlot !== null);
  }

  function handleSlotChange(nextSlot: ProfileSlot) {
    setSlot(nextSlot);
    if (nextSlot !== null) setIncludeDisplayMode(true);
  }

  return <PanelDialog title="抓取当前硬件配置" english="Capture Profile" onClose={onClose} busy={busy} error={error}>
    <form onSubmit={e => {
      e.preventDefault();
      if (!name.trim() || !monitor?.connected || !monitor.ddcAvailable) return;
      void run('抓取配置', async () => {
        const saved = await captureCurrentProfile({
          name: name.trim(),
          gameTag: tag.trim(),
          slot,
          overwriteProfileId: targetId || undefined,
          includeDisplayMode,
          includeAspectAndVrr,
          includeGpuSettings,
        });
        if (!saved) return;
        if (saved.slot !== slot) await assignProfileSlot(saved.id, slot);
        onClose();
      });
    }}>
      <div className="zd-dialog-body zd-form">
        {features && <ProfileMetrics settings={features} />}
        <label className="zd-field">保存方式<select className="zd-input zd-select" value={targetId} onChange={e => selectTarget(e.target.value)}>
          <option value="">新建配置</option>{profiles.map(p => <option key={p.id} value={p.id}>覆盖 · {p.name}</option>)}
        </select></label>
        <label className="zd-field">配置名称<input className="zd-input" autoFocus required value={name} placeholder="例如 CS2 比赛配置" onChange={e => setName(e.target.value)} /></label>
        <div className="zd-form-pair"><label className="zd-field">游戏标签（可选）
          <input className="zd-input" value={tag} placeholder="CS2 / Desktop" onChange={e => setTag(e.target.value)} /></label>
          <label className="zd-field">绑定槽位<SlotSelect value={slot} onChange={handleSlotChange} /></label></div>
        <div className="zd-capture-opts">
          <label className="zd-check">
            <input type="checkbox" checked={includeDisplayMode} onChange={e => setIncludeDisplayMode(e.target.checked)} />
            <span>同时记录硬件情景模式 (<code className="zd-vcp">0xDC</code>){!slot && ' · 桌面日常建议不勾选'}</span>
          </label>
          <label className="zd-check">
            <input type="checkbox" checked={includeAspectAndVrr} onChange={e => setIncludeAspectAndVrr(e.target.checked)} />
            <span>同时记录画面比例与 Adaptive-Sync (VRR)</span>
          </label>
          <label className="zd-check">
            <input type="checkbox" checked={includeGpuSettings} onChange={e => setIncludeGpuSettings(e.target.checked)} />
            <span>同时记录当前 GPU 协同设置（数字振动 / LUT / 桌面 MHC2）</span>
          </label>
        </div>
        {occupying && <p className="zd-notice">{slotName(slot)} 当前绑定「{occupying.name}」，保存后将换绑到此配置。</p>}
      </div>
      <footer className="zd-dialog-foot"><button type="button" className="zd-btn" onClick={onClose} disabled={busy}>取消</button>
        <button className="zd-btn zd-primary" disabled={busy || !name.trim() || !features || !monitor?.connected || !monitor.ddcAvailable}>
          <Camera />{busy ? '正在抓取…' : targetId ? '确认覆盖配置' : '抓取并保存'}</button></footer>
    </form>
  </PanelDialog>;
}

export function CaptureProfileModal() {
  const { captureModalOpen, setCaptureModalOpen } = useMonitor();
  return captureModalOpen ? <CaptureProfileDialog onClose={() => setCaptureModalOpen(false)} /> : null;
}
