import { MonitorProvider, useMonitor } from './store/MonitorContext';
import { Sidebar } from './components/shell/Sidebar';
import { Toolbar } from './components/shell/Toolbar';
import { PreviewBanner } from './components/shell/PreviewBanner';
import { StatusBar } from './components/shell/StatusBar';
import { ToastStack } from './components/shell/ToastStack';
import { WindowResizeHandles } from './components/shell/WindowResizeHandles';
import { QuickDeckPage } from './pages/QuickDeckPage';
import { PictureColorPage } from './pages/PictureColorPage';
import { GamingMotionPage } from './pages/GamingMotionPage';
import { DisplayProPage } from './pages/DisplayProPage';
import { ProfilesSharePage } from './pages/ProfilesSharePage';
import { AutoGameModePage } from './pages/AutoGameModePage';
import { HotkeysPage } from './pages/HotkeysPage';
import { SystemOsdPage } from './pages/SystemOsdPage';
import { BusConsoleDrawer } from './components/widgets/BusConsoleDrawer';
import { CaptureProfileModal } from './components/widgets/CaptureProfileModal';
import { ImportShareModal } from './components/widgets/ImportShareModal';

function WorkspaceShell() {
  const { loading, activeTab } = useMonitor();

  return <div className="zd-window">
    <Sidebar />
    <div className="zd-main">
      <Toolbar />
      <PreviewBanner />
      <main className="zd-content">
        <div className="zd-scroll">
          {loading ? <div className="zd-loading" role="status">
            <div className="zd-spinner" />
            <span>正在同步 KTC 25M1 DDC/CI 总线…</span>
          </div> : <>
            {activeTab === 'quick' && <QuickDeckPage />}
            {activeTab === 'picture' && <PictureColorPage />}
            {activeTab === 'gaming' && <GamingMotionPage />}
            {activeTab === 'display' && <DisplayProPage />}
            {activeTab === 'profiles' && <ProfilesSharePage />}
            {activeTab === 'autogame' && <AutoGameModePage />}
            {activeTab === 'hotkeys' && <HotkeysPage />}
            {activeTab === 'system' && <SystemOsdPage />}
          </>}
        </div>
        <BusConsoleDrawer />
      </main>
      <StatusBar />
    </div>
    <ToastStack />
    <CaptureProfileModal />
    <ImportShareModal />
    <WindowResizeHandles />
  </div>;
}

export function App() {
  return <MonitorProvider><WorkspaceShell /></MonitorProvider>;
}

export default App;
