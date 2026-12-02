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
  const { busy, run, error } = usePanelAction();
  const occupying = slot && profiles.find(p => p.slot === slot && p.id !== targetId);
  function selectTarget(id: string) {
    const profile = profiles.find(p => p.id === id);
    setTargetId(id); setName(profile?.name ?? ''); setTag(profile?.gameTag ?? ''); setSlot(profile?.slot ?? initialSlot);
  }
  return <PanelDialog title="抓取当前硬件配置" english="Capture Profile" onClose={onClose} busy={busy} error={error}>
    <form onSubmit={e => {
      e.preventDefault();
      if (!name.trim() || !monitor?.connected || !monitor.ddcAvailable) return;
      void run('抓取配置', async () => {
        const saved = await captureCurrentProfile({ name: name.trim(), gameTag: tag.trim(), slot, overwriteProfileId: targetId || undefined });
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
          <label className="zd-field">绑定槽位<SlotSelect value={slot} onChange={setSlot} /></label></div>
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
