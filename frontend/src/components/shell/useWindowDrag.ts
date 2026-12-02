import type { MouseEvent } from 'react';
import { useMonitor } from '../../store/MonitorContext';

const INTERACTIVE = 'button, select, input, textarea, a, label, [role="switch"], [data-no-drag]';

/** Left-button press on empty chrome asks the WinForms host to start a native window drag. */
export function useWindowDrag() {
  const { windowControl } = useMonitor();
  return (e: MouseEvent<HTMLElement>) => {
    if (e.button !== 0) return;
    if ((e.target as HTMLElement).closest(INTERACTIVE)) return;
    void windowControl('start_drag');
  };
}
