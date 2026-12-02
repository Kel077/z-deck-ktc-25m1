import type React from 'react';
import { useMonitor, type WindowCommand } from '../../store/MonitorContext';

const EDGES: Array<{ cmd: WindowCommand; className: string }> = [
  { cmd: 'resize_top', className: 'zd-resize zd-resize-n' },
  { cmd: 'resize_bottom', className: 'zd-resize zd-resize-s' },
  { cmd: 'resize_left', className: 'zd-resize zd-resize-w' },
  { cmd: 'resize_right', className: 'zd-resize zd-resize-e' },
  { cmd: 'resize_top_left', className: 'zd-resize zd-resize-nw' },
  { cmd: 'resize_top_right', className: 'zd-resize zd-resize-ne' },
  { cmd: 'resize_bottom_left', className: 'zd-resize zd-resize-sw' },
  { cmd: 'resize_bottom_right', className: 'zd-resize zd-resize-se' },
];

/** Invisible 4px borderless-window resize strips so WebView2 can sit flush edge-to-edge with zero frame padding. */
export function WindowResizeHandles() {
  const { isMock, windowControl } = useMonitor();
  if (isMock) return null;

  const onDown = (cmd: WindowCommand) => (e: React.MouseEvent) => {
    if (e.button !== 0) return;
    e.preventDefault();
    void windowControl(cmd);
  };

  return <>
    {EDGES.map(({ cmd, className }) => (
      <div key={cmd} className={className} onMouseDown={onDown(cmd)} aria-hidden="true" />
    ))}
  </>;
}
