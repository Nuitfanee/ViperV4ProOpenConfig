# ViperV4ProOpenConfig

ViperConfig4 页面重构版，仅修改原项目的 UI，出现问题找原项目，[禁止商用](LICENSE)。

在 [Releases](https://github.com/Nuitfanee/ViperV4ProOpenConfig/releases/latest) 下载客户端 `ViperV4ProOpenConfig-v1.2.0.exe` 和固件补丁生成器 `PatchBuilder-v1.2.0.exe`。两个文件名都使用 UI 项目版本号。

本版保留九页重构界面，同步[上游驱动 v1.13.02](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig/tree/v1.13.02)。在「灵敏度」分别选择 USB 回报率和传感器刷新率，在「高级」切换帧同步、核对实时 SPI 与板载设置。

已刷 Livehook `v1.13.00` 的用户只需替换客户端。补丁生成器的目标固件为 `v1.13.00`，原厂回滚包版本为 `v1.13.99`。本项目不分发固件。检测到固件版本变化或旧版异常设置时，客户端会按上游规则迁移板载高级设置。详见[上游更新日志](CHANGELOG.md)。

若切换异步模式后光标不动，在客户端按 `Ctrl+Shift+R`，或在客户端所在目录运行 `.\ViperV4ProOpenConfig-v1.2.0.exe --clear-persist`，可清空板载高级设置。然后拔下 USB 线，将鼠标底部开关关闭至少 5 秒再开机。

- 原仓库：[ViperV4Pro-OpenConfig](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)
- 原作者：[Qiye-Theideamaker](https://github.com/Qiye-Theideamaker)，共同作者：loannes
- 原项目教程：[哔哩哔哩](https://www.bilibili.com/video/BV1LYUezbEij)
- 原项目 QQ 群：572340722
