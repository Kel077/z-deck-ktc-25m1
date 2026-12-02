import { useState, type KeyboardEvent } from 'react';
import { Keyboard, Save, X } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import type { HotkeyAction, HotkeyBinding } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { Switch } from '../components/controls/SwitchRow';
import { HudPreviewWidget } from '../components/widgets/HudPreviewWidget';
import { PageHeading, usePanelAction } from '../components/widgets/PanelUI';

const actions: Record<HotkeyAction, string> = {
  apply_gamer1: '应用 GAMER 1', apply_gamer2: '应用 GAMER 2', apply_gamer3: '应用 GAMER 3',
  cycle_gamer_slots: '循环切换槽位', brightness_up: '调高亮度', brightness_down: '调低亮度',
  black_eq_up: '增加暗部平衡', black_eq_down: '降低暗部平衡', toggle_mprt: '切换 MPRT (低亮插黑)',
  toggle_window: '显示 / 隐藏主窗口', sync_now: '立即同步 OSD',
};
const actionKeys = Object.keys(actions) as HotkeyAction[];
const keyNames: Record<string, string> = { ArrowUp: 'Up', ArrowDown: 'Down', ArrowLeft: 'Left', ArrowRight: 'Right', ' ': 'Space' };

function accelerator(e: KeyboardEvent<HTMLInputElement>) {
  const mods = [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win'].filter(Boolean);
  if (!mods.length) return null;
  const physical = /^(?:Key([A-Z])|Digit([0-9]))$/.exec(e.code);
  const key = physical?.[1] ?? physical?.[2] ?? keyNames[e.key] ??
    (/^(?:[A-Za-z0-9]|F(?:[1-9]|1[0-9]|2[0-4])|Tab|Home|End|PageUp|PageDown|Insert|Delete|Enter)$/i.test(e.key) ? e.key : '');
  if (!key) return null;
  return [...mods, key.length === 1 ? key.toUpperCase() : key].join('+');
}

export function HotkeysPage() {
  const { hotkeys, updateHotkeys } = useMonitor();
  const [edits, setEdits] = useState<Partial<Record<HotkeyAction, HotkeyBinding>>>({});
  const [recording, setRecording] = useState<HotkeyAction | null>(null);
  const [conflicts, setConflicts] = useState<Array<{ action: string; reason: string }>>([]);
  const { busy, run } = usePanelAction();
  const bindings = actionKeys.map(action => edits[action] ?? hotkeys.find(h => h.action === action) ?? { action, accelerator: '', enabled: false });
  function edit(binding: HotkeyBinding, patch: Partial<Pick<HotkeyBinding, 'accelerator' | 'enabled'>>) {
    setEdits(prev => ({ ...prev, [binding.action]: { ...binding, ...patch } }));
    setConflicts(prev => prev.filter(c => c.action !== binding.action));
  }
  function record(e: KeyboardEvent<HTMLInputElement>, binding: HotkeyBinding) {
    if (e.key === 'Tab' && !e.ctrlKey && !e.altKey && !e.metaKey) return;
    e.preventDefault(); e.stopPropagation();
    if (e.repeat || e.nativeEvent.isComposing) return;
    if (e.key === 'Escape') { e.currentTarget.blur(); return; }
    if (['Backspace', 'Delete'].includes(e.key) && !e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey) {
      edit(binding, { accelerator: '', enabled: false }); e.currentTarget.blur(); return;
    }
    const combo = accelerator(e);
    if (combo) { edit(binding, { accelerator: combo, enabled: true }); e.currentTarget.blur(); }
  }
  const dirty = Object.keys(edits).length > 0;
  return <div className="zd-page">
    <PageHeading title="全局快捷键" english="Hotkeys & HUD · 游戏内无需切屏即可调校">
      <span className="zd-tag blue"><Keyboard />{bindings.filter(b => b.enabled).length} / {actionKeys.length} 启用</span>
    </PageHeading>
    <div className="zd-columns">
      <Card title="Win32 全局快捷键" caption="Global Hotkeys">
        <p className="zd-pad zd-note" style={{ paddingTop: 6 }}>点击组合键录制框，按下 Ctrl+Alt 与数字、字母或方向键。Esc 退出录制，Backspace 清除。</p>
        <div style={{ overflowX: 'auto' }}><table className="zd-table zd-hotkeys">
          <thead><tr><th>动作</th><th>组合键</th><th>启用</th><th>清除</th></tr></thead>
          <tbody>{bindings.map(binding => <tr key={binding.action}>
            <td>{actions[binding.action]}</td>
            <td><input readOnly className={'zd-input zd-record' + (recording === binding.action ? ' recording' : '')}
              aria-label={'录制 ' + actions[binding.action]} placeholder={recording === binding.action ? '请按组合键…' : '未绑定'}
              value={recording === binding.action ? '' : binding.accelerator}
              onFocus={() => setRecording(binding.action)} onBlur={() => setRecording(null)} disabled={busy}
              onKeyDown={e => record(e, binding)} /></td>
            <td><Switch size="sm" tone="green" label={'启用 ' + actions[binding.action]} checked={binding.enabled}
              disabled={busy || !binding.accelerator} onChange={() => edit(binding, { enabled: !binding.enabled })} /></td>
            <td><button type="button" className="zd-btn zd-small zd-icon zd-plain" title="清除组合键" aria-label={'清除 ' + actions[binding.action]}
              disabled={busy || !binding.accelerator} onClick={() => edit(binding, { accelerator: '', enabled: false })}><X /></button></td>
          </tr>)}</tbody>
        </table></div>
        {conflicts.length > 0 && <div className="zd-pad"><div className="zd-notice" role="alert"><strong>Win32 注册冲突</strong>
          <ul>{conflicts.map(c => <li key={c.action}>{actions[c.action as HotkeyAction] ?? c.action} · {c.reason}</li>)}</ul></div></div>}
        <div className="zd-pad zd-between"><span className={'zd-note' + (dirty ? ' zd-warn' : '')}>{dirty ? '有未保存的修改' : '快捷键设置已载入'}</span>
          <button type="button" className="zd-btn zd-primary" disabled={busy || !dirty} onClick={() => void run('保存快捷键', async () => {
            const report = await updateHotkeys(bindings); setConflicts(report); setEdits({});
          })}><Save />{busy ? '正在注册…' : '保存快捷键'}</button></div>
      </Card>
      <HudPreviewWidget />
    </div>
  </div>;
}
