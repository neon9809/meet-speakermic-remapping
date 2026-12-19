# Speakermic 按键映射

项目地址：[neon9809/meet-speakermic-remapping](https://github.com/neon9809/meet-speakermic-remapping)

把 Google Hangouts Meet Speakermic 上两个在 Windows 中通常没有用途的物理按键，映射为可自定义的 Windows 键盘按键。

> **仅适用于这一款设备：Google Hangouts Meet Speakermic（USB VID `18D1`、PID `8001`）。不支持其他品牌或型号的麦克风。** 已测试硬件版本为 `REV_0103`。

这是一个带简洁图形界面的用户态工具：**不需要驱动、不修改固件、不修改 HID 描述符**，也不会接管设备原有的音频、麦克风静音或音量控制。

![Speakermic Mapper 设置界面](docs/screenshot.png)

## 功能

- 两个物理键均可映射为任意单个键盘键，包括 Enter、Alt、Ctrl、Shift、Print Screen、F13–F24 和媒体键。
- 标准下拉菜单始终保留播放／暂停、扬声器静音、音量、Print Screen 等常用选项，也可捕获其他键盘键。
- **单击、双击保持、三击附加键**：默认单击不改变原有媒体键用途；双击可开始保持目标键，单独三击可在时间窗口内直接触发三击映射（默认 Enter）；长时间保持后也可先解除，再连按两下触发。
- 双击窗口默认 **500 毫秒**（可调 100–3000），三击窗口默认 **1300 毫秒**（可调 300–5000）；两个时间窗口修改后立即自动保存并生效。
- 三击前发生过保持时，从映射键释放起等待 **1 秒**再发送三击映射，给语音输入法等目标应用留出状态切换时间；未进入保持状态的普通三击仍立即提交。
- 图形界面显示连接状态和运行记录，关闭窗口后仍可在系统托盘运行。
- 可随 Windows 登录自动启动，配置保存在当前用户下。
- 设备拔插自动重连；断开、退出或更改配置时自动释放仍处于按住状态的映射键，避免 Alt 等修饰键卡住。

默认配置保持原有媒体键用途：

| 物理按键 | 默认 Windows 功能 | 虚拟键 |
|---|---|---|
| 原接听键 | 播放／暂停 | `VK_MEDIA_PLAY_PAUSE` (`0xB3`) |
| 原挂断键 | 当前默认扬声器输出静音切换 | `VK_VOLUME_MUTE` (`0xAD`) |

所有映射（包括默认媒体键）都使用同一套手势逻辑。第一次按下正常执行一次单击；第二次在双击窗口内按下时开始保持。若第三次在从首次按下起算的三击窗口内到达，则先释放保持键，再执行该行配置的三击映射（默认 Enter）。若保持已经超过该窗口，下一次按下只负责释放；从这次释放开始再按两下，且这三下的总跨度不超过三击窗口，也会执行三击映射。只要提交前发生过保持，程序就会等映射键释放满 1 秒后再发送三击映射；后续手势已超过 1 秒时不再额外等待。

注意：默认挂断键控制的是**扬声器输出**，不是麦克风。

## 适用设备（仅限这一款）

已在以下实体设备上验证设备识别和默认媒体键映射：

- Google Hangouts Meet Speakermic
- USB VID：`0x18D1`
- USB PID：`0x8001`
- 已测试版本：`REV_0103`
- 操作系统：Windows 11 x64

其他硬件版本尚未逐一验证；其他品牌或型号的麦克风不在本项目支持范围内。

设备管理器中的 `USB\VID_18D1&PID_8001&REV_0103&MI_04` 可能显示黄色感叹号。该接口是 **USB DFU Runtime 固件升级接口**，与本工具无关；不要为它强制安装驱动。

## 下载与使用

1. 打开本仓库的 **Releases** 页面，下载最新版本的 `SpeakermicMapper.exe`。
2. 连接 Speakermic。
3. 双击运行，无需管理员权限，也无需安装 .NET SDK。
4. 窗口显示“Speakermic 已连接，映射已生效”后即可使用。
5. 关闭窗口只会隐藏到系统托盘；单击托盘图标可重新打开，右键可退出。

Windows 11 自带的 .NET Framework 4.x 即可运行本程序。

### 自定义按键

1. 在“原接听键”或“原挂断键”的标准下拉菜单中选择目标键；播放／暂停、静音、音量、Enter、Alt、Print Screen、F13–F24 等选项始终可以重新选择。
2. 如果菜单中没有所需按键，点击 **“捕获其他键”**，再在键盘上按下想映射的单个键。
3. 点击 **“保存并应用”**。

所有目标键都自动支持以下用法，无需选择模式：

- **按一下**：立即发送一组 key-down / key-up，保持播放／暂停、静音、Enter、Print Screen 等正常单击功能。
- **在双击窗口内连按两下**：第二次按下时发送 key-down 并持续保持。双击窗口默认 500 毫秒。
- **在三击窗口内单独连按三下**：如果第二击已经开始保持，第三击会先释放该键，并在释放满 1 秒后发送一次该行配置的三击映射，默认 Enter。三击窗口默认 1300 毫秒，从第一击开始计算。
- **长时间保持后提交**：超过三击窗口后的下一次按下只发送 key-up、解除保持；从这次释放开始再按两下，且这三下总跨度不超过三击窗口，就在释放满 1 秒后发送一次三击映射。这两下只用于识别手势，不会重新开始保持，也不会额外发送中间的单击映射。

两个时间窗口修改后会立即自动保存并生效，无需点击“保存并应用”；按键映射变更仍需点击该按钮。

例如，可将接听键的单击映射设置为 `Alt`、三击映射设置为 `Enter`：双击开始语音输入后，可以直接用三击释放 Alt 并提交；如果保持时间较长，则先按一次释放 Alt，再在 1300 毫秒内连按两下。两种路径都会等 Alt 释放满 1 秒后再发送 Enter，避免目标应用尚未退出语音输入状态。具体目标键以相应应用的快捷键设置为准。

### 与 Agent 语音交互搭配

这款麦克风可以用作 Agent 的桌面语音交互入口：把接听键或挂断键映射为所用 Agent、输入法或语音工具指定的语音输入快捷键，通过双击保持、三击提交进行语音输入；长时间保持后，也可先解除保持，再连按两下提交。另一个物理键仍可映射为 Enter、Print Screen、播放／暂停等功能。

本项目只负责发送标准 Windows 键盘输入，不处理音频识别，也不绑定某个特定 Agent；目标应用必须支持通过键盘快捷键触发语音输入。

当前版本映射单个虚拟键，不映射组合键。捕获 `Esc` 也会将其作为目标键；如需取消捕获，再次点击该目标键框即可。

### 开机自动启动

勾选主界面的 **“登录 Windows 时自动启动”**，或右键托盘图标勾选 **“开机自动启动”**。设置写入当前 Windows 用户的启动项，无需管理员权限；下次登录时通过 `--startup` 参数只在系统托盘中运行。取消勾选即可关闭自启动。

程序内置单实例检查，避免多个副本重复发送按键。它依赖当前交互式桌面，锁屏或其他 Windows 会话中的行为不在支持范围内。

## 本地编译

在 Windows x64 上运行：

```bat
build.cmd
```

脚本调用 Windows 自带的 .NET Framework C# 编译器，输出：

```text
build\SpeakermicMapper.exe
```

不需要安装 Visual Studio、.NET SDK 或第三方 NuGet 包。

## GitHub Actions 自动构建

工作流位于 [`.github/workflows/build.yml`](.github/workflows/build.yml)：

- 推送到 `main`、提交 Pull Request 或手动触发：编译 Windows x64 EXE，并上传为 Actions Artifact。
- 推送以 `v` 开头的版本标签：编译并自动创建 GitHub Release，附上 EXE、README 和许可证。

发布新版本：

```bat
git tag v1.0.0
git push origin v1.0.0
```

将示例中的版本号替换为实际版本号即可。

## 实现原理

- 通过 SetupAPI 枚举 HID 设备，并核对 VID `0x18D1`、PID `0x8001`。
- 通过 HID preparsed data / caps 限定 Telephony Usage Page `0x000B`，避免打开同设备的其他 HID collection。
- 使用共享读取和重叠 I/O 读取原始输入报告。
- 只处理 Report ID `1`，分别保存两个按键的上一轮状态，检测按下沿和松开沿。
- 普通按下沿发送一组 key-down / key-up；在双击窗口内第二次按下时改为发送 key-down 并保持；在三击窗口内第三次按下时先释放保持键，再发送一次独立的三击映射；超过该窗口后，下一次按下只释放，并从这次释放开始识别“再按两下”的后续三击手势。
- 发生过保持的三击通过一次性计时器延迟提交，确保从 key-up 起至少等待 1 秒；没有保持过的普通三击立即提交。断开、退出或更新配置会使尚未提交的延迟任务失效。
- 对方向键、右侧 Alt / Ctrl 等按键设置相应的 `KEYEVENTF_EXTENDEDKEY`。
- 支持取消未完成读取、设备拔插自动重连，以及退出和断开时释放按住键。
- 使用 WinForms 设置窗口和系统托盘，设置保存在 `HKCU\Software\SpeakermicMapper`，自启动使用当前用户的 `Run` 键。

实测输入报告长度为 3 字节：

| 操作 | 原始字节（含 Report ID） |
|---|---|
| 接听键按下 | `01 08 00` |
| 挂断键按下 | `01 04 00` |
| 按键松开 | `01 00 00` |
| 原麦克风静音键 | `01 02 00`（本工具不处理） |

虽然报告包含独立的按下和松开状态，但实测物理按住按键时，设备仍会在约 2 毫秒内立即发送逻辑松开报告，因此**无法检测真实长按**。本工具改用双击保持手势：第二次按下开始保持目标键；三击窗口内的第三次按下会释放并触发独立映射。保持超过该窗口后，下一次按下只解除保持，随后在规定时间内再按两下也可触发。默认双击和三击时间窗口分别为 500 毫秒和 1300 毫秒。

## 问题反馈

提交 Issue 时，请附上：

- Windows 版本和系统架构；
- 设备管理器中的硬件 ID 和设备版本；
- 主界面“运行记录”的完整内容；
- 两个按键的目标键、触发方式，以及问题是否每次都能复现。

请不要将 `MI_04` 的 DFU 驱动警告当作本工具的故障。

## 开发计划

- **macOS 原生版本**：计划使用 SwiftUI、IOKit HID 和 Quartz 键盘事件，复用单击、双击保持、三击及释放后延迟 1 秒提交的完整手势规则，并通过 GitHub Actions 构建 Apple Silicon / Intel 通用 `.app`。macOS 需要用户授予输入监听和辅助功能权限；签名与公证方式另行评估。
- 当前 `v1.0.0` **仅发布 Windows x64 版本**，尚不包含可运行的 macOS 构建。

在 Mac 上继续开发所需的手势状态机、HID 报告布局、系统权限、媒体键差异、通用构建与实机测试清单，见 [macOS 版开发交接文档](docs/macos-development.md)。

## English summary

A dependency-free Windows x64 GUI mapper designed only for the Google Hangouts Meet Speakermic (`18D1:8001`). Each physical button supports independent single-click and triple-click mappings, using standard key menus or capture for any single keyboard key. The device emits a logical release immediately even while physically held, so true hold detection is not possible. Instead, a double click within a configurable 500 ms window holds the single-click key down. A standalone triple click within a configurable 1300 ms window releases that key and triggers the separate triple-click mapping (Enter by default). After a longer hold, the next press only releases it; two further presses within 1300 ms of that release trigger the triple-click mapping without starting another hold or emitting an intermediate single-click mapping. Whenever a hold was released, submission waits until one full second has elapsed since key-up, giving dictation applications time to leave push-to-talk mode; a triple without a hold submits immediately. Pending submissions are cancelled on disconnect, exit, or settings changes. This supports media controls, Print Screen, and push-to-talk voice input with optional automatic submission for Agent or dictation applications. Defaults are Answer = Play/Pause and Hang up = speaker output mute. It includes tray status, per-user settings, logon startup, automatic reconnect, and safe key release on disconnect or exit. No driver or firmware modification is required.

## 许可证

[MIT](LICENSE)
