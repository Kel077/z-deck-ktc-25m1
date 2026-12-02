import { SIX_AXIS_META, type SixAxisValues } from '../../types/ipc';
import { Card } from '../controls/Card';
import { AXIS_COLORS } from './palette';

const center = { x: 150, y: 94 };
const scale = .66;
function point(index: number, radius: number) {
  const angle = (index * 60 - 90) * Math.PI / 180;
  return { x: center.x + radius * Math.cos(angle), y: center.y + radius * Math.sin(angle) };
}
function outline(radii: number[]) {
  return radii.map((r, i) => { const p = point(i, r); return p.x.toFixed(2) + ',' + p.y.toFixed(2); }).join(' ');
}

export function SixAxisRadarWidget({ saturation }: { saturation: SixAxisValues }) {
  const radii = SIX_AXIS_META.map(({ channel }) => saturation[channel] * scale);
  return <Card title="六轴饱和度" caption="Six-axis Radar">
    <div className="zd-chart">
      <svg viewBox="0 0 300 190" className="zd-plot" style={{ maxHeight: 210 }} role="img"
        aria-label={'六轴饱和度，' + SIX_AXIS_META.map(a => a.zh + ' ' + saturation[a.channel]).join('，')}>
        {[25, 50, 75, 100].map(level => <polygon key={level} points={outline(radii.map(() => level * scale))}
          fill={level === 100 ? 'rgba(118,118,128,.04)' : 'none'}
          stroke={level === 50 ? '#C7C7CC' : 'rgba(15,23,42,.08)'} strokeDasharray={level === 50 ? '4 3' : undefined} />)}
        {SIX_AXIS_META.map((meta, i) => {
          const outer = point(i, 100 * scale), label = point(i, 100 * scale + 18);
          return <g key={meta.channel}>
            <line x1={center.x} y1={center.y} x2={outer.x} y2={outer.y} stroke="rgba(15,23,42,.07)" />
            <text x={label.x} y={label.y + 3.5} textAnchor="middle" style={{ fontSize: 11, fontWeight: 600, fill: AXIS_COLORS[meta.channel].text }}>
              {meta.label} <tspan style={{ fill: '#1D1D1F', fontWeight: 500 }}>{saturation[meta.channel]}</tspan>
            </text>
          </g>;
        })}
        <polygon points={outline(radii)} fill="rgba(0,122,255,.12)" stroke="#007AFF" strokeWidth="1.75" strokeLinejoin="round" />
        {SIX_AXIS_META.map((meta, i) => {
          const p = point(i, radii[i]);
          return <circle key={meta.channel} cx={p.x} cy={p.y} r="3.6" fill={AXIS_COLORS[meta.channel].fill} stroke="#fff" strokeWidth="1.75" />;
        })}
      </svg>
      <div className="zd-legend"><span><i />当前饱和度</span><span><i className="ref" />标准 50</span></div>
    </div>
  </Card>;
}
