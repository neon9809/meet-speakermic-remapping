using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace SpeakermicMapper
{
    [Flags]
    internal enum MappedAction
    {
        None = 0,
        AnswerPressed = 1,
        AnswerReleased = 2,
        HangupPressed = 4,
        HangupReleased = 8
    }

    /// <summary>Detects both press and release edges in Report ID 1.</summary>
    internal sealed class KeyMapper
    {
        private bool _answerWasDown;
        private bool _hangupWasDown;

        public MappedAction ProcessReport(byte[] report, int length)
        {
            if (report == null || length < 2 || report.Length < 2 || report[0] != 1)
                return MappedAction.None;

            bool answerDown = (report[1] & 0x08) != 0;
            bool hangupDown = (report[1] & 0x04) != 0;
            MappedAction actions = MappedAction.None;

            if (answerDown && !_answerWasDown)
                actions |= MappedAction.AnswerPressed;
            if (!answerDown && _answerWasDown)
                actions |= MappedAction.AnswerReleased;
            if (hangupDown && !_hangupWasDown)
                actions |= MappedAction.HangupPressed;
            if (!hangupDown && _hangupWasDown)
                actions |= MappedAction.HangupReleased;

            _answerWasDown = answerDown;
            _hangupWasDown = hangupDown;
            return actions;
        }
    }

    internal sealed class AppSettings
    {
        public int AnswerKey { get; set; }
        public int HangupKey { get; set; }
        public int AnswerTripleKey { get; set; }
        public int HangupTripleKey { get; set; }
        public int DoubleClickMilliseconds { get; set; }
        public int TripleClickMilliseconds { get; set; }

        public static AppSettings CreateDefaults()
        {
            return new AppSettings
            {
                AnswerKey = NativeMethods.VK_MEDIA_PLAY_PAUSE,
                HangupKey = NativeMethods.VK_VOLUME_MUTE,
                AnswerTripleKey = 0x0D,
                HangupTripleKey = 0x0D,
                DoubleClickMilliseconds = 500,
                TripleClickMilliseconds = 1300
            };
        }

        public AppSettings Clone()
        {
            return (AppSettings)MemberwiseClone();
        }
    }

    internal static class SettingsManager
    {
        private const string SettingsKeyPath = @"Software\SpeakermicMapper";

        public static AppSettings Load()
        {
            AppSettings settings = AppSettings.CreateDefaults();
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, false))
            {
                if (key == null)
                    return settings;
                settings.AnswerKey = ValidKey(ReadInt(key, "AnswerKey", settings.AnswerKey), settings.AnswerKey);
                settings.HangupKey = ValidKey(ReadInt(key, "HangupKey", settings.HangupKey), settings.HangupKey);
                settings.AnswerTripleKey = ValidKey(ReadInt(key, "AnswerTripleKey", settings.AnswerTripleKey), settings.AnswerTripleKey);
                settings.HangupTripleKey = ValidKey(ReadInt(key, "HangupTripleKey", settings.HangupTripleKey), settings.HangupTripleKey);
                settings.DoubleClickMilliseconds = Math.Min(3000, Math.Max(100,
                    ReadInt(key, "DoubleClickMilliseconds", settings.DoubleClickMilliseconds)));
                settings.TripleClickMilliseconds = Math.Min(5000, Math.Max(300,
                    ReadInt(key, "TripleClickMilliseconds", settings.TripleClickMilliseconds)));
            }
            return settings;
        }

        public static void Save(AppSettings settings)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
            {
                if (key == null)
                    throw new InvalidOperationException("无法创建设置注册表项。");
                key.SetValue("AnswerKey", settings.AnswerKey, RegistryValueKind.DWord);
                key.SetValue("HangupKey", settings.HangupKey, RegistryValueKind.DWord);
                key.SetValue("AnswerTripleKey", settings.AnswerTripleKey, RegistryValueKind.DWord);
                key.SetValue("HangupTripleKey", settings.HangupTripleKey, RegistryValueKind.DWord);
                key.SetValue("DoubleClickMilliseconds", settings.DoubleClickMilliseconds, RegistryValueKind.DWord);
                key.SetValue("TripleClickMilliseconds", settings.TripleClickMilliseconds, RegistryValueKind.DWord);
            }
        }

        private static int ReadInt(RegistryKey key, string name, int fallback)
        {
            object value = key.GetValue(name);
            return value is int ? (int)value : fallback;
        }

        private static int ValidKey(int value, int fallback)
        {
            return value > 0 && value <= 0xFE ? value : fallback;
        }
    }

    internal static class KeyNames
    {
        public static string DisplayName(int virtualKey)
        {
            string name;
            switch (virtualKey)
            {
                case 0x0D: name = "Enter"; break;
                case 0x10: name = "Shift"; break;
                case 0x11: name = "Ctrl"; break;
                case 0x12: name = "Alt"; break;
                case 0x1B: name = "Esc"; break;
                case 0x20: name = "空格"; break;
                case 0x09: name = "Tab"; break;
                case 0x2C: name = "截屏（Print Screen）"; break;
                case 0xAD: name = "扬声器静音"; break;
                case 0xAE: name = "音量减"; break;
                case 0xAF: name = "音量加"; break;
                case 0xB0: name = "下一曲"; break;
                case 0xB1: name = "上一曲"; break;
                case 0xB2: name = "停止"; break;
                case 0xB3: name = "播放／暂停"; break;
                default: name = ((System.Windows.Forms.Keys)virtualKey).ToString(); break;
            }
            return string.Format("{0} (0x{1:X2})", name, virtualKey);
        }
    }

    internal enum ReadResult
    {
        Disconnected,
        Exit
    }

    internal sealed class MapperEngine : IDisposable
    {
        private readonly object _sync = new object();
        private readonly IntPtr _cancelEvent;
        private readonly Thread _thread;
        private AppSettings _settings;
        private MediaKeySender _activeSender;
        private bool _disposed;

        public event Action<bool, string> ConnectionChanged;
        public event Action<string> LogReceived;
        public event Action<string> FatalError;

        public MapperEngine(AppSettings settings)
        {
            _settings = settings.Clone();
            _cancelEvent = NativeMethods.CreateEvent(IntPtr.Zero, true, false, null);
            if (_cancelEvent == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法创建退出事件。");
            _thread = new Thread(Run);
            _thread.IsBackground = true;
        }

        public void Start()
        {
            _thread.Start();
        }

        public AppSettings GetSettings()
        {
            lock (_sync)
                return _settings.Clone();
        }

        public void UpdateSettings(AppSettings settings)
        {
            MediaKeySender sender;
            lock (_sync)
            {
                _settings = settings.Clone();
                sender = _activeSender;
            }
            if (sender != null)
                sender.ReleaseAll();
        }

        private void Run()
        {
            bool waitingAnnounced = false;
            try
            {
                Log("正在等待 Speakermic 电话 HID 接口…");
                while (!IsCancelled())
                {
                    HidDevice device = HidDeviceEnumerator.OpenFirstTelephonyDevice();
                    if (device == null)
                    {
                        if (!waitingAnnounced)
                        {
                            OnConnectionChanged(false, "等待设备");
                            waitingAnnounced = true;
                        }
                        NativeMethods.WaitForSingleObject(_cancelEvent, 1500);
                        continue;
                    }

                    waitingAnnounced = false;
                    using (device)
                    {
                        KeyMapper mapper = new KeyMapper();
                        MediaKeySender sender = new MediaKeySender(Log);
                        lock (_sync)
                            _activeSender = sender;
                        try
                        {
                            Log("已连接，输入报告长度：" + device.InputReportLength + " 字节");
                            OnConnectionChanged(true, device.DevicePath);
                            ReadResult result = device.ReadLoop(mapper, sender, GetSettings, Log, _cancelEvent);
                            if (result == ReadResult.Exit)
                                return;
                        }
                        finally
                        {
                            sender.Dispose();
                            lock (_sync)
                                _activeSender = null;
                            OnConnectionChanged(false, "设备已断开");
                        }
                    }

                    if (!IsCancelled())
                    {
                        Log("设备已断开，等待自动重连…");
                        NativeMethods.WaitForSingleObject(_cancelEvent, 1000);
                    }
                }
            }
            catch (Exception ex)
            {
                OnConnectionChanged(false, "运行错误");
                Action<string> handler = FatalError;
                if (handler != null)
                    handler(ex.Message);
            }
        }

        private bool IsCancelled()
        {
            return NativeMethods.WaitForSingleObject(_cancelEvent, 0) == NativeMethods.WAIT_OBJECT_0;
        }

        private void Log(string message)
        {
            Action<string> handler = LogReceived;
            if (handler != null)
                handler(message);
        }

        private void OnConnectionChanged(bool connected, string detail)
        {
            Action<bool, string> handler = ConnectionChanged;
            if (handler != null)
                handler(connected, detail);
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                    return;
                _disposed = true;
            }
            NativeMethods.SetEvent(_cancelEvent);
            if (_thread.IsAlive)
                _thread.Join(5000);
            NativeMethods.CloseHandle(_cancelEvent);
        }
    }

    internal sealed class MediaKeySender : IDisposable
    {
        private sealed class ButtonState
        {
            public ButtonState(string physicalKey)
            {
                PhysicalKey = physicalKey;
            }

            public readonly string PhysicalKey;
            public DateTime GestureStartedAt;
            public int PressCount;
            public int HeldKey;
            public bool AwaitingTripleAfterHold;
            public DateTime LastHoldReleaseAt;
            public int TripleGeneration;
        }

        private readonly object _sync = new object();
        private readonly Action<string> _log;
        private readonly ButtonState _answer = new ButtonState("接听键");
        private readonly ButtonState _hangup = new ButtonState("挂断键");

        public MediaKeySender(Action<string> log)
        {
            _log = log;
        }

        public void Process(MappedAction actions, AppSettings settings)
        {
            lock (_sync)
            {
                if ((actions & MappedAction.AnswerPressed) != 0)
                    Press(_answer, settings.AnswerKey, settings.AnswerTripleKey,
                        settings.DoubleClickMilliseconds, settings.TripleClickMilliseconds);
                if ((actions & MappedAction.HangupPressed) != 0)
                    Press(_hangup, settings.HangupKey, settings.HangupTripleKey,
                        settings.DoubleClickMilliseconds, settings.TripleClickMilliseconds);
            }
        }

        private void Press(ButtonState state, int virtualKey, int tripleKey,
            int doubleClickMilliseconds, int tripleClickMilliseconds)
        {
            DateTime now = DateTime.UtcNow;
            if (state.PressCount == 0 || now - state.GestureStartedAt >
                TimeSpan.FromMilliseconds(tripleClickMilliseconds))
            {
                state.PressCount = 1;
                state.GestureStartedAt = now;
                state.AwaitingTripleAfterHold = false;
            }
            else
            {
                state.PressCount++;
            }

            if (state.PressCount >= 3)
            {
                bool afterHold = state.AwaitingTripleAfterHold;
                bool releasedHold = state.HeldKey != 0;
                if (releasedHold)
                    ReleaseHeld(state, "三击前释放");
                string gesture = afterHold ? "解除保持后 " + tripleClickMilliseconds +
                    " 毫秒内再按两下" : tripleClickMilliseconds + " 毫秒内三击";
                if (afterHold || releasedHold)
                {
                    ScheduleTripleAfterRelease(state, tripleKey, gesture, now);
                }
                else
                {
                    SendClick((ushort)tripleKey);
                    _log(state.PhysicalKey + " → " + KeyNames.DisplayName(tripleKey) +
                        "（" + gesture + "）");
                }
                state.PressCount = 0;
                state.AwaitingTripleAfterHold = false;
                return;
            }

            // Outside an active triple gesture, a press while held means release only,
            // even after a long hold. It starts a fresh release + two-press sequence.
            if (state.HeldKey != 0)
            {
                ReleaseHeld(state, "再次按下，停止保持");
                state.PressCount = 1;
                state.GestureStartedAt = now;
                state.AwaitingTripleAfterHold = true;
                _log(state.PhysicalKey + "：在 " + tripleClickMilliseconds +
                    " 毫秒内再按两下可触发三击映射。");
                return;
            }

            // The two presses following a hold release only complete the triple gesture.
            // Suppress both another hold and an intermediate single click, which could
            // otherwise retrigger push-to-talk or change the target application's focus.
            if (state.AwaitingTripleAfterHold)
            {
                _log(state.PhysicalKey + "：已记录解除后的追加按下，再按一下触发三击映射。");
                return;
            }

            if (state.PressCount == 2 &&
                now - state.GestureStartedAt <= TimeSpan.FromMilliseconds(doubleClickMilliseconds))
            {
                SendKey((ushort)virtualKey, false);
                state.HeldKey = virtualKey;
                _log(state.PhysicalKey + " → " + KeyNames.DisplayName(virtualKey) +
                    "（" + doubleClickMilliseconds + " 毫秒内双击，开始保持）");
                return;
            }

            SendClick((ushort)virtualKey);
            _log(state.PhysicalKey + " → " + KeyNames.DisplayName(virtualKey) + "（单击）");
        }

        private void ScheduleTripleAfterRelease(ButtonState state, int tripleKey,
            string gesture, DateTime now)
        {
            int delay = Math.Max(0, 1000 - (int)(now - state.LastHoldReleaseAt).TotalMilliseconds);
            int generation = state.TripleGeneration;
            _log(state.PhysicalKey + "：已识别" + gesture + "；" +
                KeyNames.DisplayName(tripleKey) + " 将在释放后 1 秒提交。");
            if (delay == 0)
            {
                SendDelayedTriple(state, tripleKey);
                return;
            }
            new Timer(delegate
            {
                lock (_sync)
                {
                    if (generation != state.TripleGeneration)
                        return;
                    try
                    {
                        SendDelayedTriple(state, tripleKey);
                    }
                    catch (Exception ex)
                    {
                        _log(state.PhysicalKey + "延迟提交失败：" + ex.Message);
                    }
                }
            }, null, delay, Timeout.Infinite);
        }

        private void SendDelayedTriple(ButtonState state, int tripleKey)
        {
            SendClick((ushort)tripleKey);
            _log(state.PhysicalKey + " → " + KeyNames.DisplayName(tripleKey) +
                "（释放后延迟 1 秒提交）");
        }

        private void ReleaseHeld(ButtonState state, string reason)
        {
            int heldKey = state.HeldKey;
            state.HeldKey = 0;
            state.LastHoldReleaseAt = DateTime.UtcNow;
            SendKey((ushort)heldKey, true);
            _log(state.PhysicalKey + " → " + KeyNames.DisplayName(heldKey) + "（" + reason + "）");
        }

        public void ReleaseAll()
        {
            lock (_sync)
            {
                ReleaseAll(_answer);
                ReleaseAll(_hangup);
            }
        }

        private void ReleaseAll(ButtonState state)
        {
            state.PressCount = 0;
            state.AwaitingTripleAfterHold = false;
            state.TripleGeneration++;
            if (state.HeldKey == 0)
                return;
            int heldKey = state.HeldKey;
            state.HeldKey = 0;
            try
            {
                SendKey((ushort)heldKey, true);
                _log(state.PhysicalKey + " → " + KeyNames.DisplayName(heldKey) + "（安全释放）");
            }
            catch (Exception ex)
            {
                _log("释放" + state.PhysicalKey + "映射失败：" + ex.Message);
            }
        }

        public void Dispose()
        {
            ReleaseAll();
        }

        private static void SendKey(ushort virtualKey, bool keyUp)
        {
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[1];
            inputs[0].type = NativeMethods.INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = virtualKey;
            inputs[0].U.ki.dwFlags = ExtendedFlag(virtualKey) |
                (keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0);
            Send(inputs);
        }

        private static void SendClick(ushort virtualKey)
        {
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[2];
            inputs[0].type = NativeMethods.INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = virtualKey;
            inputs[0].U.ki.dwFlags = ExtendedFlag(virtualKey);
            inputs[1].type = NativeMethods.INPUT_KEYBOARD;
            inputs[1].U.ki.wVk = virtualKey;
            inputs[1].U.ki.dwFlags = ExtendedFlag(virtualKey) | NativeMethods.KEYEVENTF_KEYUP;
            Send(inputs);
        }

        private static void Send(NativeMethods.INPUT[] inputs)
        {
            int inputSize = Marshal.SizeOf(typeof(NativeMethods.INPUT));
            uint sent = NativeMethods.SendInput((uint)inputs.Length, inputs, inputSize);
            if (sent != inputs.Length)
            {
                int error = Marshal.GetLastWin32Error();
                throw new Win32Exception(error, "SendInput 返回 " + sent + "，预期为 " + inputs.Length +
                    "。" + new Win32Exception(error).Message);
            }
        }

        private static uint ExtendedFlag(ushort virtualKey)
        {
            if ((virtualKey >= 0x21 && virtualKey <= 0x28) || virtualKey == 0x2C ||
                virtualKey == 0x2D || virtualKey == 0x2E || virtualKey == 0x5B ||
                virtualKey == 0x5C || virtualKey == 0x5D || virtualKey == 0x90 ||
                virtualKey == 0xA3 || virtualKey == 0xA5)
                return NativeMethods.KEYEVENTF_EXTENDEDKEY;
            return 0;
        }
    }

    internal sealed class HidDevice : IDisposable
    {
        private IntPtr _handle;

        public HidDevice(IntPtr handle, string devicePath, int inputReportLength)
        {
            _handle = handle;
            DevicePath = devicePath;
            InputReportLength = inputReportLength;
        }

        public string DevicePath { get; private set; }
        public int InputReportLength { get; private set; }

        public ReadResult ReadLoop(KeyMapper mapper, MediaKeySender sender,
            Func<AppSettings> settingsProvider, Action<string> log, IntPtr cancelEvent)
        {
            byte[] report = new byte[InputReportLength];
            GCHandle pinnedReport = GCHandle.Alloc(report, GCHandleType.Pinned);
            IntPtr readEvent = NativeMethods.CreateEvent(IntPtr.Zero, false, false, null);
            if (readEvent == IntPtr.Zero)
            {
                pinnedReport.Free();
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法创建 HID 读取事件。");
            }

            try
            {
                IntPtr reportPointer = pinnedReport.AddrOfPinnedObject();
                NativeMethods.OVERLAPPED overlapped = new NativeMethods.OVERLAPPED();
                overlapped.hEvent = readEvent;

                while (true)
                {
                    NativeMethods.ResetEvent(readEvent);
                    overlapped.Internal = IntPtr.Zero;
                    overlapped.InternalHigh = IntPtr.Zero;
                    overlapped.Offset = 0;
                    overlapped.OffsetHigh = 0;

                    uint bytesRead;
                    bool immediate = NativeMethods.ReadFile(_handle, reportPointer, (uint)report.Length,
                        out bytesRead, ref overlapped);
                    if (!immediate)
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != NativeMethods.ERROR_IO_PENDING)
                            return ReadFailure(error, log);

                        IntPtr[] waitHandles = new IntPtr[] { readEvent, cancelEvent };
                        uint wait = NativeMethods.WaitForMultipleObjects(2, waitHandles, false,
                            NativeMethods.INFINITE);
                        if (wait == NativeMethods.WAIT_OBJECT_0 + 1)
                        {
                            NativeMethods.CancelIoEx(_handle, ref overlapped);
                            uint ignored;
                            NativeMethods.GetOverlappedResult(_handle, ref overlapped, out ignored, true);
                            return ReadResult.Exit;
                        }
                        if (wait != NativeMethods.WAIT_OBJECT_0)
                        {
                            int waitError = Marshal.GetLastWin32Error();
                            NativeMethods.CancelIoEx(_handle, ref overlapped);
                            uint ignored;
                            NativeMethods.GetOverlappedResult(_handle, ref overlapped, out ignored, true);
                            return ReadFailure(waitError, log);
                        }

                        if (!NativeMethods.GetOverlappedResult(_handle, ref overlapped, out bytesRead, false))
                        {
                            error = Marshal.GetLastWin32Error();
                            if (IsCancelled(cancelEvent) || error == NativeMethods.ERROR_OPERATION_ABORTED)
                                return ReadResult.Exit;
                            return ReadFailure(error, log);
                        }
                    }

                    if (bytesRead == 0)
                        continue;
                    int length = (int)Math.Min(bytesRead, (uint)report.Length);
                    if (length >= 1 && report[0] == 1)
                        log("HID " + DateTime.Now.ToString("HH:mm:ss.fff") + "： " + Hex(report, length));
                    MappedAction actions = mapper.ProcessReport(report, length);
                    if (actions != MappedAction.None)
                        sender.Process(actions, settingsProvider());
                }
            }
            finally
            {
                NativeMethods.CloseHandle(readEvent);
                pinnedReport.Free();
            }
        }

        private static bool IsCancelled(IntPtr cancelEvent)
        {
            return NativeMethods.WaitForSingleObject(cancelEvent, 0) == NativeMethods.WAIT_OBJECT_0;
        }

        private static ReadResult ReadFailure(int error, Action<string> log)
        {
            log("HID 读取结束：" + new Win32Exception(error).Message + "（Win32 错误 " + error + "）");
            return ReadResult.Disconnected;
        }

        private static string Hex(byte[] bytes, int length)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder(length * 3);
            for (int i = 0; i < length; i++)
            {
                if (i != 0)
                    text.Append(' ');
                text.Append(bytes[i].ToString("X2"));
            }
            return text.ToString();
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero && _handle != NativeMethods.INVALID_HANDLE_VALUE)
                NativeMethods.CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
    }

    internal static class HidDeviceEnumerator
    {
        private const uint DIGCF_PRESENT = 0x02;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;
        private const int ERROR_NO_MORE_ITEMS = 259;

        public static HidDevice OpenFirstTelephonyDevice()
        {
            Guid hidGuid;
            NativeMethods.HidD_GetHidGuid(out hidGuid);
            IntPtr deviceInfoSet = NativeMethods.SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero,
                IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (deviceInfoSet == NativeMethods.INVALID_HANDLE_VALUE)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法枚举 HID 设备。");

            try
            {
                for (uint index = 0; ; index++)
                {
                    NativeMethods.SP_DEVICE_INTERFACE_DATA interfaceData =
                        new NativeMethods.SP_DEVICE_INTERFACE_DATA();
                    interfaceData.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVICE_INTERFACE_DATA));
                    if (!NativeMethods.SetupDiEnumDeviceInterfaces(deviceInfoSet, IntPtr.Zero, ref hidGuid,
                        index, ref interfaceData))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == ERROR_NO_MORE_ITEMS)
                            return null;
                        continue;
                    }

                    string path = GetDevicePath(deviceInfoSet, ref interfaceData);
                    if (path == null || path.IndexOf("vid_18d1&pid_8001",
                        StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    IntPtr handle = NativeMethods.CreateFile(path, NativeMethods.GENERIC_READ,
                        NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE, IntPtr.Zero,
                        NativeMethods.OPEN_EXISTING, NativeMethods.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                    if (handle == NativeMethods.INVALID_HANDLE_VALUE)
                        continue;

                    int inputReportLength;
                    if (IsSpeakermicTelephony(handle, out inputReportLength))
                        return new HidDevice(handle, path, inputReportLength);
                    NativeMethods.CloseHandle(handle);
                }
            }
            finally
            {
                NativeMethods.SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }
        }

        private static string GetDevicePath(IntPtr deviceInfoSet,
            ref NativeMethods.SP_DEVICE_INTERFACE_DATA interfaceData)
        {
            uint requiredSize;
            NativeMethods.SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref interfaceData,
                IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
            if (requiredSize == 0)
                return null;

            IntPtr detail = Marshal.AllocHGlobal((int)requiredSize);
            try
            {
                Marshal.WriteInt32(detail, 0, IntPtr.Size == 8 ? 8 : 6);
                if (!NativeMethods.SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref interfaceData,
                    detail, requiredSize, out requiredSize, IntPtr.Zero))
                    return null;
                return Marshal.PtrToStringUni(detail + 4);
            }
            finally
            {
                Marshal.FreeHGlobal(detail);
            }
        }

        private static bool IsSpeakermicTelephony(IntPtr handle, out int inputReportLength)
        {
            inputReportLength = 0;
            NativeMethods.HIDD_ATTRIBUTES attributes = new NativeMethods.HIDD_ATTRIBUTES();
            attributes.Size = Marshal.SizeOf(typeof(NativeMethods.HIDD_ATTRIBUTES));
            if (!NativeMethods.HidD_GetAttributes(handle, ref attributes) ||
                attributes.VendorID != 0x18D1 || attributes.ProductID != 0x8001)
                return false;

            IntPtr preparsedData;
            if (!NativeMethods.HidD_GetPreparsedData(handle, out preparsedData))
                return false;
            try
            {
                NativeMethods.HIDP_CAPS caps = new NativeMethods.HIDP_CAPS();
                caps.Reserved = new ushort[17];
                int status = NativeMethods.HidP_GetCaps(preparsedData, ref caps);
                if (status != NativeMethods.HIDP_STATUS_SUCCESS || caps.UsagePage != 0x000B ||
                    caps.InputReportByteLength < 2)
                    return false;
                inputReportLength = caps.InputReportByteLength;
                return true;
            }
            finally
            {
                NativeMethods.HidD_FreePreparsedData(preparsedData);
            }
        }
    }

    public static class NativeMethods
    {
        public const ushort VK_VOLUME_MUTE = 0x00AD;
        public const ushort VK_MEDIA_PLAY_PAUSE = 0x00B3;
        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        public const uint INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint GENERIC_READ = 0x80000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const int ERROR_IO_PENDING = 997;
        public const int ERROR_OPERATION_ABORTED = 995;
        public const uint WAIT_OBJECT_0 = 0;
        public const uint INFINITE = 0xFFFFFFFF;
        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public UIntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public uint Offset;
            public uint OffsetHigh;
            public IntPtr hEvent;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetAttributes(IntPtr hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetPreparsedData(IntPtr hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll")]
        public static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr preparsedData, ref HIDP_CAPS capabilities);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator,
            IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet,
            IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData,
            uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFile(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr file, IntPtr buffer, uint numberOfBytesToRead,
            out uint numberOfBytesRead, ref OVERLAPPED overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr file, ref OVERLAPPED overlapped,
            out uint numberOfBytesTransferred, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(IntPtr file, ref OVERLAPPED overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateEvent(IntPtr eventAttributes, bool manualReset,
            bool initialState, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetEvent(IntPtr eventHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ResetEvent(IntPtr eventHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForMultipleObjects(uint count, IntPtr[] handles,
            bool waitAll, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint inputCount, [In] INPUT[] inputs, int inputSize);
    }
}
