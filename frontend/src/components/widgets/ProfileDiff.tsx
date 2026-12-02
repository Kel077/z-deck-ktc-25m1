import { useState } from 'react';
import { useMonitor } from '../../store/MonitorContext';
import {
  ASPECT_RATIO_OPTIONS, COLOR_SPACE_OPTIONS, COLOR_TEMP_OPTIONS, DEFAULT_DISPLAY_MODE_LABELS,
  FEATURE_LABELS_ZH, FEATURE_VCP_HEX, GAMMA_OPTIONS, OVERDRIVE_OPTIONS, SIX_AXIS_META,
  type GpuLutConfig, type LinkHealthSnapshot, type MonitorFeatures, type ProfileSnapshot,
} from '../../types/ipc';
import { vibranceOf } from './HardwareControls';
import { PROFILE_FIELDS } from './shareInput';

type ScalarKey = Exclude<keyof ProfileSnapshot, 'sixAxisSaturation' | 'sixAxisHue' | 'gpuVibrance' | 'gpuLut' | 'desktopMhc2Srgb'>;
const scalarKeys = Object.keys(PROFILE_FIELDS) as ScalarKey[];

function format(key: ScalarKey, value: number | boolean | null, modes: Record<string, string>): string {
  if (value === null) return '无读数';
  if (typeof value === 'boolean') return value ? 'ON' : 'OFF';
  if (key === 'displayMode') return '#' + value + ' ' + (modes[value] ?? '');
  const enums = { overdrive: OVERDRIVE_OPTIONS, gamma: GAMMA_OPTIONS, colorTemp: COLOR_TEMP_OPTIONS,
    colorSpace: COLOR_SPACE_OPTIONS, aspectRatio: ASPECT_RATIO_OPTIONS };
  if (key in enums) return enums[key as keyof typeof enums].find(o => o.value === value)?.label ?? String(value);
  return String(value);
}

function describeLut(lut: GpuLutConfig) {
  return lut.enabled ? `提亮 ${lut.shadowLift ?? 0} / S ${lut.contrastCurve ?? 0} / γ${(lut.gamma ?? 1).toFixed(2)}` : 'Identity';
}

function compareSnapshot(target: ProfileSnapshot, current: MonitorFeatures, modes: Record<string, string>, health: LinkHealthSnapshot | null) {
  const rows: { key: string; label: string; hex?: string; current: string; target: string; changed: boolean | null }[] = [];
  for (const key of scalarKeys) {
    const value = target[key];
    if (value == null) continue; // A missing/inactive User OD is not a requested register write.
    rows.push({ key, label: FEATURE_LABELS_ZH[key], hex: FEATURE_VCP_HEX[key],
      current: format(key, current[key], modes), target: format(key, value, modes), changed: current[key] !== value });
  }
  for (const group of ['sixAxisSaturation', 'sixAxisHue'] as const) {
    for (const meta of SIX_AXIS_META) {
      const value = target[group]?.[meta.channel];
      if (value == null) continue;
      const before = current[group][meta.channel];
      rows.push({ key: group + '.' + meta.channel, label: meta.label + (group === 'sixAxisHue' ? ' 色相' : ' 饱和度'),
        hex: group === 'sixAxisHue' ? meta.hueVcp : meta.satVcp, current: String(before), target: String(value), changed: before !== value });
    }
  }
  if (target.gpuVibrance != null) {
    const level = health?.nvidia.digitalVibrance;
    rows.push({ key: 'gpuVibrance', label: 'NVIDIA 数字振动', hex: 'NVAPI', current: String(level ?? '—'),
      target: String(target.gpuVibrance), changed: level == null ? null : level !== target.gpuVibrance });
  }
  if (target.desktopMhc2Srgb != null) {
    const enabled = health?.mhc2.available ? health.mhc2.enabled : null;
    rows.push({ key: 'desktopMhc2Srgb', label: '桌面真 sRGB (MHC2)', hex: 'WCS', current: enabled == null ? '—' : enabled ? 'ON' : 'OFF',
      target: target.desktopMhc2Srgb ? 'ON' : 'OFF', changed: enabled == null ? null : enabled !== target.desktopMhc2Srgb });
  }
  if (target.gpuLut) {
    const live = health?.gpuLut.available ? health.gpuLut : null;
    const wanted = describeLut(target.gpuLut);
    const before = live?.externallyOverridden ? '外部曲线' : live ? describeLut(live.config) : '—';
    rows.push({ key: 'gpuLut', label: 'GPU 1D LUT 曲线', hex: 'GDI', current: before,
      target: wanted, changed: live ? before !== wanted : null });
  }
  return rows.sort((a, b) => Number(b.changed) - Number(a.changed));
}

export function countSnapshotDiff(target: ProfileSnapshot, current: MonitorFeatures): number {
  let diffs = 0;
  for (const key of scalarKeys) {
    const value = target[key];
    if (value == null) continue;
    if (current[key] !== value) diffs++;
  }
  for (const group of ['sixAxisSaturation', 'sixAxisHue'] as const) {
    for (const meta of SIX_AXIS_META) {
      const value = target[group]?.[meta.channel];
      if (value == null) continue;
      if (current[group][meta.channel] !== value) diffs++;
    }
  }
  return diffs;
}

export function ProfileDiff({ settings }: { settings: ProfileSnapshot }) {
  const { features, preferences, busyKeys, telemetry, monitor, linkHealth } = useMonitor();
  const [onlyChanges, setOnlyChanges] = useState(false);
  if (!features || !monitor?.connected) return <p className="zd-empty">等待读取当前显示器参数</p>;
  const rows = compareSnapshot(settings, features, { ...DEFAULT_DISPLAY_MODE_LABELS, ...preferences?.displayModeLabels }, linkHealth);
  const changes = rows.filter(row => row.changed);
  const visible = onlyChanges ? changes : rows;
  return <div>
    <div className="zd-diff-summary">
      <span>{busyKeys.size || telemetry?.syncState === 'syncing' ? '等待硬件回读' : '当前 → 目标'}<b>{changes.length} / {rows.length}</b> 项变化</span>
      <label className="zd-check"><input type="checkbox" checked={onlyChanges} onChange={e => setOnlyChanges(e.target.checked)} />仅差异</label>
    </div>
    {visible.length ? <div className="zd-table-wrap"><table className="zd-table" aria-label="当前硬件与目标配置参数对比">
      <thead><tr><th>硬件参数</th><th>当前</th><th aria-label="方向" className="arrow"></th><th>目标</th></tr></thead>
      <tbody>{visible.map(row => <tr key={row.key} className={row.changed ? 'changed' : ''}>
        <td title={row.key + ' · ' + row.hex}>{row.label}</td><td>{row.current}</td>
        <td className="arrow">{row.changed == null ? '·' : row.changed ? '→' : '='}</td><td>{row.target}</td>
      </tr>)}</tbody>
    </table></div> : <p className="zd-empty">{rows.length ? '当前硬件与此配置一致' : '配置未包含可比较的参数'}</p>}
  </div>;
}

export function ProfileMetrics({ settings }: { settings: ProfileSnapshot }) {
  const vibrance = vibranceOf(settings.sixAxisSaturation);
  const od = OVERDRIVE_OPTIONS.find(o => o.value === settings.overdrive);
  const stats = [
    ['BQ', settings.blackEqualizer], ['Bright', settings.brightness], ['OD', od?.label],
    ['MPRT', settings.mprt === undefined ? null : settings.mprt ? 'ON' : 'OFF'],
    ['Vibrance', vibrance ? String(vibrance.level) + (vibrance.custom ? '*' : '') : null],
  ] as const;
  return <dl className="zd-summary">{stats.map(([label, value]) => <div className="zd-stat" key={label}
    title={label === 'Vibrance' && vibrance?.custom ? '自定义六轴，显示均值换算等级' : undefined}>
    <dt>{label}</dt><dd>{value ?? '—'}</dd></div>)}</dl>;
}
