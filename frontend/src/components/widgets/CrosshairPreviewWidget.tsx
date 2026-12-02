import { useId } from 'react';
import { Card } from '../controls/Card';

export const CROSSHAIR_NAMES = ['关闭', '标准十字', '中心点', '开口十字', '圆环点', '动态方框', 'T 字',
  '细十字', '菱形', '圆环十字', '双层十字'] as const;

export function CrosshairGlyph({ styleNumber }: { styleNumber: number }) {
  const dot = <circle r="1.8" fill="currentColor" stroke="none" />;
  const open = <path d="M-13 0h8m10 0h8M0-13v8m0 10v8" />;
  const shapes = [
    null,
    <path d="M-12 0h24M0-12v24" />,
    <circle r="3" fill="currentColor" stroke="none" />,
    <>{open}{dot}</>,
    <><circle r="8" />{dot}</>,
    <path d="M-10-4v-6h6m8 0h6v6m0 8v6H4m-8 0h-6V4" />,
    <path d="M-13 0h10m6 0h10M0 3v11" />,
    <path d="M-15 0h30M0-15v30" strokeWidth=".9" />,
    <><path d="m0-10 10 10-10 10-10-10z" />{dot}</>,
    <><circle r="8" /><path d="M-15 0h10m10 0h10M0-15v10m0 10v10" /></>,
    <>{open}<path d="M-14-3v6m28-6v6M-3-14h6m-6 28h6" strokeWidth="1.3" />{dot}</>,
  ];
  return <g fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round">{shapes[styleNumber]}</g>;
}

export function CrosshairPreviewWidget({ crosshair }: { crosshair: number }) {
  const sceneId = useId().replace(/:/g, '') + '-scene';
  return <Card title="硬件准星示意" caption="Reticle Preview" right={<code className="zd-vcp">0xD8</code>}>
    <div className="zd-chart">
      <svg viewBox="0 0 300 180" className="zd-plot" style={{ maxHeight: 230 }}
        role="img" aria-label={'准星预览 · ' + CROSSHAIR_NAMES[crosshair]}>
        <defs>
          <linearGradient id={sceneId} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stopColor="#F3F7FC" />
            <stop offset="1" stopColor="#E2E9F2" />
          </linearGradient>
        </defs>
        <rect x="1" y="1" width="298" height="178" rx="12" fill={`url(#${sceneId})`} stroke="rgba(15,23,42,.08)" />
        <g stroke="rgba(15,23,42,.045)">
          {Array.from({ length: 11 }, (_, i) => <path key={'v' + i} d={`M${30 + i * 24} 8v164`} />)}
          {Array.from({ length: 6 }, (_, i) => <path key={'h' + i} d={`M8 ${30 + i * 24}h284`} />)}
        </g>
        <g transform="translate(150 90)">
          <circle r="66" fill="rgba(255,255,255,.7)" stroke="rgba(15,23,42,.08)" />
          <circle r="50" fill="none" stroke="rgba(15,23,42,.1)" strokeDasharray="2 5" />
          {Array.from({ length: 48 }, (_, i) => <line key={i} x1="0" y1="-65" x2="0" y2={i % 4 === 0 ? -58 : -62}
            transform={'rotate(' + i * 7.5 + ')'} stroke={i % 4 === 0 ? 'rgba(15,23,42,.28)' : 'rgba(15,23,42,.12)'} />)}
          <path d="M-84 0h56m56 0h56M0-80v52m0 56v52" stroke="rgba(15,23,42,.12)" strokeDasharray="5 4" />
          <g style={{ color: '#FF3B30' }} transform="scale(1.35)"><CrosshairGlyph styleNumber={crosshair} /></g>
        </g>
      </svg>
      <div className="zd-between" style={{ marginTop: 8 }}>
        <span className="zd-eyebrow">{crosshair ? 'RETICLE #' + crosshair : 'RETICLE OFF'}</span>
        <span className="zd-tag subtle">{CROSSHAIR_NAMES[crosshair] ?? '未知样式'}</span>
      </div>
    </div>
  </Card>;
}
