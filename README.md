<div align="center">

<h1>Z-Deck · KTC 25M1</h1>

<p><strong>面向 KTC 大师 25M1（400Hz Fast-TN）的轻量级 Windows 硬件控制中心</strong><br/>macOS 白色毛玻璃视觉 · 原生 Win32 DDC/CI 双向同步 · 物理 1/2/3 快捷键无缝联动</p>

<p>
  <a href="README.md"><strong>简体中文</strong></a>
  &nbsp;·&nbsp;
  <a href="README.en.md">English</a>
</p>

<p>
  <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/tag/v1.1.0"><img src="https://img.shields.io/badge/Release-v1.1.0%20绿色版下载-007AFF?style=flat-square" alt="Release v1.1.0" /></a>
  <img src="https://img.shields.io/badge/Display-KTC%2025M1%20(400Hz)-1D1D1F?style=flat-square" alt="KTC 25M1 400Hz" />
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-1D1D1F?style=flat-square" alt="Windows 10/11 x64" />
  <img src="https://img.shields.io/badge/Stack-.NET%208%20%2B%20WebView2%20%2B%20React%2018-34C759?style=flat-square" alt="Tech Stack" />
  <img src="https://img.shields.io/badge/License-PolyForm%20Noncommercial%201.0-FF9500?style=flat-square" alt="PolyForm Noncommercial 1.0" />
</p>

<br/>

<img src="assets/screenshots/quick-deck.png" alt="Z-Deck 快速总控界面" width="960" />

</div>

<br/>

## 宣传短片（73s · 1080p 60fps · 134 BPM 原创电竞配乐）

<div align="center">
  <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/download/v1.0.0/zdeck-promo-1080p60.mp4">
    <img src="assets/screenshots/promo-poster.jpg" alt="Z-Deck · KTC 25M1 宣传片封面" width="960" />
  </a>
  <p>
    <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/download/v1.0.0/zdeck-promo-1080p60.mp4"><strong>观看 / 下载 1080p 60fps 珍藏版（39 MB）</strong></a>
    &nbsp;·&nbsp;
    <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/download/v1.0.0/zdeck-promo-720p.mp4">720p 轻量版（9 MB）</a>
    &nbsp;·&nbsp;
    <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/tag/v1.1.0">前往 Release v1.1.0 下载绿色免编译包</a>
  </p>
</div>

---

## 为什么做 Z-Deck？

**KTC 大师 25M1** 是一台硬件素质极强的 24.1" 400Hz Fast-TN 竞技显示器，但日常在高强度的 FPS 实战与桌面办公之间切换时，仍然存在几个高频痛点：

- 反复用背部摇杆翻 OSD 菜单调暗部平衡、六轴饱和度、对比度与响应速度效率极低；
- 按下外接有线控制器的 **玩家 1 / 2 / 3** 物理快捷键时，固件只会加载显示器内部 EEPROM 参数，无法带上更精细的自定义软件调校；
- 普通 DDC/CI 工具在 400Hz DSC 独占全屏游戏（如 CS2 `4:3` 拉伸）切屏时持续发 AUX 轮询，极易触发 DP 重新握手黑屏，或者弹出置顶 HUD 破坏游戏的 Independent Flip / MPO；
- 重型官方控制软件常驻内存偏高、风格笨重且难以像 ZOWIE *XL Setting to Share* 那样一键导出/导入分享码。

**Z-Deck** 通过原生 Win32 `dxva2.dll` DDC/CI 总线直连 KTC 25M1，在不安装任何内核驱动、不触碰官方 KMCC 目录的前提下，提供一套**极致轻量、零黑屏干扰、接近 macOS 原生系统设置质感**的桌面控制体验。

---

## 核心特性

| 模块 | 能力说明 |
| :--- | :--- |
| **原生 DDC/CI 单线程总线** | 直接通过 Windows Monitor Configuration API 读写 VCP 寄存器；单线程调度 + 写合并（Coalescing）+ 写入后回读校验，杜绝 I2C/AUX 并发冲突与滑块拖动误报。 |
| **物理 1/2/3 键无缝联动** | 托盘常驻模式下仅以极轻量频率监听 `0xDC`（并带 300ms 二次防抖校验）。在游戏内直接按外接控制器的 `1 / 2 / 3` 键，软件会自动补刷对应 `GAMER 1/2/3` 的全部画质与六轴参数；连按切换时安全中止旧任务，绝不污染新槽位。 |
| **游戏跟随（Auto Game Mode）** | 基于 `SetWinEventHook` 零轮询监听前台进程，自动按规则切换 CS2 / VALORANT 等游戏配置，返回桌面后恢复日常清透配置；仅在**上下文跃迁**（桌面↔游戏、游戏A↔游戏B）时触发，绝不覆盖你的手动或物理按键选择。 |
| **400Hz 防黑屏静默护盾** | 统一维护 `4.0s` DDC 静默保护窗：覆盖进程切换、分辨率/显示模式变化（`WM_DISPLAYCHANGE`）、系统睡眠唤醒与 `0xE3` 超频切换；休眠唤醒或热插拔后在托盘模式自动轻量重连自愈。 |
| **全屏零打扰设计** | WebView2 固定启用 `--disable-gpu --disable-gpu-compositing`，不与显卡高帧游戏争抢 GPU 合成通道；自动识别独占全屏（`QUNS 2/3/4`）与无边框全屏游戏，避免 HUD 叠加打断高刷画面。 |
| **超出厂显卡与时序增强（v1.1）** | 针对 25M1 固件 RAM 易失特性内置 **Profile 自愈引擎**（模式/时序切换、休眠唤醒后自动核验补刷）；提供 DP 链路健康监控、NVAPI 数字振动（FACEIT 白名单）、QFT 240/300/360/120 Hz 时序管理（含 15 秒自动回滚）、CS2 4:3 GPU 零黑屏拉伸、Windows MHC2 硬件真 sRGB（绕开原厂 sRGB 锁亮度与强开 MPRT）、GPU 1D LUT 暗部/S 曲线、昼夜平滑调光与 RGB 黑电平（`0x6C/0x6E/0x70`）。 |
| **8 套职业与旗舰内置预设** | 内置 3 套去雾高对比 CS2 槽位预设（Gamma 2.4 + 六轴高饱和，兼容实体 OSD `DAC 80–100`）、1 套日常桌面预设、1 套 VALORANT 预设，以及 **3 套超出厂旗舰预设**（CS2 软硬协同暗角索敌、桌面 MHC2 真 sRGB、深黑影院 SDR 层次）；支持用户修改保护与删除记录，升级绝不覆盖个性化调整。 |
| **分享码生态与实时预览** | 支持 `KTCZ1:` 紧凑分享码（Gzip + Base64URL，内置防解压炸弹校验）与 `.ktcz` JSON 文件导入导出；导入前可查看逐项参数 Diff，支持一键**实时预览**（含 GPU DVC / LUT / MHC2 同步预览）、**保留当前**或**安全回滚**。 |
| **macOS 白色毛玻璃 UI** | 无 Tailwind 零冗余依赖，手写轻量 CSS 与浅色 SVG 暗部曲线/六轴雷达/准星预览；无边框 0px 灰边设计，隐藏到托盘后自动释放 WebView2 进程，后台仅约 `~65–85 MB` 单进程常驻。 |

---

## 界面预览

<table>
  <tr>
    <td width="50%">
      <img src="assets/screenshots/picture-color.png" alt="画质与色彩" />
      <p align="center"><strong>画质与色彩</strong> · 六轴饱和度/色相雷达图与 RGB 白平衡</p>
    </td>
    <td width="50%">
      <img src="assets/screenshots/gaming-motion.png" alt="动态与电竞" />
      <p align="center"><strong>动态与电竞</strong> · 400Hz Overdrive 指南、硬件准星与 MPRT/VRR 互斥保护</p>
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img src="assets/screenshots/profiles-share.png" alt="配置与分享" />
      <p align="center"><strong>配置与分享</strong> · GAMER 1/2/3 槽位卡片、参数 Diff 对比与 KTCZ1 分享码</p>
    </td>
    <td width="50%">
      <img src="assets/screenshots/autogame.png" alt="游戏跟随" />
      <p align="center"><strong>游戏跟随</strong> · 前台游戏自动切换与桌面清透模式回退</p>
    </td>
  </tr>
</table>

---

## 适用范围与硬件边界（请务必阅读）

为了避免误解与不当操作，以下明确列出本软件的**支持范围与已验证的固件边界**：

1. **硬件型号限定**：
   - 本软件专用于 **KTC 大师 25M1**（通过 EDID `SKG2513` 与私有 VCP `0xBD` 硬件指纹双重识别）。
   - 未识别为 KTC 25M1 的显示器仅可只读查看基础信息，**所有写入路径均会被安全拦截**，不会向第三方显示器发送 KTC 私有 VCP 指令。
2. **关于实体 OSD `DAC 80–100` 与 `0xE1 (MPRT)`**：
   - 经实机全量 VCP 寄存扫描验证，KTC 25M1 固件**未通过 DDC/CI 开放 DAC 20 / 40 / 60 / 80 / 100 脉宽档位**；`0xE1` 仅控制底层低占空比极暗插黑（MPRT），开启后屏幕会显著变暗。
   - 因此软件内所有内置预设默认保持 `mprt = false`（且在回读已为 `0` 时跳过写入 `0xE1`），**不会覆盖你在实体 OSD 上手动设定的高亮 DAC 80–100 档位**。
3. **关于 `User OD (0xBF)`**：
   - 部分固件批次未通过 DDC/CI 开放 `0xBF`（100 档自定义 OD）的读写接口。软件检测到不支持时会自动降级并清晰提示，建议在实体 OSD 中调整 `User OD`，或直接使用 DDC/CI 原生支持的 `Advanced` / `Standard` 等档位。
4. **关于 MPRT 与 Adaptive-Sync (VRR) 互斥**：
   - 硬件底层不允许两者同时启用。软件在配置校验与写入重排阶段严格执行先关对侧再开目标的互斥保护，并拒绝导入同时开启两者的非法配置。
5. **关于 Windows HDR 与物理锁定**：
   - 开启 Windows HDR 或显示器 DCR 动态对比度时，固件会锁定亮度、色温、暗部平衡等部分寄存器；软件会如实读回硬件状态并提示“硬件锁定”，不会反复强制重刷。
6. **关于多工具并发边界**：
   - 本软件不修改、不覆盖官方 KMCC 或任何系统驱动文件。但 DDC/CI（I2C over DisplayPort AUX）本身不支持多进程安全并发，**运行 Z-Deck 期间请勿同时开启其他 DDC/CI 调参工具**（如官方 KMCC、Monitorian、Twinkle Tray、ClickMonitorDDC 等）。
7. **不支持的环境**：
   - 不支持 macOS / Linux 宿主机直接控制（DDC/CI 后端基于 Windows `dxva2.dll` 与 `DisplayConfig` API）；不支持在 Windows Session 0（如纯远程服务进程）中直接访问物理显示器句柄。

---

## 快速开始与从源码构建

### 运行环境要求

- **操作系统**：Windows 10 (1903+) 或 Windows 11（64 位 `win-x64`）
- **运行时**：[.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) 与 Microsoft Edge WebView2 Runtime（Windows 11 默认自带）
- **连接方式**：推荐 DisplayPort 1.4 线缆（支持完整 `1920×1080 @ 400Hz`），并确保显示器 OSD 中的 **DDC/CI** 选项已开启

### 从源码构建（Windows PowerShell）

```powershell
# 1. 构建前端静态资源并复制到宿主 wwwroot
cd frontend
npm ci
npm run build
cd ..
New-Item -ItemType Directory -Force backend\KtcZowiePanel.App\wwwroot | Out-Null
Copy-Item -Recurse -Force frontend\dist\* backend\KtcZowiePanel.App\wwwroot\

# 2. 运行全部后端单元测试（87 项）
dotnet test backend\KtcZowiePanel.sln -c Release

# 3. 发布 Windows 桌面端与诊断 CLI
dotnet publish backend\KtcZowiePanel.App\KtcZowiePanel.App.csproj -c Release -r win-x64 --self-contained false -o dist\win-x64\KtcZDeck
dotnet publish backend\KtcZowiePanel.Cli\KtcZowiePanel.Cli.csproj -c Release -r win-x64 --self-contained false -o dist\win-x64\KtcZDeck
```

在 macOS / Linux 上交叉构建 Windows 发布包可直接运行：

```bash
bash scripts/build-all.sh
```

构建完成后，双击 `dist/win-x64/KtcZDeck/KtcZDeck.exe` 即可运行；同时提供命令行诊断工具 `KtcZDeckCli.exe`（支持 `probe` / `sync` / `get` 等命令）。

---

## 项目结构

```text
.
├── assets/
│   └── screenshots/                # README 与演示用高清界面截图
├── backend/
│   ├── KtcZowiePanel.Core/         # 纯逻辑 DDC/CI 引擎、单线程调度器、VCP 映射与双向轮询
│   ├── KtcZowiePanel.Core.Tests/   # xUnit 自动化测试套件（87 项核心并发、硬件与旗舰配置回归用例）
│   ├── KtcZowiePanel.App/          # WinForms + WebView2 桌面宿主、托盘、HUD、热键、游戏跟随与显卡时序增强
│   └── KtcZowiePanel.Cli/          # 命令行诊断与寄存器探测工具
├── frontend/                       # React 19 + TypeScript + Vite 浅色 macOS 毛玻璃前端
├── shared/
│   └── built-in-profiles.json      # 前后端共用的 8 套官方内置预设配方
├── scripts/
│   └── build-all.sh                # 跨平台一键构建打包脚本
├── LICENSE                         # PolyForm Noncommercial License 1.0.0 + 商业授权声明
├── README.md                       # 简体中文说明（默认）
└── README.en.md                    # English Documentation
```

---

## 免责声明（Disclaimer）

> [!CAUTION]
> 请在使用或编译本软件前仔细阅读以下免责声明：

1. **非官方第三方项目**：本项目为个人独立开发的社区开源工具，**与 KTC（深圳市康冠科技股份有限公司 / 康冠商用）、ZOWIE（明基卓威）或任何面板/主控芯片厂商均无任何官方关联、授权、背书或合作关系**。文中提及的产品名称、型号与术语仅用于兼容性说明，其商标权归各自权利人所有。
2. **硬件与固件风险自担**：本软件通过操作系统公开的 DDC/CI 接口向显示器发送配置指令。尽管已内置严格的寄存器白名单、敏感指令确认（如恢复出厂 `0x04`）、非幂等操作防重试与 4 秒切屏静默保护，但不同批次显示器固件、显卡驱动、DP/HDMI 线材及系统环境存在差异，无法保证在所有设备上绝对无异常（包括但不限于短暂黑屏、OSD 参数重置、个别寄存器拒绝写入等）。
3. **按“现状”提供**：本软件及全部内置调校预设均按“现状（AS IS）”提供，不附带任何明示或暗示的适销性、特定用途适用性或不侵权担保。因使用、修改或分发本软件所导致的任何直接、间接、附带或衍生损失（包含硬件异常、配置丢失或比赛/游戏中断），作者概不承担任何法律或经济责任。

---

## 开源许可与商业使用声明（License & Commercial Notice）

> [!IMPORTANT]
> **本项目并非 MIT 许可，严禁未经许可的商业使用。**

本项目采用 **[PolyForm Noncommercial License 1.0.0](LICENSE)** 开源发布，并附带如下明确授权边界：

- **允许（免费）**：个人用户出于学习、研究、测试、日常使用及非商业爱好目的，可自由下载、使用、修改源码、自行编译或在遵守非商业条款且保留原始版权声明的前提下进行非商业二次分享。
- **禁止（未经授权）**：**严禁任何商业机构、显示器/硬件厂商（包括但不限于 KTC 及其关联公司、OEM/ODM 厂商）、渠道商或营利性团队**在未获得作者事先书面授权的情况下，将本项目的全部或部分源码、二进制产物、VCP 协议映射、界面设计与预设调校用于任何商业用途——包括但不限于官方配套软件集成、借鉴并打包进闭源商业软件、硬件出厂预装、随硬件捆绑分发、付费增值服务或商业推广。
- **商业授权前置告知**：如任何企业、厂商或个人有商业使用或合作需求，**必须提前通过本仓库 GitHub Issue 或公开联系方式告知作者 `Kel077`，并在取得作者明确书面商业授权后方可使用**。

Copyright © 2026 [Kel077](https://github.com/Kel077). All rights reserved under PolyForm Noncommercial License 1.0.0.
