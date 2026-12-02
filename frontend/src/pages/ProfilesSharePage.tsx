import { useEffect, useRef, useState } from 'react';
import { Camera, Check, Copy, Download, Eye, FileDown, Link2Off, Pencil, Play, RotateCcw, Share2, Trash2 } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import type { DisplayProfile, ProfileSlot, ProfileSnapshot } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { CaptureProfileDialog } from '../components/widgets/CaptureProfileModal';
import { GAMER_SLOTS, PageHeading, PanelDialog, SlotSelect, slotName, usePanelAction } from '../components/widgets/PanelUI';
import { ProfileDiff, ProfileMetrics } from '../components/widgets/ProfileDiff';

function EngineBadges({ settings: s }: { settings: ProfileSnapshot }) {
  const black = [s.blackLevelRed, s.blackLevelGreen, s.blackLevelBlue];
  const lut = s.gpuLut;
  const badges = [
    s.desktopMhc2Srgb && ['MHC2 sRGB', 'Windows 色域矩阵与 sRGB 暗阶校正'],
    s.gpuVibrance != null && s.gpuVibrance !== 50 && [`DVC ${s.gpuVibrance}`, 'NVIDIA Digital Vibrance（中性 50）'],
    lut?.enabled && (lut.shadowLift || lut.contrastCurve || (lut.gamma ?? 1) !== 1) &&
      ['GPU LUT', `暗部 +${lut.shadowLift ?? 0} · S ${lut.contrastCurve ?? 0} · γ ${lut.gamma ?? 1}`],
    black.some(value => value != null && value !== 50) && ['黑电平', 'R / G / B  ' + black.map(value => value ?? '—').join(' / ')],
  ].filter((badge): badge is string[] => Array.isArray(badge));
  if (!badges.length) return null;
  return <div className="zd-engine-badges" aria-label="已启用的实验引擎">{badges.map(([label, hint]) =>
    <span key={label} title={hint}>{label}</span>)}</div>;
}

function ExportPanel({ profile }: { profile: DisplayProfile }) {
  const { exportProfileCode, pushToast } = useMonitor();
  const [data, setData] = useState<Awaited<ReturnType<typeof exportProfileCode>> | null>(null);
  const [error, setError] = useState('');
  const [attempt, setAttempt] = useState(0);
  const [copied, setCopied] = useState(false);
  const field = useRef<HTMLTextAreaElement>(null);
  useEffect(() => {
    let current = true;
    setData(null); setError(''); setCopied(false);
    exportProfileCode(profile.id).then(value => { if (current) setData(value); })
      .catch(reason => { if (current) setError(String(reason)); });
    return () => { current = false; };
  }, [profile.id, profile.updatedAt, exportProfileCode, attempt]);
  async function copy() {
    if (!data) return;
    field.current?.select();
    try {
      if (navigator.clipboard?.writeText) await navigator.clipboard.writeText(data.shareCode);
      else if (!document.execCommand('copy')) throw new Error('Clipboard unavailable');
      setCopied(true);
    } catch {
      field.current?.focus(); field.current?.select();
      pushToast({ tone: 'warn', title: '未获得剪贴板权限', detail: '分享码已选中，可按 Ctrl+C 复制。' });
    }
  }
  function download() {
    if (!data) return;
    const url = URL.createObjectURL(new Blob([data.json], { type: 'application/json;charset=utf-8' }));
    const link = document.createElement('a');
    link.href = url; link.download = data.filename; document.body.appendChild(link); link.click(); link.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
  return <Card title="导出分享" caption="Export Profile">
    <div className="zd-pad zd-form">
      <label className="zd-field">{profile.name}
        <textarea className="zd-input zd-mono" aria-label="配置分享短码" readOnly rows={2} ref={field}
          value={data?.shareCode ?? ''} placeholder={error ? '分享码生成失败' : '正在生成分享码…'} onFocus={e => e.target.select()} /></label>
      {error && <div className="zd-notice zd-between"><span>{error}</span><button type="button" className="zd-btn zd-small" onClick={() => setAttempt(attempt + 1)}>重试</button></div>}
      <div className="zd-actions"><button type="button" className="zd-btn zd-primary" disabled={!data} onClick={() => void copy()}>
        {copied ? <Check /> : <Copy />}{copied ? '已复制' : '复制分享码'}</button>
        <button type="button" className="zd-btn" disabled={!data} onClick={download}><FileDown />下载 .ktcz</button></div>
    </div>
  </Card>;
}

function EditProfileMetaDialog({ profile, onClose }: { profile: DisplayProfile; onClose: () => void }) {
  const { saveProfile, features } = useMonitor();
  const [name, setName] = useState(profile.name);
  const [gameTag, setGameTag] = useState(profile.gameTag ?? '');
  const [description, setDescription] = useState(profile.description ?? '');
  const [includeMode, setIncludeMode] = useState(profile.settings.displayMode !== undefined);
  const [includeAspectVrr, setIncludeAspectVrr] = useState(
    profile.settings.aspectRatio !== undefined || profile.settings.adaptiveSync !== undefined
  );
  const { busy, run, error } = usePanelAction();

  return <PanelDialog title="编辑配置信息" english="Edit Profile Details" onClose={onClose} busy={busy} error={error}>
    <form onSubmit={e => {
      e.preventDefault();
      if (!name.trim()) return;
      void run('更新配置信息', async () => {
        const nextSettings = { ...profile.settings };
        if (includeMode) {
          if (nextSettings.displayMode === undefined) {
            nextSettings.displayMode = profile.slot ? Number(profile.slot.slice(-1)) : (features?.displayMode ?? 1);
          }
        } else {
          delete nextSettings.displayMode;
        }
        if (includeAspectVrr) {
          if (nextSettings.aspectRatio === undefined && features) nextSettings.aspectRatio = features.aspectRatio;
          if (nextSettings.adaptiveSync === undefined && features) nextSettings.adaptiveSync = features.adaptiveSync;
        } else {
          delete nextSettings.aspectRatio;
          delete nextSettings.adaptiveSync;
        }
        await saveProfile({
          ...profile,
          name: name.trim(),
          gameTag: gameTag.trim() || undefined,
          description: description.trim() || undefined,
          settings: nextSettings,
        });
        onClose();
      });
    }}>
      <div className="zd-dialog-body zd-form">
        <label className="zd-field">配置名称
          <input className="zd-input" autoFocus required value={name} onChange={e => setName(e.target.value)} />
        </label>
        <label className="zd-field">游戏标签（可选）
          <input className="zd-input" value={gameTag} placeholder="CS2 / VALORANT / Desktop" onChange={e => setGameTag(e.target.value)} />
        </label>
        <label className="zd-field">配置说明（可选）
          <textarea className="zd-input" rows={3} value={description} placeholder="记录调校特点、适用地图或亮度建议" onChange={e => setDescription(e.target.value)} />
        </label>
        <div className="zd-capture-opts">
          <label className="zd-check">
            <input type="checkbox" checked={includeMode} onChange={e => setIncludeMode(e.target.checked)} />
            <span>应用时切换硬件情景模式 (<code className="zd-vcp">0xDC</code>){!profile.slot && ' · 桌面配置建议关闭'}</span>
          </label>
          <label className="zd-check">
            <input type="checkbox" checked={includeAspectVrr} onChange={e => setIncludeAspectVrr(e.target.checked)} />
            <span>应用时同步画面比例与 Adaptive-Sync (VRR)</span>
          </label>
        </div>
      </div>
      <footer className="zd-dialog-foot">
        <button type="button" className="zd-btn" disabled={busy} onClick={onClose}>取消</button>
        <button className="zd-btn zd-primary" disabled={busy || !name.trim()}>保存修改</button>
      </footer>
    </form>
  </PanelDialog>;
}

export function ProfilesSharePage() {
  const { profiles, activeProfileId, applyProfile, applySlot, assignProfileSlot, startPreview, deleteProfile,
    resetBuiltInProfile, setCaptureModalOpen, setImportModalOpen, monitor } = useMonitor();
  const [selectedId, setSelectedId] = useState(activeProfileId);
  const [capture, setCapture] = useState<{ slot: ProfileSlot; profile?: DisplayProfile } | null>(null);
  const [editing, setEditing] = useState<DisplayProfile | null>(null);
  const [deleting, setDeleting] = useState<DisplayProfile | null>(null);
  const [restoring, setRestoring] = useState<DisplayProfile | null>(null);
  const { busy, run } = usePanelAction();
  const exportArea = useRef<HTMLDivElement>(null);
  const selected = profiles.find(p => p.id === selectedId) ?? profiles[0];
  const offline = !monitor?.connected || !monitor.ddcAvailable;
  function showExport(id: string) {
    setSelectedId(id);
    requestAnimationFrame(() => {
      exportArea.current?.scrollIntoView({ block: 'nearest' });
      exportArea.current?.querySelector('textarea')?.focus({ preventScroll: true });
    });
  }
  return <div className="zd-page">
    <PageHeading title="配置与分享" english="Setting to Share · 槽位、配置库与分享码">
      <button type="button" className="zd-btn zd-small" onClick={() => setCaptureModalOpen(true)}><Camera />新建抓取</button>
      <button type="button" className="zd-btn zd-small zd-primary" onClick={() => setImportModalOpen(true)}><Download />导入分享码</button>
    </PageHeading>
    <div className="zd-slot-cards">
      {GAMER_SLOTS.map(slot => {
        const profile = profiles.find(p => p.slot === slot);
        const active = !!profile && profile.id === activeProfileId;
        return <section className={'zd-card zd-slot-card' + (active ? ' active' : '')} key={slot} aria-label={slotName(slot)}>
          <div className="zd-between"><h2 className="zd-slot-title">{slotName(slot)}</h2>
            {active ? <span className="zd-tag blue">已激活</span> : <span className="zd-eyebrow">玩{slot.slice(-1)}</span>}</div>
          {profile ? <>
            <div className="zd-actions"><button type="button" className="zd-profile-title" onClick={() => setSelectedId(profile.id)}>{profile.name}</button>
              {profile.gameTag && <span className="zd-tag subtle">{profile.gameTag}</span>}</div>
            <ProfileMetrics settings={profile.settings} />
            <div className="zd-actions" style={{ gap: 6 }}>
              <button type="button" className="zd-btn zd-small" disabled={busy || offline} onClick={() => { setSelectedId(profile.id); void run('应用槽位', () => applySlot(slot)); }}><Play />应用</button>
              <button type="button" className="zd-btn zd-small" disabled={offline} onClick={() => setCapture({ slot, profile })}><Camera />覆盖更新</button>
              <button type="button" className="zd-btn zd-small zd-icon ml-auto" aria-label={slotName(slot) + ' 导出分享码'} title="导出分享码" onClick={() => showExport(profile.id)}><Share2 /></button>
              <button type="button" className="zd-btn zd-small zd-icon" aria-label={'解绑 ' + slotName(slot)} title="解绑槽位" disabled={busy}
                onClick={() => void run('解绑槽位', () => assignProfileSlot(profile.id, null))}><Link2Off /></button>
            </div>
          </> : <div className="zd-form"><p className="zd-note">此槽位尚未绑定配置</p>
            <button type="button" className="zd-btn" disabled={offline} onClick={() => setCapture({ slot })}><Camera />抓取当前到此槽位</button></div>}
        </section>;
      })}
    </div>
    <div className="zd-columns even">
      <Card title="全部配置" caption="Profile Library" right={<span className="zd-tag subtle tnum">{profiles.length}</span>}>
        {!profiles.length && <p className="zd-empty">抓取当前硬件或导入分享码以创建配置。</p>}
        {profiles.map(profile => <article key={profile.id} className={'zd-list-item' + (selected?.id === profile.id ? ' selected' : '')}>
          <div className="zd-between"><button type="button" className="zd-profile-title" aria-pressed={selected?.id === profile.id} onClick={() => setSelectedId(profile.id)}>{profile.name}</button>
            <div className="zd-actions shrink-0" style={{ gap: 4 }}>
              {profile.slot && <span className="zd-tag blue">{slotName(profile.slot)}</span>}
              {profile.isBuiltIn && <span className="zd-tag subtle">内置</span>}
              {profile.isBuiltIn && profile.userModified && <span className="zd-tag orange">已微调</span>}
            </div></div>
          <EngineBadges settings={profile.settings} />
          {profile.description && <p className="zd-note">{profile.description}</p>}
          <div className="zd-actions" style={{ gap: 6 }}>
            <button type="button" className="zd-btn zd-small" disabled={busy || offline} onClick={() => { setSelectedId(profile.id); void run('应用配置', () => applyProfile(profile.id)); }}><Play />应用</button>
            <button type="button" className="zd-btn zd-small" disabled={busy || offline} onClick={() => {
              setSelectedId(profile.id); void run('实时预览', () => startPreview(profile.settings, profile.name, profile));
            }}><Eye />预览</button>
            <div className="zd-list-slot"><SlotSelect value={profile.slot} label={profile.name + ' 绑定槽位'} disabled={busy}
              onChange={slot => void run('绑定槽位', () => assignProfileSlot(profile.id, slot))} /></div>
            <button type="button" className="zd-btn zd-small zd-icon ml-auto" aria-label={'编辑 ' + profile.name} title="编辑名称与说明"
              onClick={() => setEditing(profile)}><Pencil /></button>
            <button type="button" className="zd-btn zd-small zd-icon" aria-label={'导出 ' + profile.name} title="导出分享码" onClick={() => showExport(profile.id)}><Share2 /></button>
            {profile.isBuiltIn && profile.userModified && <button type="button" className="zd-btn zd-small zd-icon" aria-label={'恢复默认 ' + profile.name} title="恢复内置默认参数"
              onClick={() => setRestoring(profile)}><RotateCcw /></button>}
            {!profile.isBuiltIn && <button type="button" className="zd-btn zd-small zd-icon zd-danger" aria-label={'删除 ' + profile.name} title="删除配置"
              onClick={() => setDeleting(profile)}><Trash2 /></button>}
          </div>
        </article>)}
      </Card>
      {selected && <div className="zd-stack">
        <Card title="参数对比" caption="Parameter Diff">
          <div className="zd-pad">
            <div className="zd-between">
              <span className="zd-eyebrow">目标配置</span>
              <span className="zd-tag subtle">{selected.settings.displayMode !== undefined ? `切至模式 #${selected.settings.displayMode}` : '不切硬件模式'}</span>
            </div>
            <div className="zd-hero-name">{selected.name}</div>
          </div>
          <ProfileDiff settings={selected.settings} />
        </Card>
        <div ref={exportArea}><ExportPanel key={selected.id} profile={selected} /></div>
      </div>}
    </div>
    {capture && <CaptureProfileDialog initialSlot={capture.slot} overwrite={capture.profile} onClose={() => setCapture(null)} />}
    {editing && <EditProfileMetaDialog profile={editing} onClose={() => setEditing(null)} />}
    {restoring && <PanelDialog title="恢复官方默认参数" english="Reset Built-in Preset" onClose={() => setRestoring(null)} busy={busy}>
      <p className="zd-dialog-body zd-note">确认将「{restoring.name}」的参数与说明恢复为 Z-Deck 官方默认值？（保留当前绑定的槽位）</p>
      <footer className="zd-dialog-foot"><button type="button" className="zd-btn" disabled={busy} onClick={() => setRestoring(null)}>取消</button>
        <button type="button" className="zd-btn zd-primary" disabled={busy} onClick={() => void run('恢复默认', async () => {
          await resetBuiltInProfile(restoring.id); setRestoring(null);
        })}>确认恢复</button></footer>
    </PanelDialog>}
    {deleting && <PanelDialog title="删除配置" english="Profile Library" onClose={() => setDeleting(null)} busy={busy}>
      <p className="zd-dialog-body zd-note">确认从配置库删除「{deleting.name}」？此操作无法撤销。</p>
      <footer className="zd-dialog-foot"><button type="button" className="zd-btn" disabled={busy} onClick={() => setDeleting(null)}>取消</button>
        <button type="button" className="zd-btn zd-destructive" disabled={busy} onClick={() => void run('删除配置', async () => {
          await deleteProfile(deleting.id); setDeleting(null);
        })}>确认删除</button></footer>
    </PanelDialog>}
  </div>;
}
