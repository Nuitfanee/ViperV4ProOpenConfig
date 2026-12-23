# 更新日志（Changelog）

本项目仅支持 **Razer Viper V4 Pro**（有线 `PID 0x00E5` / 无线 `PID 0x00E6`，Focus Pro 50K Gen-3 传感器）。所有固件补丁均基于雷蛇官方 `v1.04.01_r1` 更新器在用户本地即时生成，并附带 100% 逐字节原厂回滚包。

---

## [v1.13.02] - 2026-12-23（驱动 v1.13.02 · 兼容固件 v1.13.00 / 回滚包 v1.13.99，无需重刷 · 传感器刷新率五档自由组合 + 实时读回按实际回报率显示）

> **仅驱动更新（无需重刷固件）**：本版本只更新驱动客户端为 **`v1.13.02`**，固件仍沿用 **`v1.13.00`**（原厂无损回滚包仍为 **`v1.13.99`**），不改动固件与 `PatchBuilderV7`。已刷 `v1.13.00` 固件的玩家直接替换 `ViperConfig4.exe` 即可使用。

- **传感页「读回实时寄存器」与界面状态按实际回报率 + 扫描率精准显示**：
  - 修复旧版 `ClassifyLiveRegs` 与性能页状态栏在低回报率 + 16K 场景下将寄存器态写死显示为「8K 回报率 + 16K 扫描」的问题；
  - 点击传感页 **「🔍 读回实时寄存器」** 时实时发起 `0xC0`（同时校验运行态与持久态，绝不静默回落 8000）+ `op=2` 真实 SPI + `op=4` 持久槽并排读回，按 **`{实际 USB 回报率} Hz + {实际扫描率}K 刷新率（帧同步开/异步 · 5B 寄存器）`** 展示（如 `2000 Hz + 4K 刷新率（异步 · 00 12 00 32 01）`、`4000 Hz + 16K 刷新率（异步 · 00 10 00 64 01）`），同步刷新顶栏与性能页状态。
- **传感器刷新率扩展为五档具体数值自由组合（`1K / 2K / 4K / 8K / 16K`）并彻底去掉「跟随」**：
  - 性能页第二行取消「跟随 / Follow」选项与文案，直接让用户选择具体刷新率数值 **`1K / 2K / 4K / 8K / 16K`**（默认选中与当前回报率同档；选到同档时统一写入 `fpsOverride=0`，不写多余覆写值）；
  - 完整沿用 `v1.09` 三层防呆逻辑：低于当前回报率的刷新率按钮实时置灰（并写明原因），`v1.13.00` 固件不支持的组合（如无线 `1000 Hz + 2K`、有线模式 `1K/2K/4K`）同步置灰说明；切换回报率时若已选刷新率低于新回报率（或不受支持）自动调整为新回报率同档并在状态栏告知改成了多少，高于新回报率的合法选择（如 `1000 Hz + 8K`、`2000 Hz + 4K`、`4000 Hz + 16K`）照常保留；
  - 拨动 **帧同步开关** 时完整保留用户已选的独立传感器刷新率（`fpsOverride=2/3/4`），不再清零；升级迁移检查（`PlanFirmwareMigration`）同步放行全部合法独立刷新率组合，继续拦截倒挂与冲突残留。

### English Changelog (Driver `v1.13.02` · Compatible with FW `v1.13.00` / Rollback `v1.13.99`, No Reflash Needed)

- **Accurate Live Register Readback (`Actual Polling Hz + Actual Sensor Scan Rate`)**: Fixed the display bug where `16K` registers were hardcoded as `8K Polling + 16K Scan` regardless of the actual USB polling rate. Clicking **Read Live Registers** now queries live `0xC0` polling rate (both active and profile selectors, never silently falling back to 8000 Hz) alongside `op=2` live SPI and `op=4` Flash slot, displaying exact states such as `2000 Hz + 4K Refresh (Async · 00 12 00 32 01)`.
- **Explicit 5-Tier Sensor Refresh (`1K / 2K / 4K / 8K / 16K`) with `v1.09` Guards (No "Follow" Option)**: Replaced the old `Follow / 16K` row with direct numeric selection (`1K / 2K / 4K / 8K / 16K`), writing `fpsOverride=0` whenever the refresh tier matches the native polling rate, disabling tiers lower than polling rate or unsupported by `v1.13.00` firmware with clear explanations, auto-adjusting to the new polling tier if a higher polling rate is picked while preserving higher refresh selections, and keeping independent `fpsOverride` intact when toggling Frame Sync. Firmware remains `v1.13.00` (no reflash required).

---

## [v1.13.01] - 2026-12-23（驱动 v1.13.01 · 兼容固件 v1.13.00 / 回滚包 v1.13.99，无需重刷 · 低回报率解锁 16K 传感器刷新率）

> **仅驱动更新（无需重刷固件）**：本版本只更新驱动客户端为 **`v1.13.01`**，固件仍沿用 **`v1.13.00`**（原厂无损回滚包仍为 **`v1.13.99`**），不改动固件与 `PatchBuilderV7`。已刷 `v1.13.00` 固件的玩家直接替换 `ViperConfig4.exe` 即可使用。

- **低回报率（`1000 / 2000 / 4000 Hz`）开放 `16K` 传感器刷新率**：
  - 取消「`16K` 刷新率仅在 `8000 Hz` 下可选」的旧限制；现在在 `1000 / 2000 / 4000 / 8000 Hz` 任意回报率下均可选择 `16K` 传感器刷新率（切换回报率时自动保留已选的 `跟随回报率 / 16K` 状态）；
  - 低回报率 + `16K` 复用 `v1.09` 独立传感器帧率通路（写持久槽 `fpsOverride=4 + oc16k`，`v1.13.00` 固件原生已支持）：传感器以 16000 帧/秒持续扫描，每次 USB 回报取最新一帧；
  - 帧同步开关在 `1000 / 2000 / 4000 Hz + 16K` 组合下照常支持自由开启或关闭（低回报率 + `16K` 异步同样要求 `v1.13.00` 固件），应用后拔线断电 ≥ 5 秒重启生效。
- **升级安全迁移检查放行合法组合**：
  - `PlanFirmwareMigration` 明确放行用户主动选择的合法 `fpsOverride=4 + oc16k`（低回报率 + `16K`）持久槽组合，不再将其误判为历史残留而触发清槽；同时继续拦截旧版 `1.10–1.12` 遗留的其它异常 `fpsOverride` 组合。

### English Changelog (Driver `v1.13.01` · Compatible with FW `v1.13.00` / Rollback `v1.13.99`, No Reflash Needed)

- **16K Sensor Refresh Unlocked for `1000 / 2000 / 4000 Hz` Polling**: Removed the previous `8000 Hz`-only restriction on `16K` sensor refresh. Users can now pair `16K` sensor scan with `1000 / 2000 / 4000 / 8000 Hz` polling via the existing `v1.09` independent-FPS path (`fpsOverride=4 + oc16k`, already supported by `v1.13.00` firmware — no firmware reflash required), with Frame Sync ON/OFF remaining freely toggleable across these combinations.
- **Upgrade Migration Allowlist**: `PlanFirmwareMigration` now explicitly allows the legitimate `fpsOverride=4 + oc16k` low-polling `16K` slot combination while continuing to guard against legacy `1.10–1.12` hazards.

---

## [v1.13.00] - 2026-12-23（驱动与固件统一 v1.13.00 · 回滚包 v1.13.99 · 回报率与传感器刷新率分两行 + 全档帧同步自由开关 + 16K 异步正式上线）

> **关于版本号的重要说明（为何驱动号由 v1.15.00 统一为 v1.13.00）**：
> - 从本版本起，**驱动与固件重新统一版本号为 `v1.13.00`**（固件 `v1.13.00` 严格高于 `v1.04.01` 原厂、`v1.09.00` 旧正式版、`v1.09.90` 实验版以及内部测试过的 `1.10–1.12`，全部支持一步直升；配套原厂无损回滚包为 `v1.13.99`）。
> - `v1.13.00` 驱动**完整包含并超越此前纯 UI 版 `v1.15.00` 的全部功能与窄窗高 DPI 修复**；经代码审计，驱动内所有版本比较逻辑仅用于对比**鼠标硬件固件号**，绝不会因驱动号从 `v1.15.00` 对齐为 `v1.13.00` 而误判降级或检查更新报错，直接替换运行即可。
> - 常规发布包不再附带旧版 `1.09.00` 回退包，由内嵌 100% 逐字节原厂镜像的 `v1.13.99_StockRollback.exe` 统一兜底。

### 一、回报率与传感器刷新率分两行 + 全档自由开关「硬件帧同步」+ 16K 异步正式上线
- **驱动界面（`ViperConfig4.exe` `v1.13.00`）**：
  - 「性能」页拆分为清晰两行：
    - 第一行 **「回报率」**：`1000 / 2000 / 4000 / 8000 Hz`（鼠标每秒给电脑发送数据的频率）；
    - 第二行 **「传感器刷新率」**：`跟随回报率 / 16K`（`16K` 为传感器每秒扫描 16000 帧、回报率仍为 8000 Hz，仅在 `8000 Hz` 下可选；切到 `8000 Hz` 以外的回报率时自动回到「跟随回报率」，彻底避免低回报率配高刷新率导致的光标跳动）；
  - 配备常驻单一 **「硬件帧同步 (Frame Sync)」** 开关，在 `v1.13.00` 固件下**每一档（`1000 / 2000 / 4000 / 8000 Hz` 与 `16K`）均可自由选择开启（硬件锁相）或关闭（异步直出）**，正式上线 **16K 异步（8000 Hz + 16K 刷新率 + 帧同步关）**，彻底取消旧版「低于 8K 锁定帧同步」的限制与文案；
  - 界面整理：修复性能页卡片重叠、固定帧同步卡片与提示文字单行高度、隐藏重复寄存器状态文本，保留传感页「读回实时寄存器」并排核对；
  - 新旧固件分级混用保护：连旧固件 `v1.09.00` 时自动锁住 16K 异步与 1K/2K/4K 关帧同步并提示升级；连 `v1.09.90` 时放行 8K/16K 异步、锁住 1K/2K/4K 关帧同步；刷入 `v1.13.00` 固件后请配套使用 `v1.13.00` 驱动（避免旧版 `v1.09/v1.15` 驱动误读或覆写新标志位）。
- **固件补丁（`PatchBuilderV7.cs` → `v1.13.00`，回滚包 `v1.13.99`）**：
  - 放开 `1000 / 2000 / 4000 / 8000 Hz` 与 `16K` 全部档位关帧同步掉电持久化：`apply_persistent_cfg` 在 `frameSyncOff (flags & 0x10)` 分支中严格核验 `(b24:40 == 0x41, b24:41, b6:57)` 配对表（Mode A `0x11/0x64`、Mode B `0x12/0x32`、Mode C `0x13/0x19`、Mode D `0x14/0x19`，天然排除 Mode E 低电 `0x0D`），保留各档原生分频与 `b6:57`，仅在 Mode A + `oc16k` 时写 `b24:41 = 0x10`，**休眠唤醒与断电重启均准确重放不掉回帧同步开**；
  - `op_persist_write` 清槽升级为**清零全 8 字节**（`0x04008BE4..0x04008BEB`）；
  - 坚守两条固件铁律：`dispatch_sensor_mode` 始终保证 `传感器 FPS ≥ USB Hz`、**绝不挂钩 Mode E 低电/充电态**；RISC-V 区间与 Bootloader `0` 字节改动。

### 二、升级安全清槽迁移 + 三重卡死自救 + 工具链统一判定
- **升级自动安全清槽迁移**：驱动记录上次连接的固件版本，首次发现固件版本变更（或检测到旧版 `1.10–1.12` 遗留的独立 `fpsOverride` / 低回报率 `oc16k` 高危标志）时，自动先清空全 8B 持久槽再干净重写安全基线（保留你的死区/落地平滑/直线修正/降档手感），杜绝历史残留引发光标突跳。
- **三重键盘与命令行卡死自救**（因异步/16K 写入板载 Flash，若个别垫面/环境异常，单靠断电重启无法自动清槽）：
  1. **全局快捷键**：在驱动任意页面直接按 **`Ctrl + Shift + R`** 一键清空 8B 持久槽并弹窗提示拔线断电 ≥ 5 秒；
  2. **完整键盘焦点导航**：自绘 `ToggleSwitch` 新增 `TabStop`、醒目焦点框与 `Space` / `Enter` 切换，纯键盘按 `Tab` + 回车即可切回帧同步开或切换档位；
  3. **命令行一键清槽**：免开界面，在 `Win+R` 或终端直接运行 **`ViperConfig4.exe --clear-persist`** 即可清空板载 8B 槽，随后拔线断电 ≥ 5 秒恢复（兜底还可刷 `v1.13.99_StockRollback.exe` 回纯原厂 `v1.04.01`）。
- **实时 SPI 核对与 `ViperBlackboxLab` 统一判定**：传感页保留 **「🔍 读回实时寄存器（真实 SPI `op=2` vs 持久槽 `op=4`）」** 并排核对；驱动 8K 实测页与黑盒测试工具 `ViperBlackboxLab` 共享同一套 `ViperTransport.ClassifyLiveRegs` 实时判定器，精准识别 16K/8K/4K/2K/1K 锁相与异步全部 10 态 + Mode E 低电态。
- **960×640 窄窗与 125%/150% 高 DPI 缩放修复**：完整继承 `v1.15` 窄窗与高 DPI 排版修复。

### 三、⚠️ 使用须知（Mode E 行为与雷云兼容性实证）
- **充电 / 低电量省电态（Mode E）**：为根治插线充电拔线后断触，固件刻意不挂钩原厂 Mode E（`b6:57=0x0D`）；当鼠标进入低电省电态或充电过渡态时，可能暂时回到原厂帧同步开启状态，恢复正常供电并切回工作档位后会自动重放你的异步设置。
- **刷入本固件后请勿使用雷云（Synapse）修改鼠标设置**：经对原厂 `Suit2.bin` 静态反汇编审计，原厂 25 处 `Block_A102` 指针引用不直接读写我们的 8B 保留槽（`+0x34..+0x3B`），因此雷云常规单项修改虽不直接抹槽，但**一旦雷云触发配置重置/恢复出厂设置（`memcpy(0x04008BB0, 0x080DE09C, 0x54)`），会整块清零全部 8 字节持久槽**；同时雷云改回报率/校准会与持久槽失同步并抢占 HID 句柄，强烈建议卸载或彻底退出雷云。

---

### English Changelog (Unified Driver & Firmware `v1.13.00` · Rollback `v1.13.99`)

> **Version Alignment Notice**: Starting with `v1.13.00`, driver and firmware versions are unified again (firmware `1.13.00` upgrades cleanly from `1.04.01`, `1.09.00`, `1.09.90`, and internal `1.10–1.12` builds; rollback is `1.13.99`). The driver includes every dark-UI and narrow-window fix from `v1.15.00`; all internal version comparisons operate solely on mouse firmware versions, so adopting `v1.13.00` causes zero update-check or downgrade conflicts.

- **Two-Row Polling & Sensor Refresh (`1000–8000 Hz` + `Follow / 16K`) + All-Tier Frame Sync Toggle**: Polling rate (`1000 / 2000 / 4000 / 8000 Hz`) and sensor refresh (`Follow Polling / 16K`, with `16K` selectable only at `8000 Hz` and auto-resetting on lower polling rates) are cleanly split into two rows; on firmware `v1.13.00`, Frame Sync can be freely toggled ON/OFF across every tier including **16K Async**. Firmware `apply_persistent_cfg` verifies `(b24:40==0x41, b24:41, b6:57)` pairs for Mode A–D (`0x11/0x64`, `0x12/0x32`, `0x13/0x19`, `0x14/0x19`) so wake-from-sleep and cold reboots never revert to Frame Sync ON while keeping `Sensor FPS >= USB Hz` and leaving Mode E untouched.
- **Upgrade Safety Migration & Issue #2 Fix**: Automatically clears and cleanly rewrites the 8B persistent slot on firmware version changes (or legacy `fpsOverride` / sub-8K `oc16k` hazards) while preserving feel settings; only writes LOD when actually modified to avoid 4000 Hz frame-drop spikes.
- **Triple Freeze Recovery**: Global `Ctrl+Shift+R` emergency slot clear, keyboard `Tab` + `Space`/`Enter` support on custom `ToggleSwitch`, and headless CLI `ViperConfig4.exe --clear-persist` (always power-cycle OFF ≥5 s after clearing).
- **Unified Live SPI Classification & Compatibility Notes**: Both `ViperConfig4` and `ViperBlackboxLab` share `ViperTransport.ClassifyLiveRegs` to identify all 10 locked/async states + Mode E. Charging/low-battery Mode E may temporarily revert to stock Frame Sync ON; do not modify settings in Razer Synapse after flashing (Synapse factory/profile resets `memcpy` overwrite the entire `Block_A102` including `+0x34..+0x3B`).

---

## [v1.15.00] - 2026-12-22（驱动 v1.15.00 · 兼容固件 v1.09.00，无需重刷 · 全新可自定义暗黑 UI + 三项核心防呆修复）

> **老用户必读（无需重刷固件）**：本版本为**纯驱动端更新（驱动 `v1.15.00`）**，**100% 兼容现有的 `v1.09.00` 固件**与 **`v1.09.01` 原厂回滚包**（未改动固件补丁、未改动回滚包、未改动清空持久区底层逻辑）。已经刷过 `v1.09.00` 固件的玩家直接替换新版 `ViperConfig4.exe` 即可使用，无需重刷固件！

### 一、全新可自定义暗黑 UI（方案 C · 竞技驾驶舱）与独立「⚙ 设置」页
- **告别原生白标题栏，全面重绘暗黑无边框界面**：采用无边框暗黑窗体 + 32px 自绘标题栏（支持拖动、贴边分屏与双击最大化）+ 8 方向自由缩放（自动记忆窗口尺寸，多屏最大化不遮挡任务栏）。
- **7 页清晰导航 + 新手 / 极客一键切换**：左侧 82px 图标导航栏涵盖「性能 / 传感 / 曲线 / 按键 / 实测 / 固件 / ⚙ 设置」7 个页面；新手模式精简聚焦核心参数，极客模式展开全部进阶选项；顶部 Hero 硬件状态栏实时展示固件版本、电量与核心参数，右上角保留经典粉色小猫头头像。
- **独立「⚙ 设置」页（跟随壁纸取色 + 壁纸 + 透明度）**：
  - 支持导入本地图片作为驱动背景壁纸，提供 **填充 (Cover) / 完整 (Contain) / 拉伸 (Stretch)** 3 种比例、**50%–250%** 缩放与 **X/Y 构图偏移**；
  - 支持 **根据壁纸自动提取高对比度主题色**，另附 8 套精选预设色卡与自定义取色器；
  - 提供 **壁纸暗化 / 卡片 / 边框 / 选项 / 边框流光染色** 5 项 `0%–100%` 直观透明度滑轨，且采用单帧预合成缓存，守住待机 `0.0% CPU` 零驻留红线。
- **实用体验升级与桌面零残留**：
  - 新增 **Windows「提高指针精确度（鼠标加速）」** 检测警告与一键强关开关；
  - 配置文件、软件宏存档与日志统一迁至 `%APPDATA%\ViperConfig4\`（兼容读取旧 exe 同目录配置，宏为空时不生成空文件），把 `.exe` 放桌面运行也不会弄脏桌面；
  - 保留全部 V3P / V4P 滑轨参考刻度锚点（点击刻度文字自动吸附），修复无线接收器 3 路 LED 在修改其他设置时被误覆写及下拉框白块闪烁的问题，修复按键页「导入雷云宏 (.xml)」按钮与提示文字的历史重叠问题。

### 二、三项核心安全与防呆修复
1. **回滚原厂保护与清晰说明**：
   - 点击「撤销更新 · 回滚原厂」前，若检测到补丁固件在线，驱动会自动先清空补丁写入的板载高级设置槽（防止日后重刷补丁时旧设置静默残留；若因鼠标休眠等原因清空失败，会弹窗由你决定是否继续）；
   - 「固件与更新」页新增独立 **「清空板载高级设置」** 按钮，四按钮自适应排布不拥挤；
   - 弹窗与说明均明确告知：**清空高级设置槽与回滚原厂均不会重置雷蛇原厂板载项（DPI 档位、USB 回报率、LOD 高度、角度、按键映射均会保留）**。
2. **底部 DPI 键（`0x60`）防无法关机保护**：
   - 因 Viper V4 Pro 原厂固件将底部 DPI 键复用于长按关机，改为非 DPI 功能会导致鼠标无法关机。新版默认锁定底部键仅选 DPI 类功能；试图改为其他类别或保存写入前均会弹出明确「可能导致鼠标无法关机」警示确认；
   - 按键页新增 **「一键恢复底部键默认」** 按钮，在线时直接单键写回默认 DPI 循环并恢复关机功能，不会覆盖其他 5 个按键的自定义设置（若硬件内已有非 DPI 映射，读取时会自动标红提示）。
3. **低于 8000 Hz 回报率的光标突跳防护与帧同步提示修正**：
   - **限制低回报率下开启独立高帧率 / 16K**：当 USB 回报率低于 `8000 Hz`（如 4K / 2K / 1K / 500 / 250 / 125 Hz）时，自动禁用「独立传感器 FPS 覆盖」、「16K 高频扫描」与「帧同步手动关闭」开关，彻底杜绝低回报率强开 8K/16K 引发的光标突跳；
   - **自动清理历史异常组合**：若你的鼠标之前在低于 8000 Hz 回报率下保存过独立帧率或 16K 覆盖，在驱动点一次「应用」即会自动重置为「自动跟随」并关闭 16K，同时弹窗提醒断电 5 秒以上重启生效；
   - **修正帧同步提示文案**：低于 8000 Hz 时，帧同步明确显示为 **「原生帧同步已开启（4K/2K/1K 自带分频锁相，当前固件仅 8K 支持手动关闭）」**，如实反映原厂 4K/2K/1K 原本就开启硬件帧同步锁相的事实，不再产生「只有 8K 才有帧同步」的误解；
   - 错误诊断报告新增 `LOD`、`LockRegs`、`SensorFps` 与 `RateFpsPair` 字段，方便快速定位问题。

### 三、移除运行中自动切档重训（更稳不跳帧）
- **彻底移除运行中自动切换回报率重训**：经实测排查，驱动在运行中自动来回切换回报率重训传感器锁相，可能导致锁相相位落入异常窗口从而触发瞬移。新版彻底移除了全部运行中切档重训逻辑（包括点选独立 8K/16K FPS、从关闭帧同步切回开启帧同步、恢复原厂基线与撤销/重做），改为**写入板载后统一提示「断电 5 秒以上重启后生效」**，同时在后台改为纯只读锁相健康检查。
- **减少冗余写入**：首页点「应用」时仅在实际改动 DPI / LOD 后才下发对应命令，避免改死区或回报率时无故重复写入。

---

### English Changelog (Driver `v1.15.00` · Compatible with FW `v1.09.00`, No Reflash Needed)

> **No Firmware Reflash Needed**: This is a **driver-only update (`v1.15.00`)** that remains **100% compatible with existing `v1.09.00` firmware** and the `v1.09.01` stock rollback package (no firmware patch, rollback binary, or persistent-slot firmware logic changes). Simply replace `ViperConfig4.exe` and run.

- **Brand-New Customizable Dark UI (Plan C · Aero Telemetry) & Dedicated Settings Page**:
  - Borderless dark window with custom 32px title bar, 8-way resizing, multi-monitor taskbar-safe maximize, and 7-page icon dock navigation (`Performance / Sensor / Curve / Keys & Macros / 8K Lab / Firmware / Settings`) plus Simple / Expert mode toggle.
  - New **Settings** page featuring custom background wallpaper (`Cover / Contain / Stretch`, `50%–250%` zoom, X/Y offset), adaptive accent color extraction from wallpaper (plus 8 theme presets & custom color picker), and 5 intuitive `0%–100%` opacity sliders (wallpaper dim, card, border, control, accent border glow) backed by single-frame composited caching (`0.0%` idle CPU).
  - Added Windows **"Enhance Pointer Precision" (mouse acceleration)** warning & one-click disable toggle; migrated config, macros, and logs to `%APPDATA%\ViperConfig4\` for zero desktop clutter; fixed 3-LED dongle unintended overwrite and UI layout overlaps while keeping all V3P/V4P slider preset markers.
- **Three Core Safety & Usability Fixes**:
  1. **Stock Rollback Notice & Pre-Clear**: Automatically clears the patched firmware's custom onboard advanced slot before launching the stock rollback updater (with confirmation prompt if clearing fails), adds a dedicated **Clear Adv. Settings** button on the Firmware page, and clearly states that **stock Razer onboard settings (DPI stages, polling rate, LOD, angle, button bindings) are preserved and not factory-reset**.
  2. **Bottom DPI Button (`0x60`) Power-Off Protection**: Locks the bottom button to DPI actions by default to prevent losing long-press power-off, warns on unlock and again before Flash save, highlights existing non-DPI hardware mappings in red, and adds a one-click **Reset `0x60` Default** button without affecting the other 5 buttons.
  3. **Sub-8000 Hz Cursor-Jump Guard & Accurate Frame Sync Wording**: Below `8000 Hz` polling rate, independent Sensor FPS override, 16K High-Freq, and manual Frame Sync OFF toggles are disabled; existing sub-8K overrides are automatically reset to Auto-Follow on Apply with a power-cycle prompt; Frame Sync status below 8K now accurately displays **"Native Frame Sync ON (4K/2K/1K divider lock; manual OFF is 8K-only)"**; diagnostic reports now include `LOD`, `LockRegs`, `SensorFps`, and `RateFpsPair`.
- **Removed Runtime Polling-Rate Retraining**:
  - Removed all runtime polling-rate bump retraining paths (independent 8K/16K FPS clicks, re-enabling Frame Sync from async mode, restoring baseline, and Undo/Redo) to prevent shifting the sensor phase lock into bad windows. Changes are saved to onboard Flash and prompt **"power-cycle OFF for 5+ seconds to take effect"**, paired with read-only phase-lock health logging and redundant DPI/LOD write avoidance.

---

## [v1.09.00] - 2026-12-19（驱动 v1.09.00 + 固件补丁 v1.09.00 统一版本号重磅更新）

本版本包含**驱动端全面进化（`v1.09.00`）**与**底层固件重磅修复（`v1.09.00`，版本号与驱动统一）**。老用户强烈建议用新包内的 `PatchBuilderV7.exe` 重新合成并刷入 **`FW v1.09.00`**。

### 固件补丁更新（`PatchBuilderV7.cs` → `v1.09.00`，回滚包 `v1.09.01`）
- **根治插线充电拔线切回无线后断触/指针乱跳**：解除对 Mode E（低功耗/充电过渡态 `0x0807AB0C` 等调用点）的挂钩劫持，彻底消除拔线后需重插接收器或出现双指针残影的现象。
- **硬件级 FPS 防呆**：在 `dispatch_sensor_mode` 汇编层强制保证 `传感器内部 FPS ≥ 当前 USB 轮询率`，严禁 8K 轮询下误降传感器至 4K/2K 或 4K 下误降 2K。
- **根治 `8K → 2K` 自由异步切换乱跳**：反汇编确认 Mode B/C/D 的 `b24:40` 同样为 `0x41`，在 `frameSyncOff` 分支补齐 `b24:41 == 0x11` 精确校验，从 8K 切至 2K/4K/1K 时绝不再误写分频寄存器。

### 驱动端新增功能（`ViperConfig4.exe` → `v1.09.00`）
- **原生 1-DPI 步进精调**：解除 50 步进强制取整限制，反汇编实证 V4 Pro 原生支持 `100 – 50,000` 1-DPI 精准写入；首页新增「1 步进精调」开关（勾选按 1 微调、不勾按 50 快调，手输任意整数均 1:1 写入板载）。
- **雷云风格可视化「灵敏度匹配器」+ 1-DPI 精准对齐**：独立 60fps 双轨动画向导，支持两只鼠标并排同步滑与单手先后滑，测算结果直接精确到 1 DPI 一键写入板载。
- **一键导入雷云 3 / 雷云 4 宏（`.xml`）**：「按键与宏」页新增 `⚡ 导入雷云宏 (.xml)` 按钮（支持多选批量导入），自动转换 PS/2 扫描码（含扩展键）为虚拟键码，完整还原按键/鼠标点击/毫秒级延迟。
- **USB 有线/无线热插拔自动切换**：基于 Windows 原生 `WM_DEVICECHANGE` 事件驱动（零轮询），插拔有线 USB 后 0.5 秒自动切换到当前在线的 `00E5` / `00E6` 接口。
- **内置更新器只读残留清理工具**：「固件与更新」页新增 `🧹 清理更新器残留` 一键按钮，且每次启动更新器前自动清除 `%TEMP%` 残留与源 `.exe` 只读属性，彻底解决雷蛇官方 SFX 更新器 `UnauthorizedAccessException` 启动打不开的问题。

### 底层优化与 Bug 修复
- **极致零驻留洁癖优化**：HID 设备句柄改纯按需短连接（每次读写完毕立刻 `CloseHandle`，待机 0 句柄占用）；测速定时器 `_rawUiTimer` 改按需启停；未开软件宏和实测时真正做到 **0 钩子、0 句柄、0 定时器、0.0% CPU**。
- **消除「每次开关驱动手感有差异」**：`ReadFullSnapshot()` 改为单次 `op=4` 纯读 MCU RAM 持久化槽，启动与刷新全程 **0 次 SPI 寄存器读取、0 次传感器 WAKE/SLEEP 扰动**；开发者面板新增按需「读取实时 SPI」按钮。
- **4 档「平滑组合」与回报率/帧率彻底解耦**：重构为 `① V4P 原厂柔稳 (40/32)`、`② V3P 经典均衡 (32/2)`、`③ 零死区微平滑 (0/2)`、`④ 零阻尼极限裸感 (0/0)`，点击仅改死区/落地平滑并带滑轨缓动动画，绝不擅自改动回报率、FPS 或帧同步；非 8K 帧率下自动灰化帧同步/16K 开关。
- **8K 性能优化与全源码体检**：`OnMouseHook` 秒放 `WM_MOUSEMOVE` 零分配；8K 实测改 O(1) 环形数组；修复 `ListView`/配对弹窗 `Font` 泄漏；修复按键页点应用误重写首页传感器的 Bug；修复断连写入失败时误显示「已存入板载」的文案 Bug；加宽 LOD 标签防截断。

---

## [v1.08.01] - 2026-12-18（热修）

- **修复切换回 1K / 低轮询率提示 `轮询率:FAIL` 且重启/刷新还原的 Bug**：经反汇编 `Suit2.bin`（`0x08053fb0` / `0x080543ca`）确认，此前 `SetPollingRate` 先发 `selector=0`（运行态）再发 `selector=1`（持久态），导致固件判定运行态已等于目标值而直接跳过 Flash 落盘。现改为先发 `selector=1` 一次性提交，并增加「卡在半同步状态自动短暂切邻近档脱困」与多次回读重试，同时在错误日志中记录 `PID`、目标档位与回读码。

---

## [v1.08.00] - 2026-12-18

本版本为**驱动端功能大更新**（**无需重刷固件**，鼠标固件保持 `v1.07.00` 即为最新），新增 6 键板载自定义、鼠标灵敏度配对、基础/高级软件宏引擎及一键提交错误日志功能。

### 新增功能
- **6 键板载自定义（断电/换电脑生效）**：基于 `Suit2.bin` 实证 `Class 0x02 cmd 0x0C / 0x8C`（10 字节）协议，支持左键 `0x01`、右键 `0x02`、中键 `0x03`、侧键后退 `0x04`、侧键前进 `0x05`、底部 DPI 键 `0x60` 自定义映射（鼠标键 / DPI 切换 / 常用键盘单键 / 多媒体 / 禁用与 HyperShift），内置按键 ID 白名单、防左键锁死校验与一键恢复默认。
- **基础 + 高级软件宏引擎（驱动端 · 支持托盘运行）**：新增 `MacroEngine.cs`，支持键盘录制（可选真实间隔）、手动增删与排序、绑定中键/侧键触发、单次/按住循环/切换开/关、屏蔽原键、`.v4m` 导入导出；勾选「高级模式」可编辑独立 `Tap / Down / Up`、随机延迟抖动 `±ms` 与延迟倍率缩放。开启宏后最小化自动收进系统托盘，按 `Pause` 键随时紧急停止全部宏。*(仅限常规办公及允许宏的合法场景。)*
- **鼠标灵敏度配对（Sensitivity Matcher）**：位于「8K 实测与配对」页，通过 Raw Input 自动区分 V4 Pro（`00E5/00E6`）与参考旧鼠标，支持双鼠同步横移与先后单手横移，实时换算等效目标 DPI（50 步进）并一键写入当前档位。
- **全局错误日志与一键提交（`ErrorReporter.cs`）**：自动捕获未处理异常并记录状态栏错误/警告到 `logs\viper_YYYYMMDD.log`，侧边栏新增「提交错误日志」入口，支持脱敏预览、预填 GitHub Issue 提交、一键复制发 QQ 群或导出 `.txt`。
- **「支持一下」弹窗升级**：新增闲鱼支持链接一键打开/复制、备用闲鱼主页、GitHub 开源仓库与官方 QQ 交流群 `572340722` 一键复制。

---

## [v1.07.00] - 2026-12-18

本版本重点实现 **全量板载掉电持久化（含帧同步、16K 高频与独立传感器 FPS）**，并对驱动 UI 进行大幅重构，将最常用的性能与传感器调校整合到同一首页。

### 新增功能（固件 `PatchBuilderV7.cs`）
- **帧同步开关掉电持久化**：启用 `Block_A102 +0x35` (`flags`) 的 `bit 4 (0x10)`，关闭帧同步（自由异步）后断电、重启、换电脑或切换无线均自动保持；与 16K 高频档互斥。
- **16K 高频锁相掉电持久化**：启用 `flags` 的 `bit 3 (0x08)`，仅在 8K 锁相态（`b24:40=0x41` 且 `b24:41=0x11`）下自动单字节写入 `b24:41=0x10`，不干扰 1K/2K/4K 分频。
- **传感器内部 FPS 与 USB 轮询率独立解耦（掉电持久化）**：启用 `Block_A102 +0x39`（`fpsOverride`），挂钩 `0x08052AA0..0x08052BA8` 共 8 处 `bl ModeA..E` 调用点，支持在不同 USB 轮询率下独立指定传感器内部帧率（`自动跟随` / `2000` / `4000` / `8000` / `16000 FPS`），例如 `1000 Hz` USB 轮询配合 `8000 FPS` 传感器采样，重启依然有效。
- **补丁升级与回滚包**：`PatchBuilderV7.exe` 自动生成 `v1.07.00_livehook_persist.exe`、`v1.07.01_StockRollback.exe` 与 `firmware_manifest.json`，补丁体积 `732 bytes`（46 条 32 位分支），完全向后兼容 `Block_A102` 8 字节布局。

### 驱动与界面重构（`ViperConfig4`）
- **首页一体化整合**：将原「性能与基础」与「传感器与 8K」两页合并为统一首页 **「性能与传感器」**，USB 轮询率、4 档一键手感预设与核心开关集中排布，调整更顺手。
- **自定义顺滑滑轨与开关**：新增双缓冲 `SmoothSlider` 与 `ToggleSwitch` 控件，用于调节静止死区、落地平滑与抬起/落地距离（LOD），并带有档位刻度标注与**自动防重叠排布**。
- **实时传感器 FPS 状态与一键恢复**：界面直接高亮显示当前传感器实际运行的内部 FPS（不再只显示模糊的「自动跟随」），并提供「恢复跟随」快捷操作。
- **移除 USB 轮询率行中的 `OC 16K`**：USB 2.0 高速轮询率物理上限为 8000 Hz，16K 现严格归入「传感器内部 FPS / 高频开关」下独立控制，避免概念混淆。
- **预设 ② 升级为「8K V3P 手感」**：静止死区调整为 `0x20`（`32`，对齐 V3 Pro 原厂基线），落地平滑 `02/02`；同时在滑轨上补充 **V3P** 默认档位标注，并将全界面 `V3` / `V4` 称谓统一规范为 **`V3P` / `V4P`**。
- **默认隐藏寄存器调试器**：面向普通玩家简化视觉干扰，底层 SPI 寄存器调试器默认折叠，点击右上角「高级 / 寄存器」即可展开。

### 配套文档与教程
- 新增零基础有声动画安装与刷固件教程视频（`ViperConfig4_Install_Tutorial_1080p.mp4`，`1080p @ 30fps`，随网盘发布包提供）。
- 合规发布包升级为 `ViperConfig4_v1.07.00_OpenRelease.zip`（含 `ViperConfig4.exe`、`PatchBuilderV7.exe`、`SHA256SUMS.txt`、`LICENSE`、`README.md` / `README_EN.md`，不含任何雷蛇原厂固件）。

### 问题修复
- 修复滑轨与开关背景出现纯黑矩形块的问题（改用 `CardPanel.CardBack` 绘制背景）。
- 修复卡片副标题与滑轨刻度文字重叠的问题。
- 修复在低轮询率（1K/2K）下切换传感器 FPS 时误判并错误写入 `frameSyncOff` 的问题（改为读取持久化标志位 `PersistFrameSyncOff`）。
- 修复从自由异步切回帧同步锁相态时的回弹时序（先清零 Flash 中的 `bit 4`，再触发 `4K → 8K` 40 拍软重训）。
- 修复 `PatchBuilderV7.cs` 生成 `firmware_manifest.json` 时的字符串引号转义编译错误。

---

## [v1.06.00] - 2026-12-18（首个开源版本）

`ViperConfig 4` 首个公开源码版本，提供脱离雷云（Synapse）的轻量离线驱动，以及基于 Livehook 的板载掉电持久化固件补丁框架。

### 核心功能（无需刷机即可使用）
- **原生中英双语、零外部依赖**：基于 Windows `.NET Framework 4.x`，自动跟随系统语言并支持右上角一键切换 `EN / 中`；单文件轻量运行。
- **完整基础调校**：125–8000 Hz 轮询率、1–5 档独立 X/Y DPI（100–50,000，50 步进）、对称 / 26 级非对称 LOD、休眠时间、低电阈值、无线接收器 3 路独立 LED 模式。
- **角度与动态曲线**：原生硬件角度微调（`-44° ~ +44°`）、动态灵敏度与 250 点自定义拖拽曲线。
- **8K 帧间隔与抖动实测仪**：基于 QPC + Raw Input 实时绘制帧间隔与抖动（StdDev）波形图，自动过滤停顿间隔。
- **交互保护与便捷性**：全局滚轮防误触、全局 `Ctrl+Z` 撤销 / `Ctrl+Y` 重做、`.v4p` 配置导入导出、高 DPI 暗黑主题。

### 固件补丁与高级手感（`PatchBuilderV6.cs`）
- **4 档手感模式一键切换**：
  - ① 原厂默认（官方出厂手感基准）
  - ② 8K 极脆跟手（去重落地平滑 `02/02`、关静止死区 `0x00` 与 CPI 静置降档）
  - ③ 16K 高频跟手（保留 40 拍锁相，单字节切入 `b24:0x41=0x10`）
  - ④ 自由高响应（关闭帧同步，释放异步冲劲）
- **免重启 40 拍锁相软重训**：无线模式下从自由异步切回锁相档时，自动执行 `4K → 8K` 触发原厂 40 拍 `125 µs` 锁相训练（约 0.4 秒），告别反复开关鼠标电源。
- **基础传感器参数掉电持久化**：复用原厂 `Block_A102 +0x34..+0x3B` 零引用保留区（受 CRC16 校验保护），挂载 Mode A–E 退出钩子，将静止死区、落地平滑、CPI 静置降档等设置写入板载 Flash，断电/换电脑自动重放。
- **本地合成与无损回滚**：`PatchBuilderV6.exe` 校验官方 `v1.04.01_r1` `Suit2.bin` 后在本地生成 `v1.06.00_livehook_persist.exe` 与 `v1.06.01_StockRollback.exe`（100% 逐字节原厂回滚包），仓库不包含任何雷蛇版权二进制文件。

### 开源协议与规范
- 确立 **纯非盈利 · 严禁商用 · 严禁转载 · 允许署名二次开发（二次开发同样不得商用）** 授权协议（`LICENSE` 与全部源码文件头）。
