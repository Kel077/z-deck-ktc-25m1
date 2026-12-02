import { useRef, useState } from 'react';
import { AppWindow, ArrowRight, Pencil, Plus, ScanLine, Trash2 } from 'lucide-react';
import { getBridge } from '../bridge/bridge';
import { useMonitor } from '../store/MonitorContext';
import type { AutoGameRule, RunningAppInfo } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { Switch, SwitchRow } from '../components/controls/SwitchRow';
import { HardwareUnavailable, PageHeading, usePanelAction } from '../components/widgets/PanelUI';

const games = [
  ['cs2.exe', 'Counter-Strike 2'], ['VALORANT-Win64-Shipping.exe', 'VALORANT'],
  ['r5apex.exe', 'Apex Legends'], ['Overwatch.exe', 'Overwatch'],
];
const RULE_MODE_OPTIONS = [
  { key: '', label: '不切换分辨率 / 刷新率', w: null, h: null, hz: null, stretch: false },
  { key: '1920x1080@400', label: '1920×1080 @ 400 Hz（原生 16:9）', w: 1920, h: 1080, hz: 400, stretch: false },
  { key: '1280x960@400s', label: '1280×960 @ 400 Hz（4:3 GPU 拉伸零黑屏）', w: 1280, h: 960, hz: 400, stretch: true },
  { key: '1440x1080@400s', label: '1440×1080 @ 400 Hz（4:3 高清 GPU 拉伸）', w: 1440, h: 1080, hz: 400, stretch: true },
  { key: '1152x864@400s', label: '1152×864 @ 400 Hz（4:3 GPU 拉伸）', w: 1152, h: 864, hz: 400, stretch: true },
  { key: '1280x1024@400s', label: '1280×1024 @ 400 Hz（5:4 GPU 拉伸）', w: 1280, h: 1024, hz: 400, stretch: true },
] as const;

type RuleFields = Pick<AutoGameRule, 'processName' | 'displayName' | 'profileId' | 'executablePath' | 'targetWidth' | 'targetHeight' | 'targetRefreshHz' | 'gpuStretched'>;

function modeKeyOf(r: Pick<AutoGameRule, 'targetWidth' | 'targetHeight' | 'targetRefreshHz' | 'gpuStretched'>): string {
  if (!r.targetWidth || !r.targetHeight || !r.targetRefreshHz) return '';
  return `${r.targetWidth}x${r.targetHeight}@${r.targetRefreshHz}${r.gpuStretched ? 's' : ''}`;
}

export function AutoGameModePage() {
  const { preferences, profiles, activeProfileId, autoGameRules, currentMatchedProcess, setAutoGameEnabled, saveAutoGameRule, deleteAutoGameRule } = useMonitor();
  const [editingId, setEditingId] = useState<string | null>(null);
  const [fields, setFields] = useState<RuleFields>({ processName: '', displayName: '', profileId: profiles[0]?.id ?? '' });
  const [apps, setApps] = useState<RunningAppInfo[] | null>(null);
  const [error, setError] = useState('');
  const formInput = useRef<HTMLInputElement>(null);
  const { busy, run } = usePanelAction();
  const scanner = usePanelAction();
  if (!preferences) return <HardwareUnavailable />;
  const editing = autoGameRules.find(r => r.id === editingId);
  const profileId = profiles.some(p => p.id === fields.profileId) ? fields.profileId : profiles[0]?.id ?? '';
  const desktopProfile = profiles.find(profile => profile.id === preferences.defaultDesktopProfileId);
  const desktopId = desktopProfile?.id ?? null;
  function resetForm() {
    setEditingId(null); setFields({ processName: '', displayName: '', profileId }); setError('');
  }
  function editRule(rule: AutoGameRule) {
    setEditingId(rule.id);
    setFields({
      processName: rule.processName,
      displayName: rule.displayName,
      executablePath: rule.executablePath,
      profileId: rule.profileId,
      targetWidth: rule.targetWidth ?? null,
      targetHeight: rule.targetHeight ?? null,
      targetRefreshHz: rule.targetRefreshHz ?? null,
      gpuStretched: Boolean(rule.gpuStretched),
    });
    setError(''); formInput.current?.focus();
  }
  function save(draft: RuleFields, existing?: AutoGameRule) {
    const processName = draft.processName.trim();
    if (!/^[^\\/<>:"|?*]+\.exe$/i.test(processName)) { setError('请输入 .exe 进程文件名，例如 cs2.exe。'); return; }
    if (!draft.profileId) { setError('请选择目标配置。'); return; }
    const displayName = draft.displayName.trim() || games.find(([exe]) => exe.toLowerCase() === processName.toLowerCase())?.[1] || processName.slice(0, -4);
    void run('保存规则', async () => {
      await saveAutoGameRule({ ...draft, id: existing?.id ?? ('rule-' + (crypto.randomUUID?.() ?? Date.now())),
        processName, displayName, enabled: existing?.enabled ?? true });
      resetForm();
    });
  }
  const status = preferences.autoGameModeEnabled
    ? (currentMatchedProcess ?? (desktopProfile && activeProfileId === desktopProfile.id ? `桌面生效 · ${desktopProfile.name}` : '待命 · 桌面模式'))
    : '监听已关闭';
  return <div className="zd-page">
    <PageHeading title="游戏跟随" english="Auto Game Mode · 前台游戏自动切换配置">
      <span className={'zd-tag ' + (preferences.autoGameModeEnabled ? 'green' : 'subtle')}><AppWindow />{status}</span>
    </PageHeading>
    <div className="zd-stack">
      <Card title="前台窗口监听" caption="Foreground Hook">
        <div className="zd-auto-master">
          <SwitchRow label="启用游戏跟随" subLabel="WinEventHook" tone="green" checked={preferences.autoGameModeEnabled} disabled={busy}
            hint="由 Windows 前台窗口事件触发，零轮询切换游戏配置。"
            onChange={enabled => void run('更新游戏跟随', () => setAutoGameEnabled(enabled, desktopId))} />
          <label className="zd-field zd-pad">离开游戏后自动恢复的桌面配置
            <select className="zd-input zd-select" disabled={busy} value={desktopId ?? ''}
              onChange={e => { const id = e.target.value || null; void run('更新桌面配置', () => setAutoGameEnabled(preferences.autoGameModeEnabled, id)); }}>
              <option value="">保持离开游戏时的设置</option>{profiles.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
            </select>
          </label>
        </div>
      </Card>
      <div className="zd-columns">
        <Card title="游戏匹配规则" caption="Game Rules" right={<span className="zd-tag subtle tnum">{autoGameRules.length}</span>}>
          {!autoGameRules.length && <p className="zd-empty">尚无规则，扫描窗口或输入进程名添加。</p>}
          {autoGameRules.map(rule => <article key={rule.id} className={'zd-list-item' + (rule.id === editingId ? ' selected' : '')}>
            <div className="zd-between">
              <div className="min-w-0"><strong style={{ fontSize: 13.5, fontWeight: 600 }}>{rule.displayName}</strong>
                <div className="zd-rule-proc" title={rule.executablePath}>{rule.processName}</div></div>
              <Switch size="sm" tone="green" checked={rule.enabled} label={rule.displayName + ' 规则启用'} disabled={busy}
                onChange={() => void run('更新规则', () => saveAutoGameRule({ ...rule, enabled: !rule.enabled }))} />
            </div>
            <div className="zd-between">
              <span className="zd-rule-target min-w-0">
                <ArrowRight size={12} />
                <span className="truncate">{profiles.find(p => p.id === rule.profileId)?.name ?? '目标配置已移除'}</span>
                {rule.targetWidth && rule.targetHeight && (
                  <span className="zd-tag blue" style={{ fontSize: 10, marginLeft: 4 }}>
                    {rule.targetWidth}×{rule.targetHeight}@{rule.targetRefreshHz ?? 400}{rule.gpuStretched ? ' GPU拉伸' : ''}
                  </span>
                )}
              </span>
              <div className="zd-actions shrink-0" style={{ gap: 4 }}>
                <button type="button" className="zd-btn zd-small zd-icon" title="编辑规则" aria-label={'编辑 ' + rule.displayName} onClick={() => editRule(rule)}><Pencil /></button>
                <button type="button" className="zd-btn zd-small zd-icon zd-danger" title="删除规则" aria-label={'删除 ' + rule.displayName} disabled={busy} onClick={() => void run('删除规则', async () => {
                  await deleteAutoGameRule(rule.id); if (editingId === rule.id) resetForm();
                })}><Trash2 /></button>
              </div>
            </div>
          </article>)}
        </Card>
        <Card title={editing ? '编辑游戏规则' : '快速添加规则'} caption={editing ? 'Edit Rule' : 'Add Rule'}>
          <form className="zd-pad zd-form" onSubmit={e => { e.preventDefault(); save({ ...fields, profileId }, editing); }}>
            <button type="button" className="zd-btn" disabled={scanner.busy} onClick={() => void scanner.run('扫描运行窗口', async () => {
              const result = await getBridge().invoke<{ apps: RunningAppInfo[] }>('autogame.listRunningApps');
              setApps(result.apps);
            })}><ScanLine className={scanner.busy ? 'zd-spin' : undefined} />{scanner.busy ? '正在扫描…' : '扫描运行中的窗口 / 游戏'}</button>
            {apps && <div className="zd-apps">
              {!apps.length && <p className="zd-note">当前未发现可见窗口，可手动输入进程名。</p>}
              {apps.map((app, i) => {
                const existing = autoGameRules.find(r => r.processName.toLowerCase() === app.processName.toLowerCase()
                  && (!r.executablePath || r.executablePath.toLowerCase() === app.executablePath?.toLowerCase()));
                return <div className="zd-between" key={app.processName + i}>
                  <button type="button" className="min-w-0" style={{ textAlign: 'left' }} title={app.executablePath} onClick={() => {
                    setFields({ processName: app.processName, displayName: app.windowTitle, executablePath: app.executablePath, profileId }); setError('');
                  }}><span className="zd-app-name truncate">{app.windowTitle || app.processName}</span><span className="zd-app-proc truncate">{app.processName}</span></button>
                  <button type="button" className="zd-btn zd-small" disabled={busy || !profileId}
                    onClick={() => existing ? editRule(existing) : save({ processName: app.processName, displayName: app.windowTitle, executablePath: app.executablePath, profileId })}>
                    {existing ? '编辑' : '添加'}</button></div>;
              })}
            </div>}
            <label className="zd-field">目标 Profile<select className="zd-input zd-select" value={profileId}
              onChange={e => setFields({ ...fields, profileId: e.target.value })}>
              {!profiles.length && <option value="">请先创建配置</option>}
              {profiles.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
            <label className="zd-field">进程文件名<input ref={formInput} className="zd-input zd-mono" list="zd-game-examples" required
              value={fields.processName} placeholder="cs2.exe" onChange={e => setFields({ ...fields, processName: e.target.value, executablePath: undefined })} /></label>
            <datalist id="zd-game-examples">{games.map(([exe, game]) => <option value={exe} key={exe}>{game}</option>)}</datalist>
            <label className="zd-field">游戏显示名<input className="zd-input" value={fields.displayName} placeholder="Counter-Strike 2"
              onChange={e => setFields({ ...fields, displayName: e.target.value })} /></label>
            <label className="zd-field">切入游戏时自动切换显示模式（可选）
              <select className="zd-input zd-select" value={modeKeyOf(fields)}
                onChange={e => {
                  const opt = RULE_MODE_OPTIONS.find(o => o.key === e.target.value) ?? RULE_MODE_OPTIONS[0];
                  setFields({ ...fields, targetWidth: opt.w, targetHeight: opt.h, targetRefreshHz: opt.hz, gpuStretched: opt.stretch });
                }}>
                {RULE_MODE_OPTIONS.map(o => <option key={o.key} value={o.key}>{o.label}</option>)}
              </select>
            </label>
            {fields.executablePath && <p className="zd-note break-all" style={{ fontSize: 11 }}>匹配路径 · {fields.executablePath}</p>}
            {error && <p className="zd-notice" role="alert">{error}</p>}
            <div className="zd-actions"><button className="zd-btn zd-primary" disabled={busy || !profileId}><Plus />{editing ? '保存修改' : '添加规则'}</button>
              {editing && <button type="button" className="zd-btn" onClick={resetForm}>取消编辑</button>}</div>
          </form>
        </Card>
      </div>
    </div>
  </div>;
}
