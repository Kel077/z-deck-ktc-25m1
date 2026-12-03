<div align="center">

<h1>Z-Deck · KTC 25M1</h1>

<p><strong>A Lightweight Windows Hardware Control Center for the KTC Master 25M1 (400Hz Fast-TN)</strong><br/>macOS Light Frosted Glass UI · Native Win32 DDC/CI Bidirectional Sync · Physical 1/2/3 Controller Integration</p>

<p>
  <a href="README.md">简体中文</a>
  &nbsp;·&nbsp;
  <a href="README.en.md"><strong>English</strong></a>
</p>

<p>
  <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/tag/v1.1.0"><img src="https://img.shields.io/badge/Release-v1.1.0%20Download-007AFF?style=flat-square" alt="Release v1.1.0" /></a>
  <img src="https://img.shields.io/badge/Display-KTC%2025M1%20(400Hz)-1D1D1F?style=flat-square" alt="KTC 25M1 400Hz" />
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-1D1D1F?style=flat-square" alt="Windows 10/11 x64" />
  <img src="https://img.shields.io/badge/Stack-.NET%208%20%2B%20WebView2%20%2B%20React%2018-34C759?style=flat-square" alt="Tech Stack" />
  <img src="https://img.shields.io/badge/License-PolyForm%20Noncommercial%201.0-FF9500?style=flat-square" alt="PolyForm Noncommercial 1.0" />
</p>

<br/>

<img src="assets/screenshots/quick-deck.png" alt="Z-Deck Quick Deck UI" width="960" />

</div>

<br/>

## Launch Film (73s · 1080p 60fps · 134 BPM Original Esports Soundtrack)

<div align="center">
  <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/download/v1.0.0/zdeck-promo-1080p60.mp4">
    <img src="assets/screenshots/promo-poster.jpg" alt="Z-Deck · KTC 25M1 Promo Poster" width="960" />
  </a>
  <p>
    <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/download/v1.0.0/zdeck-promo-1080p60.mp4"><strong>Watch / Download 1080p 60fps Master (39 MB)</strong></a>
    &nbsp;·&nbsp;
    <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/download/v1.0.0/zdeck-promo-720p.mp4">720p Web Edition (9 MB)</a>
    &nbsp;·&nbsp;
    <a href="https://github.com/Kel077/z-deck-ktc-25m1/releases/tag/v1.1.0">Download Portable Windows Build (v1.1.0)</a>
  </p>
</div>

---

## Why Z-Deck?

The **KTC Master 25M1** is a high-performance 24.1" 400Hz Fast-TN competitive gaming monitor, yet daily switching between intense FPS matches and clean desktop work brings several friction points:

- Navigating OSD joystick menus for Black eQualizer, 6-axis saturation, contrast, and Overdrive is slow and error-prone.
- Pressing **Player 1 / 2 / 3** on the wired OSD controller reloads EEPROM presets inside the monitor, without syncing fine-tuned desktop software profiles.
- Generic DDC/CI tools keep polling AUX during 400Hz DSC exclusive-fullscreen transitions (e.g., CS2 `4:3` stretched), risking DisplayPort link-retraining black screens or topmost overlays breaking Independent Flip / MPO.
- Heavy vendor utilities consume unnecessary background resources and lack compact profile sharing like ZOWIE *XL Setting to Share*.

**Z-Deck** talks directly to the KTC 25M1 over native Win32 `dxva2.dll` DDC/CI with **zero kernel drivers** and zero interference with official vendor installations—wrapped in a crisp, ultra-lightweight macOS-inspired light frosted glass desktop interface.

---

## Key Features

| Module | Highlights |
| :--- | :--- |
| **Native Single-Threaded DDC/CI Bus** | Direct Windows Monitor Configuration API (`dxva2.dll`) access with serialized scheduling, slider write coalescing, and readback verification—eliminating I2C/AUX race conditions and false lock alerts. |
| **Physical 1 / 2 / 3 Controller Sync** | Ultra-lightweight background `0xDC` watch (with 300ms double-read debounce). Pressing physical buttons `1 / 2 / 3` even in-game automatically reapplies your bound `GAMER 1/2/3` software presets, aborting cleanly if you switch slots mid-apply. |
| **Auto Game Mode** | Zero-polling `SetWinEventHook` foreground tracking automatically switches profiles for CS2, VALORANT, or custom `.exe` rules and restores a clean desktop profile on exit. Triggers only on genuine **context transitions** (Desktop ↔ Game, Game A ↔ Game B), never overwriting manual or physical selections. |
| **400Hz Anti-Blackout Quiet Shield** | Unified `4.0s` DDC quiet window across process switches, display mode changes (`WM_DISPLAYCHANGE`), sleep/resume, and `0xE3` overclock toggles; auto-rediscovers handles after wake/reconnect even while minimized to tray. |
| **Zero-Interference Fullscreen Design** | WebView2 runs with `--disable-gpu --disable-gpu-compositing` to avoid GPU contention with high-FPS titles; detects exclusive (`QUNS 2/3/4`) and borderless fullscreen games to suppress HUD overlays. |
| **Beyond-Factory Display Pro (v1.1)** | Built-in **RAM Profile Self-Heal** (auto-replays volatile 25M1 DDC registers after mode/timing switches or wake), DP link health monitoring, NVAPI Digital Vibrance (FACEIT-safe), QFT 240/300/360/120 Hz timing manager with 15s auto-rollback, zero-blackout 4:3 GPU stretch, Windows MHC2 hardware true sRGB (bypassing firmware sRGB locks & forced MPRT), 16-bit GPU 1D LUT, smooth circadian ramp, and MCCS RGB Black Level (`0x6C/0x6E/0x70`). |
| **8 Hardware-Tuned & Flagship Presets** | Ships with 3 haze-free high-contrast CS2 presets (Gamma 2.4 + vivid 6-axis saturation, preserving OSD `DAC 80–100`), 1 daily desktop preset, 1 VALORANT preset, and **3 Beyond-Factory Flagship Presets** (Hybrid CS2 Shadow Hunter, Desktop True sRGB via MHC2, Deep-Black SDR Cinema)—safeguarding user edits across updates. |
| **Share Code Ecosystem & Live Preview** | Export/import compact `KTCZ1:` share codes (Gzip + Base64URL with decompression-bomb protection) or `.ktcz` JSON files; inspect parameter-by-parameter diffs, run live hardware + GPU previews (DVC / LUT / MHC2), commit changes, or safely revert. |
| **macOS Light Frosted Glass UI** | Zero Tailwind overhead, custom lightweight CSS and light SVG charts (tone curve, 6-axis radar, crosshair preview), true edge-to-edge borderless Win11 window; automatically releases WebView2 processes when hidden to tray (~`65–85 MB` single-process footprint). |

---

## Screenshots

<table>
  <tr>
    <td width="50%">
      <img src="assets/screenshots/picture-color.png" alt="Picture & Color" />
      <p align="center"><strong>Picture & Color</strong> · 6-Axis Saturation/Hue Radar & RGB White Balance</p>
    </td>
    <td width="50%">
      <img src="assets/screenshots/gaming-motion.png" alt="Motion & Gaming" />
      <p align="center"><strong>Motion & Gaming</strong> · 400Hz Overdrive Guide, Crosshair Preview & MPRT/VRR Interlock</p>
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img src="assets/screenshots/profiles-share.png" alt="Profiles & Share" />
      <p align="center"><strong>Profiles & Share</strong> · GAMER 1/2/3 Slot Cards, Parameter Diff & KTCZ1 Share Codes</p>
    </td>
    <td width="50%">
      <img src="assets/screenshots/autogame.png" alt="Auto Game Mode" />
      <p align="center"><strong>Auto Game Mode</strong> · Foreground Process Rules & Clean Desktop Fallback</p>
    </td>
  </tr>
</table>

---

## Scope & Known Hardware Boundaries

Please review the exact hardware scope and verified firmware limits before use:

1. **Target Display Only**:
   - Exclusively targets the **KTC Master 25M1** (verified via EDID `SKG2513` and vendor VCP fingerprint `0xBD`).
   - Unrecognized monitors remain read-only; all DDC/CI write paths are blocked to prevent sending KTC vendor opcodes to third-party displays.
2. **Physical OSD `DAC 80–100` vs. `0xE1 (MPRT)`**:
   - Full VCP register probing confirmed that KTC 25M1 firmware does **not** expose OSD DAC 20/40/60/80/100 pulse-width levels over DDC/CI; `0xE1` toggles legacy low-duty-cycle dark MPRT only.
   - All built-in presets intentionally keep `mprt = false` and skip writing `0xE1` when already `0`, so your physical OSD `DAC 80–100` brightness is never overwritten.
3. **`User OD (0xBF)` Firmware Availability**:
   - Certain firmware revisions do not expose `0xBF` (100-step custom Overdrive) over DDC/CI. Z-Deck gracefully detects this and falls back without impacting any other control.
4. **MPRT & Adaptive-Sync (VRR) Mutual Exclusion**:
   - Hardware prohibits enabling both simultaneously. Z-Deck rejects invalid dual-true profiles and enforces safe disengage-before-engage ordering during writes and self-heal readbacks.
5. **Windows HDR & Hardware Locks**:
   - While Windows HDR or monitor DCR is active, firmware locks brightness, color temperature, and related registers. Z-Deck reports actual hardware readbacks transparently instead of force-retrying.
6. **Single DDC/CI Controller Coexistence**:
   - Z-Deck never touches official KMCC files or system drivers. However, because DDC/CI (I2C over DisplayPort AUX) is not safe for concurrent multi-app access, avoid running other DDC/CI utilities (KMCC, Monitorian, Twinkle Tray, etc.) at the same time.
7. **Unsupported Environments**:
   - Windows 10/11 `win-x64` desktop sessions only (relies on Win32 `dxva2.dll` and `DisplayConfig` APIs; not supported on macOS/Linux hosts or Windows Session 0 services).

---

## Building from Source

### Prerequisites

- **OS**: Windows 10 (1903+) or Windows 11 (`win-x64`)
- **Runtime**: [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) & Microsoft Edge WebView2 Runtime (pre-installed on Windows 11)
- **Display Connection**: DisplayPort 1.4 recommended (`1920×1080 @ 400Hz`) with **DDC/CI** enabled in the monitor OSD

### Build on Windows (PowerShell)

```powershell
# 1. Build frontend assets into the WinForms host wwwroot
cd frontend
npm ci
npm run build
cd ..
New-Item -ItemType Directory -Force backend\KtcZowiePanel.App\wwwroot | Out-Null
Copy-Item -Recurse -Force frontend\dist\* backend\KtcZowiePanel.App\wwwroot\

# 2. Run the automated backend test suite (87 tests)
dotnet test backend\KtcZowiePanel.sln -c Release

# 3. Publish the Windows desktop app and diagnostic CLI
dotnet publish backend\KtcZowiePanel.App\KtcZowiePanel.App.csproj -c Release -r win-x64 --self-contained false -o dist\win-x64\KtcZDeck
dotnet publish backend\KtcZowiePanel.Cli\KtcZowiePanel.Cli.csproj -c Release -r win-x64 --self-contained false -o dist\win-x64\KtcZDeck
```

To cross-build the Windows bundle on macOS / Linux:

```bash
bash scripts/build-all.sh
```

Launch `dist/win-x64/KtcZDeck/KtcZDeck.exe` to start the desktop control center, or use `KtcZDeckCli.exe` for command-line DDC/CI diagnostics.

---

## Project Structure

```text
.
├── assets/
│   └── screenshots/                # High-DPI UI screenshots for documentation
├── backend/
│   ├── KtcZowiePanel.Core/         # Pure DDC/CI engine, serialized scheduler, VCP map & OSD sync
│   ├── KtcZowiePanel.Core.Tests/   # xUnit automated test suite (87 concurrency, hardware & flagship preset tests)
│   ├── KtcZowiePanel.App/          # WinForms + WebView2 host, tray, HUD, hotkeys, Auto Game Mode & Display Pro
│   └── KtcZowiePanel.Cli/          # Command-line monitor probe & VCP diagnostic CLI
├── frontend/                       # React 19 + TypeScript + Vite light macOS frosted glass UI
├── shared/
│   └── built-in-profiles.json      # Single source of truth for all 8 built-in presets
├── scripts/
│   └── build-all.sh                # Cross-platform build & packaging script
├── LICENSE                         # PolyForm Noncommercial License 1.0.0 + Commercial Notice
├── README.md                       # Simplified Chinese README (Default)
└── README.en.md                    # English README
```

---

## Disclaimer

> [!CAUTION]
> Please read the following disclaimer carefully before using or building this software:

1. **Independent Unofficial Project**: This is an independent community project and is **not affiliated with, endorsed by, sponsored by, or officially connected to KTC, ZOWIE, or any display/scaler manufacturer**. All product names, models, and trademarks belong to their respective owners and are used solely for compatibility identification.
2. **Hardware & Firmware Risks**: Although Z-Deck enforces strict VCP write whitelists, explicit confirmation for destructive actions (`0x04`), non-idempotent retry protection, and a 4-second mode-switch quiet guard, firmware revisions, GPU drivers, and cables vary. No guarantee is made against transient blanking, firmware lockouts, or unexpected monitor behavior.
3. **Provided "AS IS"**: This software and all built-in presets are provided strictly "AS IS" without warranties of any kind, express or implied. You assume full responsibility for any direct, indirect, incidental, or consequential damages resulting from its use, modification, or distribution.

---

## License & Commercial Use Notice

> [!IMPORTANT]
> **This project is NOT licensed under MIT. Unauthorized commercial use is strictly prohibited.**

This software is released under the **[PolyForm Noncommercial License 1.0.0](LICENSE)**:

- **Permitted (Free)**: Personal study, research, testing, everyday use, and noncommercial modification/redistribution (with all original copyright and license notices preserved).
- **Prohibited Without Prior Written Permission**: **No commercial entity, hardware/monitor manufacturer (including KTC, OEM/ODMs, or affiliates), distributor, or for-profit team** may integrate, bundle, pre-install, repackage, resell, or otherwise use any part of this source code, binaries, VCP mappings, UI design, or presets for commercial purposes.
- **Commercial Licensing Requirement**: If you intend to use this project for any commercial purpose, **you must notify the copyright holder (`Kel077`) in advance via GitHub Issues or public contact channels and obtain an explicit written commercial license prior to use**.

Copyright © 2026 [Kel077](https://github.com/Kel077). All rights reserved under PolyForm Noncommercial License 1.0.0.
