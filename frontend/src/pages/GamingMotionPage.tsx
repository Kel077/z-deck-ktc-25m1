import { Activity } from 'lucide-react';
import { useMonitor } from '../store/MonitorContext';
import { GAME_TIMER_OPTIONS } from '../types/ipc';
import { Card } from '../components/controls/Card';
import { RowLabel } from '../components/controls/RowLabel';
import { SegmentedRow } from '../components/controls/SegmentedRow';
import { SwitchRow } from '../components/controls/SwitchRow';
import { CROSSHAIR_NAMES, CrosshairGlyph, CrosshairPreviewWidget } from '../components/widgets/CrosshairPreviewWidget';
import { MotionSyncControls, OverdriveControls, useHardwareBindings } from '../components/widgets/HardwareControls';
import { HardwareUnavailable, PageHeading } from '../components/widgets/PanelUI';

export function GamingMotionPage() {
  const { features: f, monitor, setFeature } = useMonitor();
  const hw = useHardwareBindings();
  if (!f) return <HardwareUnavailable />;
  const reticle = hw.feedback('crosshair');
  const hz = monitor?.refreshRateHz;
  const hzDisplay = hz ? Math.round(hz) : null;
  return <div className="zd-page">
    <PageHeading title="动态与电竞" english="Motion & Gaming · 响应速度与游戏辅助">
      <span className="zd-tag blue"><Activity />{hzDisplay || '—'} Hz</span>
    </PageHeading>
    <div className="zd-columns">
      <div className="zd-stack">
        <Card title="动态清晰度引擎" caption="Motion Engine">
          <OverdriveControls />
          <div className="zd-od-guide"><div><b>400 Hz</b><span>User 25–30（低过冲）/ Advanced（极限）</span></div>
            <div><b>240 Hz / VRR</b><span>优先 Standard（避开 Auto / Ultra Fast）</span></div></div>
          <MotionSyncControls />
          <SwitchRow {...hw.toggle('overclock')} label="Overclock" subLabel="超频模式" checked={f.overclock}
            hint="切换可能短暂黑屏，显卡与显示器将重新握手。" />
        </Card>
        <Card title="游戏辅助套件" caption="Game Assist">
          <SwitchRow {...hw.toggle('fpsCounter')} label="FPS 计数器" subLabel="硬件实时刷新率" checked={f.fpsCounter} />
          <SegmentedRow {...hw.select('gameTimer')} label="游戏倒计时" subLabel="Game Timer" options={GAME_TIMER_OPTIONS} value={f.gameTimer} />
          <div className={'zd-row zd-form' + (reticle.flashed ? ' zd-flash' : '')} style={{ gap: 10 }}>
            <RowLabel label="硬件准星样式" subLabel="Crosshair" vcpHex={reticle.vcpHex} lockInfo={reticle.lockInfo} />
            <div className="zd-key-grid" role="group" aria-label="硬件准星样式">
              {CROSSHAIR_NAMES.map((name, index) => <button key={name} type="button"
                className={'zd-key' + (index === f.crosshair ? ' selected' : '')}
                aria-label={index ? '准星 #' + index + ' ' + name : '关闭准星'} title={name} aria-pressed={index === f.crosshair}
                disabled={reticle.disabled} onClick={() => setFeature('crosshair', index)}>
                <span className="zd-key-glyph">{index > 0
                  ? <svg viewBox="-18 -18 36 36" width="20" height="20" aria-hidden="true"><CrosshairGlyph styleNumber={index} /></svg>
                  : <span aria-hidden="true">—</span>}</span>
                <span>{index ? '#' + index : 'OFF'}</span>
              </button>)}
            </div>
          </div>
        </Card>
      </div>
      <div className="zd-stack">
        <CrosshairPreviewWidget crosshair={f.crosshair} />
        <Card title="400Hz Fast-TN 竞技调校指南" caption="Tuning Guide">
          <div className="zd-pad zd-form">
            <div className="zd-chart-head" style={{ marginBottom: 0 }}>
              <div><div className="zd-eyebrow">当前刷新率</div><div className="zd-metric">{hzDisplay || '—'}<small>Hz</small></div></div>
              <span className="zd-chip">帧间隔<b>{hz && hz > 0 ? (1000 / hz).toFixed(2) + ' ms' : '—'}</b></span>
            </div>
          </div>
          <div className="zd-pad zd-guide"><strong>400 Hz · 实验室实测甜点</strong>
            <p>对标卓威 AMA High 推荐 User 25–30（过冲仅 ~6.8%）；追求极限响应选 Advanced（2.28ms 满帧窗）。Auto 与 Ultra Fast 过冲偏高不建议开启。</p></div>
          <div className="zd-pad zd-guide"><strong>DAC 80–100 / MPRT</strong>
            <p>25M1 固件未通过 DDC/CI 开放 DAC 20–100 脉宽档位，0xE1 仅控制底层极暗 MPRT。若需要高亮 DAC（80/100），请在显示器实体 OSD 开启，面板预设会保持 0xE1=0 避免覆盖。</p></div>
        </Card>
      </div>
    </div>
  </div>;
}
