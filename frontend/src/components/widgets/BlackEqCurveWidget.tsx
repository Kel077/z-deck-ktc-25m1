import { useId } from 'react';
import { GAMMA_OPTIONS, type MonitorFeatures } from '../../types/ipc';
import { Card } from '../controls/Card';

const ticks = [0, 25, 50, 75, 100];
const left = 26, top = 8, width = 258, height = 106;
const x = (value: number) => left + value * width;
const y = (value: number) => top + (1 - value) * height;

export function BlackEqCurveWidget({ blackEqualizer, gamma, contrast }: Pick<MonitorFeatures, 'blackEqualizer' | 'gamma' | 'contrast'>) {
  const gradientId = useId().replace(/:/g, '') + '-tone';
  const gammaLabel = GAMMA_OPTIONS.find(option => option.value === gamma)?.label ?? '—';
  const exponent = Number(gammaLabel) || 1;
  // A normalized tone preview. The neutral reference uses Gamma 2.2, BQ 0 and contrast 50.
  function response(input: number) {
    const tone = Math.pow(input, exponent / 2.2);
    const lifted = tone + (blackEqualizer / 100) * (1 - tone) * Math.pow(tone, .65);
    return Math.max(0, Math.min(1, (lifted - .5) * (.6 + contrast * .008) + .5));
  }
  const curve = Array.from({ length: 81 }, (_, i) => {
    const input = i / 80;
    return (i === 0 ? 'M' : 'L') + x(input).toFixed(2) + ',' + y(response(input)).toFixed(2);
  }).join(' ');
  return <Card title="暗部响应曲线" caption="Tone Response">
    <div className="zd-chart">
      <div className="zd-chart-head">
        <div><div className="zd-eyebrow">BLACK eQUALIZER</div><div className="zd-metric">{blackEqualizer}<small>/ 100</small></div></div>
        <div className="zd-chips"><span className="zd-chip">Gamma<b>{gammaLabel}</b></span><span className="zd-chip">对比度<b>{contrast}</b></span></div>
      </div>
      <svg className="zd-plot" viewBox="0 0 296 134" role="img"
        aria-label={'输入与输出灰阶响应示意，暗部平衡 ' + blackEqualizer + '，Gamma ' + gammaLabel + '，对比度 ' + contrast}>
        <defs>
          <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stopColor="#007AFF" stopOpacity=".2" />
            <stop offset="1" stopColor="#007AFF" stopOpacity=".02" />
          </linearGradient>
        </defs>
        {ticks.map(t => <g key={t}>
          <path d={`M${x(t / 100)} ${top}v${height} M${left} ${y(t / 100)}h${width}`} stroke="rgba(15,23,42,.07)" fill="none" />
          <text x={x(t / 100)} y={top + height + 14} textAnchor="middle">{t}</text>
          <text x={left - 6} y={y(t / 100) + 3} textAnchor="end">{t}</text>
        </g>)}
        <path d={curve + ` L${x(1)},${y(0)} H${x(0)} Z`} fill={`url(#${gradientId})`} />
        <path d={`M${x(0)} ${y(0)} L${x(1)} ${y(1)}`} fill="none" stroke="#C7C7CC" strokeWidth="1.25" strokeDasharray="4 4" />
        <path d={curve} fill="none" stroke="#007AFF" strokeWidth="2.25" strokeLinejoin="round" strokeLinecap="round" />
        {[.25, .5, .75].map(input => <circle key={input} cx={x(input)} cy={y(response(input))} r="3.2" fill="#fff" stroke="#007AFF" strokeWidth="1.75" />)}
      </svg>
      <div className="zd-legend"><span><i />当前调校示意</span><span><i className="ref" />中性基准</span><span className="ml-auto">输入 / 输出 %</span></div>
    </div>
  </Card>;
}
