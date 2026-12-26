# ViperV4ProOpenConfig

This edition only redesigns the ViperConfig4 UI. [Non-commercial use only](LICENSE).

Download the client (`ViperV4ProOpenConfig-v1.2.0.exe`) and firmware patch builder (`PatchBuilder-v1.2.0.exe`) from [Releases](https://github.com/Nuitfanee/ViperV4ProOpenConfig/releases/latest). Both filenames use the UI project's version number.

This edition keeps the nine-page redesign and integrates [upstream driver v1.13.02](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig/tree/v1.13.02). Set USB polling and sensor refresh separately in Sensitivity. In Advanced, toggle frame sync and compare live SPI with the onboard settings.

Already running Livehook `v1.13.00`? Only the client needs replacing. The builder targets firmware `v1.13.00` and stock rollback package `v1.13.99`. No firmware is distributed. When the firmware version changes or the client detects incompatible legacy settings, it migrates the advanced settings as described in the [upstream changelog](CHANGELOG.md).

If the pointer freezes in async mode, press `Ctrl+Shift+R` in the client or run `.\ViperV4ProOpenConfig-v1.2.0.exe --clear-persist` from the client's directory to clear the onboard advanced settings. Unplug USB and switch the mouse off for at least 5 seconds before restarting.

- Original repository: [ViperV4Pro-OpenConfig](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)
- Original author: [Qiye-Theideamaker](https://github.com/Qiye-Theideamaker). Co-author: loannes.
- Original project tutorial: [Bilibili](https://www.bilibili.com/video/BV1LYUezbEij)
- Original project's QQ group: 572340722
