# 双屏鼠标对齐 · Dual Screen Cursor Alignment

**Windows 双屏工具 · 仅限非商业用途 / Noncommercial use only**

横屏和竖屏一高一低，或者像素密度差得很多，鼠标过屏时容易突然跳高或跳低。这个托盘工具用两条实际水平线校准过屏位置，适合保留副屏原生分辨率的横屏＋竖屏组合。

[English](#english)

## 下载与使用

从 [GitHub Releases](https://github.com/53Wusan/dual-screen-cursor-alignment/releases/latest) 下载 `DualScreenCursorAlignment-版本号-win-x64.zip`，解压并运行 `DualScreenCursorAlignment.exe`。适用于 Windows x64，需要 .NET Framework 4.8。当前版本在 Windows 11 x64 的左右双屏扩展桌面上验证。

在 Windows 显示设置里选择「扩展这些显示器」。让两块屏左右相邻，且边缘有一段重叠。若旧版仍在运行，先用它的托盘菜单退出，再打开新版。旧校准可继续使用。

### 四步校准

先想象两条平行于桌面的线穿过两块屏。把两条线都选在**实体屏幕共同覆盖的高度范围**内，一条靠上，一条靠下，尽量拉开。每步移动鼠标后，按 **Ctrl + Alt + F8** 记录。

| 步骤 | 鼠标放在哪里 |
| --- | --- |
| 1 · 左屏上方 | 在左屏右边框附近选一个较高的点，右屏也要覆盖这个高度。 |
| 2 · 右屏上方 | 从第 1 步的点向右想象一条水平线，把鼠标放在这条线到达右屏左边框的位置。 |
| 3 · 左屏下方 | 回到左屏右边框附近，在两块屏都覆盖的范围内选一个明显更低的点。 |
| 4 · 右屏下方 | 从第 3 步的点向右想象一条水平线，把鼠标放在这条线到达右屏左边框的位置。 |

两屏上的配对点应当**离桌面一样高**。例如左屏从顶部数到约三分之一的位置，水平移过去，可能落在右屏从顶部数到一半的位置。按眼前的水平线找点即可，离边框的横向距离不影响计算。

校准完成后会自动保存并启用。用 **Ctrl + Alt + F9** 暂停或恢复。右下角 **EN / CN** 可切换界面与托盘菜单语言。关闭窗口会收进托盘，彻底结束运行请在托盘菜单中选「退出」。

### 登录 Windows 时自动启动

勾选窗口底部或托盘菜单的 **登录 Windows 时启动**。下次登录当前 Windows 账号时，程序会直接进入托盘并加载已保存的校准。取消勾选即可关闭。若移动了 EXE，请从新位置运行并重新勾选。

## 原理与占用

程序以屏幕顶部为零点，分别记录左右屏上两条参考线的纵向像素坐标。以两条参考线的像素间距之比作为比例，按公式 `右屏 Y = 右屏上方 Y + (左屏 Y − 左屏上方 Y) × 比例` 换算。反向过屏使用逆变换。

启用时通过 Win32 `WH_MOUSE_LL` 接收移动事件，只有越过左右屏交界才改写光标落点。若目标屏没有覆盖对应的实际高度，光标会停在原屏边缘。暂停时卸载鼠标钩子。程序不修改分辨率或缩放，不联网、不记录日常鼠标轨迹。

本机单次实测（Windows 11 x64，已启用并收进托盘，约 8 秒无主动移动鼠标）：工作集约 **38 MiB**，私有内存约 **27 MiB**，CPU 时间约 **0.11 秒**（20 逻辑处理器的整机口径约 **0.07%**）。裸 EXE 约 **55 KiB**，使用系统自带的 .NET Framework 运行时。活跃移动时的占用取决于鼠标事件频率和设备。

校准和语言保存在 `%LOCALAPPDATA%\DualScreenCursorAlignment\` 下的 `calibration.txt` 和 `language.txt`。调整了实体摆放位置后请重新校准。分辨率或显示器组合改变时，程序会要求重新校准。

## 文件与构建

| 文件 | 用途 |
| --- | --- |
| `Program.cs` | WinForms 窗口、托盘菜单、中英文界面、校准流程、全局快捷键和本地设置。 |
| `Alignment.cs` | 显示器检测、高度换算、Win32 鼠标钩子和原生 API 声明。 |
| `app.ico` | 多尺寸图标，嵌入 EXE，并用于窗口与托盘。 |
| `app.manifest` | 声明每屏 DPI 感知，以当前用户权限运行。 |
| `build.ps1` | 用 Windows .NET Framework C# 编译器构建，可同时打包 ZIP 和 SHA-256 文件。 |
| `.gitignore` | 排除本地生成的可执行文件和 `dist/`。 |
| `README.md` / `LICENSE` | 使用与构建说明，以及完整许可文本。 |

在项目目录运行 `./build.ps1`，输出位于 `dist/`。运行 `./build.ps1 -Package` 同时生成 Windows x64 ZIP 和对应的 `.sha256` 文件。

## 杀毒软件与许可

发布包中的 EXE **未做代码签名，也未做杀毒软件白名单配置或申请**。Windows Defender SmartScreen 或其他安全软件可能提示未知发布者。可对照 Releases 上的 SHA-256 核验 ZIP，也可以审阅源码后自己构建。关于下载提示，可参阅 [微软 SmartScreen 说明](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)。

**禁止商用。** 源代码与发布包采用 [PolyForm Noncommercial 1.0.0](LICENSE)。可按许可条款用于非商业用途，也可以在条款允许的范围内修改和分发。

## English

**Dual Screen Cursor Alignment** is a Windows tray utility that keeps the pointer at the same physical height when crossing between two side-by-side displays. Keep each monitor at its native resolution, including portrait displays.

Download the Windows x64 ZIP from [GitHub Releases](https://github.com/53Wusan/dual-screen-cursor-alignment/releases/latest), extract it and run `DualScreenCursorAlignment.exe`. It requires .NET Framework 4.8 and was tested on Windows 11 x64. In Windows Display settings, use an extended desktop with exactly two adjacent displays whose edges overlap. Exit an older copy from the tray before opening the new one. The existing calibration format is preserved.

### Calibrate

Pick two widely spaced horizontal lines within the height physically shared by the screens. After placing the pointer in each step, press **Ctrl + Alt + F8**.

| Step | Where to place the pointer |
| --- | --- |
| 1 · Left, upper line | Choose a high point near the left screen’s right bezel that the right screen also physically reaches. |
| 2 · Right, upper line | Follow an imaginary horizontal line from step 1 and mark the point where it reaches the right screen’s left bezel. |
| 3 · Left, lower line | Return to the left screen and choose a clearly lower point, still within the height shared by the two screens. |
| 4 · Right, lower line | Follow the same horizontal line from step 3 to the right screen and mark that point. |

Each matching pair should be **the same height above your desk**. A point one-third down the left screen might be halfway down the right screen. The horizontal distance from the bezel is irrelevant.

Calibration is saved and enabled after step 4. Press **Ctrl + Alt + F9** to pause or resume. Use **EN / CN** in the bottom right to switch the interface and tray menu language. Closing the window sends it to the tray. Select **Exit** in the tray menu to stop the app.

### Start with Windows

Select **Start when I sign in to Windows** in the window or tray menu. At your next Windows sign-in the app opens in the tray and loads your saved calibration. Clear the option to turn it off. If you move the EXE, run it from its new location and enable the option again.

### Implementation and footprint

The two calibration pairs determine a scale and offset between the monitors’ local Y coordinates. The Win32 low-level mouse hook (`WH_MOUSE_LL`) changes the pointer position only at the shared boundary. Where the target screen has no physical overlap, the pointer stays at the source screen edge. Pausing removes the hook. The utility does not change display settings, connect to the network, or log mouse paths.

One local sample on Windows 11 x64 with alignment enabled, the window in the tray and no deliberate mouse movement for about eight seconds: **38 MiB** working set, **27 MiB** private memory, and **0.11 seconds** of CPU time (about **0.07%** of total capacity across 20 logical CPUs). The executable is about **55 KiB** and uses the system .NET Framework runtime. Usage during movement varies with input frequency and hardware.

`Program.cs` contains the app, UI, tray, hotkeys and local settings. `Alignment.cs` contains display detection, cross-screen geometry and Win32 interop. `app.ico` provides the executable and tray icon. `app.manifest` declares per-monitor DPI awareness and standard-user execution. `build.ps1` compiles into `dist/`. Run `./build.ps1 -Package` to also create a ZIP and SHA-256 checksum. `.gitignore` excludes build output. [LICENSE](LICENSE) contains the full license.

### Antivirus and license

The executable is unsigned and has not been added or submitted to any antivirus allowlist. Windows Defender SmartScreen or other security software may show an unknown-publisher warning. Compare the ZIP’s SHA-256 with the release checksum, or review and build from source. See [Microsoft’s SmartScreen documentation](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation).

**Noncommercial use only.** Distributed under [PolyForm Noncommercial 1.0.0](LICENSE).
