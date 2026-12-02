import { ChevronDown, ChevronUp, Radio, Terminal } from 'lucide-react';
import { useMonitor } from '../../store/MonitorContext';

export function StatusBar() {
  const { telemetry, preferences, currentMatchedProcess, linkHealth, logs, consoleOpen, setConsoleOpen, setActiveTab, isMock, simulateExternalOsd } = useMonitor();
  const lastLog = logs[logs.length - 1];
  const autoOn = !!preferences?.autoGameModeEnabled;
  const syncState = telemetry?.syncState;
  const topAlert = linkHealth?.alerts.find(a => a.severity !== 'ok');

  return <footer className="zd-statusbar">
    <div className="zd-status-group">
      <button type="button" className="zd-status-btn" style={{ paddingLeft: 4 }} onClick={() => setActiveTab('autogame')} title="前往游戏跟随设置">
        <span className={'zd-dot' + (autoOn ? '' : ' idle')} />
        <span>游戏跟随 <b>{autoOn ? currentMatchedProcess || '待命（桌面）' : '已关闭'}</b></span>
      </button>
      {topAlert && <>
        <span className="zd-status-sep" />
        <button type="button" className="zd-status-btn" onClick={() => setActiveTab('display')} title={topAlert.detail}>
          <span className={topAlert.severity === 'error' ? 'zd-bad' : 'zd-warn'}>● {topAlert.title}</span>
        </button>
      </>}
      <span className="zd-status-sep" />
      <span className="tnum">
        DDC 总线 <b>{Math.round(telemetry?.avgBusLatencyMs ?? 0)} ms</b>
        {syncState === 'degraded' && <span className="zd-warn"> · 降级</span>}
        {syncState === 'disconnected' && <span className="zd-bad"> · 离线</span>}
        {' · '}队列 {telemetry?.queueDepth ?? 0} · 轮询 {(telemetry?.pollingMode ?? 'active').toUpperCase()}
      </span>
    </div>
    <div className="zd-status-group">
      {lastLog && <span className="zd-status-last truncate" title={lastLog.note}>
        [{lastLog.op}] {lastLog.vcpHex} {lastLog.featureKey}{lastLog.actualValue !== undefined ? ' = ' + lastLog.actualValue : ''} · {Math.round(lastLog.latencyMs)} ms
      </span>}
      {isMock && simulateExternalOsd && <button type="button" className="zd-status-btn" onClick={simulateExternalOsd}
        title="模拟用实体 OSD 外接控制器改动亮度与暗部平衡"><Radio size={12} />模拟实体 OSD 变更</button>}
      <button type="button" className={'zd-status-btn' + (consoleOpen ? ' on' : '')} aria-expanded={consoleOpen}
        onClick={() => setConsoleOpen(!consoleOpen)}>
        <Terminal size={12} />总线日志{consoleOpen ? <ChevronDown size={12} /> : <ChevronUp size={12} />}
      </button>
    </div>
  </footer>;
}
