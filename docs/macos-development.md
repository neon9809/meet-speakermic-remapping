# macOS 版开发交接

本文档用于在 Mac 上继续开发 **Speakermic 按键映射**的原生 macOS 版本。当前仓库的 `v1.0.0` 仅包含 Windows x64 实现；本文描述的是开发计划，不代表已有可运行的 Mac 构建。

## 1. 支持范围与目标

仅支持 **Google Hangouts Meet Speakermic**：

- USB VID：`0x18D1`
- USB PID：`0x8001`
- Windows 实机版本：`REV_0103`
- 其他品牌或型号的麦克风不在支持范围内

macOS 版应与 Windows 版保持一致的核心体验：

- 原生图形设置窗口，菜单栏后台运行。
- 接听键、挂断键分别有独立的单击映射和三击映射。
- 标准键菜单，以及捕获其他单个键盘键。
- 双击和三击时间窗口可调并自动保存。
- 设备拔插自动重连，配置保存在当前用户下。
- 断开、退出或更新配置时释放保持键，并取消尚未提交的延迟任务。
- GitHub Actions 自动构建 Apple Silicon / Intel 通用 `.app`。

macOS 不需要、也不应首先考虑内核驱动。优先采用用户态的 IOKit HID 与 Quartz 事件接口，不修改设备固件，不接管音频功能。

## 2. 必须保持一致的手势状态机

Windows 参考实现位于 [`../SpeakermicMapper.cs`](../SpeakermicMapper.cs) 的 `MediaKeySender.Press`、`ScheduleTripleAfterRelease` 和 `ReleaseAll`。

默认设置：

- 双击窗口：`500 ms`
- 三击窗口：`1300 ms`
- 保持释放后的三击提交延迟：`1000 ms`
- 接听键单击：播放／暂停
- 挂断键单击：扬声器输出静音
- 两个物理键的三击映射：Enter

### 2.1 单击

第一次按下立即发送一组 key-down / key-up。

### 2.2 双击保持

第二次按下与手势起点的间隔不超过双击窗口时，改为只发送 key-down，持续保持单击映射键。

### 2.3 单独三击

从第一击开始计算，第三击在三击窗口内到达时：

1. 如果第二击已经开始保持，先发送 key-up。
2. 触发该行配置的三击映射。
3. 因为发生过保持，三击映射必须等 key-up 满 1 秒后再发送。

如果三击过程中没有进入保持状态，则立即发送三击映射，不额外等待。

### 2.4 长时间保持后的提交

如果保持已经超过从首次按下起算的三击窗口：

1. 下一次按下只发送 key-up，不发送三击映射。
2. 以这次释放为新的手势起点。
3. 后续再按两下，且“释放＋后续两下”的总跨度不超过三击窗口时，触发三击映射。
4. 后续两下只用于识别手势：中间的按下不能再次开始保持，也不能额外发送单击映射。
5. 从释放满 1 秒后再发送三击映射；如果后续手势本身已经超过 1 秒，则不再额外等待。

### 2.5 安全清理

以下情况必须释放仍处于保持状态的键，并使旧的延迟提交失效：

- 设备断开。
- 应用退出。
- 用户保存新映射。
- 用户恢复默认设置。

Windows 使用递增的 `TripleGeneration` 使旧计时器失效。macOS 可使用相同的代数标记配合 `DispatchQueue.asyncAfter`，避免取消旧任务时误删新任务。

## 3. 已知 HID 数据

Windows 实机读取到的报告长度为 3 字节，包含 Report ID：

| 操作 | 原始字节 |
|---|---|
| 接听键按下 | `01 08 00` |
| 挂断键按下 | `01 04 00` |
| 按键松开 | `01 00 00` |
| 原麦克风静音键 | `01 02 00`（本工具不处理） |

设备即使被物理按住，也会在约 2 ms 内发送逻辑松开报告，因此不能实现真实长按检测，必须使用上述手势。

**Mac 首项验证工作**：`IOHIDManagerRegisterInputReportCallback` 的 `reportID` 是独立参数，`report` 缓冲区通常不再包含 Report ID。先只记录 `reportID`、长度和字节，确认 Mac 上的实际布局后再移植位判断，不要直接照搬 Windows 的 `report[1]` 下标。

## 4. 推荐原生架构

建议部署目标从 macOS 13 开始，使用 Swift 与 SwiftUI；如需支持更老系统，再单独评估菜单栏和登录项 API 的兼容性。

```text
macos/
├── Info.plist
├── build.sh
└── Sources/
    ├── main.swift
    ├── AppDelegate.swift
    ├── AppModel.swift
    ├── ContentView.swift
    ├── SpeakermicHID.swift
    ├── GestureEngine.swift
    ├── KeyboardEmitter.swift
    ├── SettingsStore.swift
    └── LoginItemManager.swift
```

这些路径是建议结构，当前仓库尚未创建这些实现文件。

### 4.1 应用与界面

- SwiftUI 设置窗口，AppKit `NSWindow` 与 `NSStatusItem` 负责窗口生命周期和菜单栏后台运行。
- 关闭设置窗口时隐藏，不退出映射服务。
- `--startup` 参数用于登录后隐藏主窗口启动。
- 界面文案必须继续明确：仅适用于 `18D1:8001` 这一款 Speakermic。
- Windows 界面参考：[`../MainForm.cs`](../MainForm.cs)。

### 4.2 HID 读取

使用 `IOHIDManager`：

- 匹配 `kIOHIDVendorIDKey = 0x18D1`、`kIOHIDProductIDKey = 0x8001`。
- 优先增加 Telephony Usage Page `0x000B` 匹配，避免打开同设备的其他 HID collection。
- 注册设备匹配、移除和输入报告回调。
- 将 manager 调度到主 RunLoop，或明确把事件转发到主线程，保证手势状态只在同一串行上下文修改。
- 只处理 Report ID `1`，分别保存接听键和挂断键上一轮状态，在按下沿触发手势。
- 原静音键报告忽略，不接管设备音频。

如果匹配不到设备，先枚举同 VID / PID 的 collection 并记录 Usage Page / Usage，再调整匹配条件；不要因此放开设备型号限制。

参考文档：

- [IOHIDManager.h — Apple Developer](https://developer.apple.com/documentation/iokit/iohidmanager_h)
- [Advances in macOS Security — WWDC19](https://developer.apple.com/videos/play/wwdc2019/701/)

### 4.3 普通键盘事件

使用 `CGEvent(keyboardEventSource:virtualKey:keyDown:)` 创建事件，并发送到 `.cghidEventTap`。

- 单击：key-down 后 key-up。
- 保持：只发送 key-down，释放时发送 key-up。
- Enter 等普通键使用 macOS `CGKeyCode`，不能直接沿用 Windows 虚拟键码。
- 捕获功能通过本地 `NSEvent.keyDown` 获取 `keyCode`。
- F13–F24、Print Screen 等 Windows 选项不能假设在 macOS 有相同键码或相同系统行为，应按 Mac 实际支持情况调整菜单。

### 4.4 媒体键差异

播放／暂停、静音、音量、上下曲不能按普通 `CGKeyCode` 处理。常见方案是构造 `NSEvent.otherEvent(with: .systemDefined, ...)`：

- subtype：`8`
- `data1` 中包含媒体键代码和按下／松开状态
- 按下状态常用 `0xA`，松开状态常用 `0xB`
- 转为 `CGEvent` 后发送

这套 `NX_SYSDEFINED` 格式属于事实上的兼容方案，并非稳定的公开媒体键 API。必须在目标 macOS 版本上实测播放／暂停和静音，并在 README 中保留兼容性说明。媒体键单击可能需要很短的 down / up 间隔，避免系统合并事件；保持与延迟逻辑仍由手势引擎控制。

### 4.5 设置与登录启动

- 映射和窗口参数可用 `UserDefaults` 保存 Codable 结构。
- 时间窗口修改后立即保存并应用。
- 映射修改可以先保存草稿，用户点击“保存并应用”后再替换正在运行的配置，避免自动保存时间窗口时意外保存未应用的映射。
- 登录启动可使用当前用户的 LaunchAgent，传入 `--startup`；或评估 `SMAppService`。无论采用哪种方式，都要测试移动 `.app` 后的行为，建议用户先放入“应用程序”目录。

## 5. 系统权限

至少需要向用户解释并验证以下权限：

1. **输入监听**：用于后台 HID 输入的场景。可使用 `IOHIDCheckAccess(kIOHIDRequestTypeListenEvent)` 检查，必要时调用 `IOHIDRequestAccess`。
2. **辅助功能／发送事件权限**：用于向其他应用发送合成键盘事件。可使用 `AXIsProcessTrustedWithOptions` 检查或请求；WWDC19 也说明了 `kIOHIDRequestTypePostEvent`。

注意：

- 自定义 HID 设备是否触发输入监听授权可能随 macOS 版本和设备类型不同，以实机结果为准。
- 不要同时反复弹出多个权限请求；提供明确的“请求权限”按钮和系统设置入口。
- 权限不足时，界面要显示具体原因，不能假装映射已生效。
- 非沙盒、用户态方案优先。辅助功能 API 与 App Sandbox 的兼容性需要单独评估，首个版本不建议同时引入沙盒限制。

参考文档：

- [AXIsProcessTrustedWithOptions — Apple Developer](https://developer.apple.com/documentation/applicationservices/1459186-axisprocesstrustedwithoptions)
- [CGEvent — Apple Developer](https://developer.apple.com/documentation/coregraphics/cgevent)

## 6. 构建与 GitHub Actions

可以不依赖 Xcode 工程文件，使用 `xcrun swiftc` 分别编译两种架构，再用 `lipo` 合并：

```bash
xcrun swiftc -O -target arm64-apple-macos13.0 \
  -framework Cocoa -framework SwiftUI -framework IOKit -framework CoreGraphics \
  macos/Sources/*.swift -o build/SpeakermicMapper-arm64

xcrun swiftc -O -target x86_64-apple-macos13.0 \
  -framework Cocoa -framework SwiftUI -framework IOKit -framework CoreGraphics \
  macos/Sources/*.swift -o build/SpeakermicMapper-x86_64

lipo -create build/SpeakermicMapper-arm64 build/SpeakermicMapper-x86_64 \
  -output build/SpeakermicMapper.app/Contents/MacOS/SpeakermicMapper
lipo -info build/SpeakermicMapper.app/Contents/MacOS/SpeakermicMapper
```

实际脚本还需：

- 创建标准 `.app` bundle 并写入 `Info.plist`。
- 设置正确的 bundle identifier、版本和最低系统版本。
- 使用 `ditto -c -k --keepParent` 打包 ZIP，保留 bundle 结构。
- 在 `macos-latest` runner 编译，上传 Artifact。
- 在 `v*` 标签 Release 中同时附上 Windows EXE 和 macOS ZIP。
- 本地及 Actions 中检查 `lipo -info` 确实包含 `arm64` 和 `x86_64`。

GitHub runner 说明：[GitHub-hosted runners reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)。

## 7. 签名、公证与分发

CI 可以先使用 ad-hoc 签名验证 bundle 的完整性：

```bash
codesign --force --deep --sign - build/SpeakermicMapper.app
codesign --verify --deep --strict --verbose=2 build/SpeakermicMapper.app
```

但 ad-hoc 签名不等同于 Developer ID 分发签名，也不包含 Apple 公证。公开下载时可能出现“无法验证开发者”等提示。

正式发布前需要单独决定：

- 是否使用 Apple Developer Program 的 Developer ID Application 证书。
- 是否在 Actions 中配置证书、专用 App 密码或 API Key，并运行 `notarytool`。
- 如何将签名 Secrets 安全地放入仓库设置，而不是提交进 Git。

不要在文档中要求用户关闭 Gatekeeper 或全局降低安全设置。

## 8. 推荐开发顺序

1. **HID 探针**：只打印匹配设备、Report ID、报告长度和字节，确认 Mac 报告布局。
2. **键盘发送探针**：分别验证 Enter、Option 和播放／暂停，不接手势。
3. **移植手势引擎**：与 UI、HID 解耦，完整实现第 2 节状态机和延迟取消。
4. **加入设置存储**：默认键、时间窗口、保存应用、恢复默认。
5. **接入 SwiftUI 与菜单栏**：状态、日志、捕获键、权限入口、登录启动。
6. **加入通用构建**：本机编译后接入 `macos-latest` Actions。
7. **实机验收**：完成下面的测试矩阵后再把 macOS 资产加入正式 Release。

## 9. 实机测试矩阵

至少覆盖 Apple Silicon；如果发布通用包，再找 Intel Mac 验证一次。

| 场景 | 操作 | 预期 |
|---|---|---|
| 单击 | 单独按一次接听键 | 只执行一次单击映射 |
| 双击保持 | 500 ms 内连按两下 | 第二击开始保持，无多余 key-up |
| 单独三击 | 1300 ms 内连按三下 | 释放保持键，释放满 1 秒后提交一次三击映射 |
| 无保持三击 | 三击在 1300 ms 内，但前两击不构成双击 | 立即提交一次三击映射 |
| 长时间保持 | 双击后等待超过 1300 ms，再按一下 | 只释放，不提交 |
| 保持后追加提交 | 上述释放后，再在 1300 ms 总跨度内按两下 | 中间无单击、无重新保持，释放满 1 秒后提交一次 |
| 追加手势超时 | 释放后等待超过 1300 ms 再按 | 不提交旧手势，重新按普通状态处理 |
| 延迟验证 | 对照释放和提交日志 | 提交时间距释放至少 1 秒 |
| 配置变更 | 保持时修改映射或恢复默认 | 旧键安全释放，旧延迟任务不提交 |
| 拔插 | 保持时拔出，再插入 | 旧键释放，自动重连，无卡键 |
| 退出 | 保持或等待延迟提交时退出 | 旧键释放，延迟任务失效 |
| 权限撤回 | 运行中撤销相关权限 | 明确提示权限不足，不假装生效 |
| 媒体键 | 播放／暂停、静音、音量 | 在目标 macOS 版本中实际生效 |
| 微信／Agent | Option 等语音键配合 Enter 提交 | 无额外 Option 单击，释放 1 秒后可提交 |

## 10. 当前 Windows 版已验证的关键经验

- 真实长按不可用，设备会立即发送逻辑松开。
- 解除保持后的中间追加按下如果仍发送 Alt，会干扰微信输入法，因此必须抑制这次单击。
- Alt 释放后立即发送 Enter，微信可能尚未退出语音输入状态；实测等待 1 秒后正常。
- 默认双击窗口 500 ms、三击窗口 1300 ms 是当前实机可用配置。
- 发布截图与日志应展示真实的延迟提交记录，避免文档与实现不一致。

这些行为都已包含在 Windows `v1.0.0` 中，Mac 版应保持一致，而不是退回较早的“第三击只释放”或“立即 Enter”逻辑。
