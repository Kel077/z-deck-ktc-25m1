import { Check, Eye, RotateCcw, Save } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';
import { usePanelAction } from '../widgets/PanelUI';

/** XL Setting to Share style live preview: hardware is showing an unsaved profile. */
export function PreviewBanner() {
  const { preview, saveProfile, commitPreview, revertPreview, setCaptureModalOpen } = useMonitor();
  const { busy, run } = usePanelAction();
  if (!preview.active) return null;

  async function saveDraft() {
    if (preview.profileDraft) {
      await saveProfile(preview.profileDraft);
      await commitPreview();
    } else {
      setCaptureModalOpen(true);
    }
  }

  return <div className="zd-banner" role="status">
    <div className="zd-banner-text">
      <Eye size={15} className="shrink-0" />
      <span className="truncate">正在实时预览配置 <strong>「{preview.label}」</strong>（尚未提交，可保存、保留或一键还原）</span>
    </div>
    <div className="zd-actions shrink-0">
      <button type="button" className="zd-btn zd-small zd-primary" disabled={busy} onClick={() => void run('保存预览配置', saveDraft)}><Save />保存为配置</button>
      <button type="button" className="zd-btn zd-small" disabled={busy} onClick={() => void run('保留当前画面', commitPreview)}><Check />保留当前</button>
      <button type="button" className="zd-btn zd-small" disabled={busy} onClick={() => void run('还原原始设置', revertPreview)}><RotateCcw />撤销并还原</button>
    </div>
  </div>;
}
