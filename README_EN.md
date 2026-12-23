# ViperConfig 4 — Open-Source Offline Driver & Sensor Tuning Suite for Razer Viper V4 Pro

[简体中文](README.md) | **English**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)
![Runtime](https://img.shields.io/badge/.NET-Framework%204.x%20(Zero%20Deps)-512BD4?style=flat-square)
![Device](https://img.shields.io/badge/Device-Razer%20Viper%20V4%20Pro%20(00E5%2F00E6)-44D62C?style=flat-square)
![Authors](https://img.shields.io/badge/Authors-Qiye--Theideamaker%20%26%20loannes-0ea5e9?style=flat-square)
![License](https://img.shields.io/badge/License-Non--Commercial%20Only-red?style=flat-square)
![Non-Profit](https://img.shields.io/badge/Non--Profit-No%20Commercial%20%2F%20No%20Repost-critical?style=flat-square)
[![Sponsor](https://img.shields.io/badge/Sponsor-%E2%99%A1%20Xianyu%20%2F%20Prebuilt-ea4aaa?style=flat-square)](#-support--sponsor-prebuilt-package)

Source code for a **zero-dependency, Synapse-free** open-source configuration tool and onboard Flash-persistent firmware patch builder engineered exclusively for the **Razer Viper V4 Pro (Focus Pro 50K Gen-3 optical sensor)**.

> **Current Version**: **Driver `v1.13.02` · Firmware `v1.13.00` (byte-exact stock rollback `v1.13.99`).** Includes all borderless dark-UI and narrow-window/high-DPI fixes from `v1.15.00`, splits **Polling Rate (`1000 / 2000 / 4000 / 8000 Hz`)** and **Sensor Refresh (`1K / 2K / 4K / 8K / 16K` direct numeric tiers with built-in guards)** into two clean rows, unlocks **all-tier Frame Sync ON/OFF (including official 16K Async & low-polling high-refresh combinations)**, adds automatic firmware-upgrade 8B slot migration, triple keyboard/CLI freeze recovery, and accurate live SPI register readback showing real USB polling + sensor scan rate (see [CHANGELOG.md](CHANGELOG.md)).

> **Authors, Source-Only & License Policy**:  
> - **Co-Authors**: Jointly developed and maintained by **`Qiye-Theideamaker`** and **`loannes`** for personal learning, research, and non-profit use only.  
> - **Strictly Non-Profit · No Commercial Use · No Reposting**: Any commercial use, resale, paid flashing/tuning service, paywalled distribution, or bundling is **strictly prohibited**. Unauthorized reposting, mirroring, or re-uploading of unmodified files to other platforms is also **prohibited** (please link directly to this repository).  
> - **Derivative Works Permitted (Attribution + Non-Commercial)**: You may modify and create derivative works ONLY if you **clearly credit the original authors (`Qiye-Theideamaker` & `loannes`) and link back to this repository**, and **all derivative works MUST remain strictly non-commercial**. See [LICENSE](LICENSE).  
> - **Source-Only (Build Yourself)**: This repository publishes **source code and technical documentation only**, intended for users comfortable building from source. **No precompiled `.exe` binaries, one-click installers, GitHub Release asset downloads, or Razer firmware files are provided here.** If you prefer a ready-to-use prebuilt package of the authors' tools without compiling, you may obtain it via [voluntary sponsorship on Xianyu/Goofish](#-support--sponsor-prebuilt-package).

> **Why this project?**
> 1. **Zero bloatware**: Lightweight single native Windows executable once compiled — no background services, no cloud login, no Synapse required;
> 2. **Eliminate the sluggish V4 stock feel**: Real-hardware reverse-engineering revealed heavy stock landing smoothing (`0x02/0x20`), wider rest deadzone (`0x28` vs V3's `0x20`), and idle CPI downshift — tuning these unlocks crisp, instant micro-aim;
> 3. **True onboard Flash persistence (`v1.13.00`)**: Saves your custom sensor tuning (including all-tier Frame Sync ON/OFF & 16K Async) directly into the mouse's CRC16-protected onboard Flash (`Block_A102 +0x34`), surviving power cycles, wake-from-sleep, wireless switching (`00E6`), and plugging into any other PC / LAN tournament machine;
> 4. **100% Legal & Clean-Room**: This repository ships **zero proprietary Razer binaries**. Users generate the patched firmware and byte-exact stock rollback locally from Razer's official `v1.04.01` updater in 1 second.

---

## Key Technical Breakthroughs

Rather than a superficial UI wrapper, this project is built on deep static disassembly of the **Razer Viper V4 Pro** firmware (ARM Cortex-M + RISC-V) and real-hardware black-box validation of the **Focus Pro 50K Gen-3** sensor (`PID 0x5A`):

1. **Complete Reverse-Engineering of Gen-3 Five-Tier Hardware Frame Sync**
   - Disassembly-verified that stock V4 Pro firmware runs full 40-pulse microsecond phase-lock training across all five modes (`Mode A–E`: `125 / 250 / 500 / 1000 µs`), mapping the exact `b24:40 / b24:41 / b24:46 / b6:57 / b6:53` and `b7:40` commit sequence.
2. **Official "16K Async" & All-Tier (`1000–8000 Hz + 16K`) Frame Sync Toggle with Flash Persistence**
   - Stock software neither exposes 16K sensor scanning nor lets users toggle Frame Sync per polling rate;
   - An **820-byte Thumb-2 ARM Livehook patch** verifies exact Mode A–D `(b24:40==0x41, b24:41, b6:57)` pairs (`11/64`, `12/32`, `13/19`, `14/19`) to unlock **free Frame Sync ON/OFF at every polling tier** plus **16K Async (`8000 Hz` polling + `16,000 FPS` async scan)** that reliably persists across sleep/wake and cold reboots;
   - Strictly enforces three safety invariants: **`Sensor FPS >= USB Polling Rate`**, **Mode E untouched** (preventing charge/unplug stalls), and **0 bytes modified in RISC-V core or Bootloader**.
3. **Zero-Intrusion Onboard Flash Persistence via CRC16-Protected `Block_A102`**
   - Reuses the firmware-audited zero-reference 8-byte slot at `Block_A102 +0x34..+0x3B` with native Flash save & CRC16 checksum — surviving power cycles, wireless switching, and PC swaps with zero background software, backed by a byte-exact stock `v1.04.01` rollback, automatic upgrade slot migration, and triple keyboard/CLI recovery (`Ctrl+Shift+R`, `Tab+Space`, `--clear-persist`).
4. **Native 1-DPI Tuning, Zero-Residency Driver & Open Black-Box Lab (`ViperBlackboxLab`)**
   - Unlocks native `100–50,000` **1-DPI stepping**, crisp deadzone/landing tuning, Synapse `.xml` macro import, sensitivity matching, live SPI (`op=2`) vs Flash slot (`op=4`) side-by-side readback, `0.0%` idle CPU / 0 handles / 0 timers, and a companion microsecond jump/jitter bench (`ViperBlackboxLab`) sharing the exact same register classifier.

---

## Screenshots (`v1.13.00` Live Preview)

### Main Performance View (Two-Row Polling & Sensor Refresh · All-Tier Frame Sync · 4 Feel Presets · 1-DPI · 26-Level Asymmetric LOD)

![ViperConfig 4 v1.13.00 Main Interface](docs/images/ui_v113_perf.png)

<details>
<summary>Expand additional page previews (Sensor / 8K Timing Lab / Firmware Manager)</summary>

| Sensor Tuning (v1.13.00 adds Live SPI vs Flash check) | 8000 Hz Microsecond Timing & Jitter Lab | Firmware Manager & 1-Click Stock Rollback |
| :---: | :---: | :---: |
| ![Sensor & 8K](docs/images/ui_sensor_en.png) | ![8K Lab](docs/images/ui_lab_en.png) | ![Firmware](docs/images/ui_firmware_en.png) |

*(Note: The 3 collapsed previews are earlier reference captures; all 7 pages in `v1.13.00` share the new borderless dark UI shown in the top hero screenshot.)*

</details>

---

## Authors & Maintainers

| Co-Author | Focus & Contributions |
| :--- | :--- |
| **`Qiye-Theideamaker`** | Project Creator · Overall architecture, firmware reverse engineering, ARM Thumb-2 Livehook persistent patch, sensor tuning & core driver design |
| **`loannes`** | Co-Author · Real-hardware Windows validation & full test matrix, black-box lab verification, `v1.13.00` UI layout overhaul & narrow-window / high-DPI refinement |

---

## Key Features

### 1. Works Out-of-the-Box on Stock Firmware (No Flashing Needed)
- **Native Bilingual UI (Auto-Detect)**: Automatically launches in **English** on non-Chinese Windows systems (`ViperConfig4_EN.exe` forces English everywhere; instant `EN / 中` toggle in top-right);
- **Full Onboard Controls**: 125–8000 Hz wired & wireless polling rate, 1–5 split X/Y DPI stages (100–50,000, step 50), symmetric & 26-level asymmetric LOD, idle sleep, low-battery alert, and 3 independent wireless dongle LEDs;
- **Rotation Angle & Dynamic Sensitivity**: Native hardware angle offset (`-44°` to `+44°`) and interactive 250-point custom sensitivity curve;
- **Microsecond 8K Polling Lab**: Real-time QPC Raw Input interval & jitter (`StdDev`) monitor with pause filtering;
- **Quality of Life**: Global scroll-wheel anti-misclick guard, global `Ctrl+Z` Undo / `Ctrl+Y` Redo, `.v4p` profile import/export.

### 2. Unlocked with `v1.13.00` Persistent Livehook Firmware (Driver Also Backward-Compatible with `v1.09.00`)
- **4-Preset Feel Switcher (Decoupled from Polling / Frame Sync)**:
  - **① V4P Stock Soft (40/32)**, **② V3P Classic Balanced (32/2)**, **③ Zero-Deadzone Crisp (0/2)**, **④ Zero-Damping Raw (0/0)**.
- **Two-Row Polling & 5-Tier Sensor Refresh + All-Tier Frame Sync ON/OFF + Official 16K Async**:
  - **Row 1 — Polling Rate**: `1000 / 2000 / 4000 / 8000 Hz`; **Row 2 — Sensor Refresh**: direct **`1K / 2K / 4K / 8K / 16K`** numeric selection (same-tier selections write `fpsOverride=0`; tiers lower than polling rate or unsupported by `v1.13.00` firmware are disabled with clear explanations; switching polling rate auto-adjusts invalid lower tiers while preserving higher selections — no firmware reflash required);
  - On firmware `v1.13.00`, **Frame Sync can be freely toggled ON (hardware phase lock) or OFF (async)** on every supported polling/refresh combination while preserving your chosen sensor refresh rate (including **16K Async**); settings persist across sleep/wake and power cycles (power-cycle OFF ≥5 s after applying);
  - Sensor tab includes side-by-side **Read Live Registers (`0xC0` live USB polling + `op=2` live SPI vs `op=4` Flash slot)** verification showing exact `Polling Hz + Sensor Refresh` status, shared with `ViperBlackboxLab`;
  - Automatic upgrade migration clears and cleanly rewrites the 8B persistent slot on firmware version changes; legacy `v1.09.00` firmware stays safely gated.
- **Mode E, Synapse Warning & Triple Freeze Recovery**:
  - **Charging / Low-Battery (Mode E)**: Firmware intentionally leaves Mode E untouched to prevent unplug-stalls; charging/low-battery may temporarily revert to stock Frame Sync ON until normal power resumes.
  - **Do Not Change Settings in Razer Synapse**: Synapse factory/profile resets `memcpy`-overwrite `Block_A102` (clearing the 8B slot) and contend for HID handles.
  - **Triple Freeze Recovery** (power-cycling alone does not clear Flash): ① press **`Ctrl + Shift + R`** anywhere in the app; ② use keyboard **`Tab` + `Space`/`Enter`** on the Frame Sync toggle; or ③ run **`ViperConfig4.exe --clear-persist`** via `Win+R`/terminal — then unplug USB and switch bottom power OFF for ≥5 s.
- **Byte-Exact Stock Rollback & Safe Pre-Clear**: Automatically builds `v1.13.99_StockRollback.exe` embedding the untouched `v1.04.01` binary; clears the custom persistent slot before rollback while preserving stock DPI, polling rate, LOD, angle, and button bindings.

---

## Build & Usage

### A. Basic Offline Driver (No Flashing)
1. Follow **[Build from Source](#build-from-source-windows-1011)** below on Windows 10/11 to compile `ViperConfig4.exe` (and `PatchBuilderV7.exe` if needed) locally;
2. Run your compiled binary to configure 8K polling, DPI, LOD, rotation angle, curves, and dongle LEDs (rename to `ViperConfig4_EN.exe` to force English on Chinese Windows).

### B. Build & Flash `v1.13.00` Persistent Firmware Locally (Unlocks All-Tier Frame Sync & 16K Async)
> **WARNING**: For **Razer Viper V4 Pro (`PID 0x00E5 / 0x00E6`) ONLY**. Never flash onto Viper V3 Pro or any other model!

1. Download the official updater from Razer Support: `ViperV4Pro_00E600E5_FirmwareUpdater_v1.04.01_r1.exe`;
2. **Drag & drop** the official `.exe` onto `PatchBuilderV7.exe` (or run `PatchBuilderV7.exe <path_to_stock_updater.exe>`);
3. `PatchBuilderV7` verifies the stock `Suit2.bin` SHA-256 and outputs 3 files into `patched\`:
   - `ViperV4Pro_00E600E5_FirmwareUpdater_v1.13.00_livehook_persist.exe`
   - `ViperV4Pro_00E600E5_FirmwareUpdater_v1.13.99_StockRollback.exe`
   - `firmware_manifest.json`
4. Place the `patched\` folder next to `ViperConfig4.exe`;
5. **Fully exit Razer Synapse**, connect your Viper V4 Pro via **USB cable (`00E5`)**, open the **Firmware** tab in `ViperConfig4.exe`, and click **Flash Selected FW** (do not unplug during flashing; power-cycle OFF for 5+ seconds afterward);
6. To revert to 100% stock firmware anytime, plug in via USB and click **Rollback to Stock v1.04.01**.

---

## Build from Source (Windows 10/11)

Compile manually using the built-in 64-bit `.NET Framework 4.x` compiler (`csc.exe`) in PowerShell (no Visual Studio required):

```powershell
# 1. Build main driver ViperConfig4.exe (runs both ZH & EN selftests)
powershell -ExecutionPolicy Bypass -File .\ViperConfig4\build.ps1

# 2. Build offline patch builder, 2x3 lab switcher, and CLI probe
powershell -ExecutionPolicy Bypass -File .\tools\build_tools.ps1
```

---

## Changelog & Community

- **Full Changelog**: see [CHANGELOG.md](CHANGELOG.md)
- **QQ Group**: **`572340722`** — All future changelogs and updates will be synced here. Feel free to join for discussions, tuning feedback, and questions!

---

## ♡ Support & Sponsor (Prebuilt Package)

The source code is freely available above for anyone willing to compile it locally. If you prefer to skip compiling and receive the author's prebuilt offline tool package (`ViperConfig4.exe`, `PatchBuilderV7.exe`, `ViperBlackboxLab.exe` — **no proprietary Razer firmware included**), you can obtain it via voluntary sponsorship on Xianyu (Goofish):

- **Xianyu / Goofish Sponsorship**: [Support on Goofish](https://www.goofish.com/item?id=1107782778955)
- **Author Profile (fallback if listing is temporarily out of stock)**: [Goofish Profile](https://www.goofish.com/personal?userId=2200686043983)

> **Note**: Voluntary sponsorship is strictly for supporting the author and personal-use convenience. It grants **no commercial, reposting, or redistribution rights**.

---

## License & Non-Profit Notice

- This is a **strictly non-profit, non-commercial** community research project governed by [LICENSE](LICENSE) (Non-Commercial, No-Repost, Attribution-Required License);
- **No Commercial Use & No Reposting**: Selling, reselling, paid flashing/tuning services, commercial bundling, or unauthorized reposting/mirroring without explicit written permission is strictly prohibited;
- **Derivative Works**: Permitted **only** with prominent attribution to **`Qiye-Theideamaker`**, **`loannes`**, and `https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig`, and derivative outputs **must remain non-commercial**.

---

## Disclaimer

- Independent community research project — not affiliated with or endorsed by Razer Inc.
- No proprietary Razer firmware or copyrighted binaries are hosted in this repository.
- Flashing custom firmware carries inherent hardware risk. Always verify SHA-256 checksums, keep the stock rollback updater safe, and proceed at your own responsibility.
