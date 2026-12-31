using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;

namespace PulsePad
{
    public sealed class ControllerStatus
    {
        public bool Connected { get; set; }
        public int Slot { get; set; }
        public int BatteryPercent { get; set; }
        public string Backend { get; set; }
        public PadSnapshot State { get; set; }
    }

    public interface IControllerBackend : IDisposable
    {
        string Name { get; }
        /// <summary>Returns true when a fresh state was read. Returns false when no controller is connected.</summary>
        bool Poll(int preferredSlot, out int slot, out PadSnapshot state, out int batteryPercent);
    }

    public static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct XInputGamepad
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XInputState
        {
            public uint dwPacketNumber;
            public XInputGamepad Gamepad;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XInputVibration
        {
            public ushort wLeftMotorSpeed;
            public ushort wRightMotorSpeed;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XInputBatteryInformation
        {
            public byte BatteryType;
            public byte BatteryLevel;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RawInputDevice
        {
            public ushort UsagePage;
            public ushort Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RawInputDeviceList
        {
            public IntPtr Device;
            public uint Type;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RawInputHeader
        {
            public uint Type;
            public uint Size;
            public IntPtr Device;
            public IntPtr WParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RawInputHid
        {
            public RawInputHeader Header;
            public uint SizeHid;
            public uint Count;
            public byte RawData;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Point
        {
            public int X;
            public int Y;
            public Point(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Msg
        {
            public IntPtr HWnd;
            public uint Message;
            public IntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public Point Pt;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Input
        {
            public uint Type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
            [FieldOffset(0)] public HardwareInput Hardware;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MouseInput
        {
            public int Dx;
            public int Dy;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HardwareInput
        {
            public uint Msg;
            public ushort ParamL;
            public ushort ParamH;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi, ExactSpelling = true)]
        public static extern IntPtr GetProcAddress(IntPtr module, string procName);

        [DllImport("kernel32.dll")]
        public static extern bool FreeLibrary(IntPtr module);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint code, uint mapType);

        [DllImport("user32.dll")]
        public static extern uint SendInput(uint count, [In] Input[] inputs, int size);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        public static extern uint GetRawInputData(IntPtr rawInput, uint command, IntPtr data, ref uint size, uint headerSize);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder text, int maxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hwnd, uint command);

        [DllImport("user32.dll")]
        public static extern IntPtr GetParent(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        public static extern IntPtr GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        public static extern bool PeekMessage(out Msg msg, IntPtr hwnd, uint filterMin, uint filterMax, uint remove);

        [DllImport("user32.dll")]
        public static extern bool TranslateMessage(ref Msg msg);

        [DllImport("user32.dll")]
        public static extern IntPtr DispatchMessage(ref Msg msg);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern int GetKeyNameText(int scanCode, System.Text.StringBuilder name, int maxCount);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vk);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetThreadDesktop(uint threadId);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern bool CloseDesktop(IntPtr desktop);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindowDesktopName(IntPtr desktop, System.Text.StringBuilder name, uint size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetUserObjectInformation(IntPtr obj, int index, System.Text.StringBuilder info, uint length, out uint needed);
    }

    public sealed class XInputBackend : IControllerBackend
    {
        private delegate uint XInputGetState(uint index, out NativeMethods.XInputState state);
        private delegate uint XInputGetBattery(uint index, byte type, out NativeMethods.XInputBatteryInformation battery);
        private IntPtr module;
        private XInputGetState getState;
        private XInputGetBattery getBattery;

        public string Name { get; private set; }

        public XInputBackend()
        {
            foreach (string file in new string[] { "xinput1_4.dll", "xinput1_3.dll", "xinput9_1_0.dll" })
            {
                module = NativeMethods.LoadLibrary(file);
                if (module == IntPtr.Zero) continue;
                IntPtr p = NativeMethods.GetProcAddress(module, "XInputGetState");
                if (p == IntPtr.Zero) { NativeMethods.FreeLibrary(module); module = IntPtr.Zero; continue; }
                getState = (XInputGetState)Marshal.GetDelegateForFunctionPointer(p, typeof(XInputGetState));
                IntPtr bp = NativeMethods.GetProcAddress(module, "XInputGetBatteryInformation");
                if (bp != IntPtr.Zero) getBattery = (XInputGetBattery)Marshal.GetDelegateForFunctionPointer(bp, typeof(XInputGetBattery));
                Name = file;
                break;
            }
        }

        public bool Poll(int preferredSlot, out int slot, out PadSnapshot state, out int batteryPercent)
        {
            state = null;
            slot = -1;
            batteryPercent = -1;
            if (getState == null) return false;
            int start = preferredSlot >= 0 && preferredSlot <= 3 ? preferredSlot : 0;
            for (int n = 0; n < 4; n++)
            {
                uint idx = (uint)((start + n) & 3);
                NativeMethods.XInputState raw;
                if (getState(idx, out raw) != 0) continue;
                state = new PadSnapshot
                {
                    Connected = true, Packet = raw.dwPacketNumber, Buttons = raw.Gamepad.wButtons,
                    LeftTrigger = raw.Gamepad.bLeftTrigger, RightTrigger = raw.Gamepad.bRightTrigger,
                    LeftX = raw.Gamepad.sThumbLX, LeftY = raw.Gamepad.sThumbLY,
                    RightX = raw.Gamepad.sThumbRX, RightY = raw.Gamepad.sThumbRY
                };
                slot = (int)idx;
                if (getBattery != null)
                {
                    NativeMethods.XInputBatteryInformation info;
                    if (getBattery(idx, 0, out info) == 0 && info.BatteryType != 0)
                    {
                        batteryPercent = info.BatteryLevel == 1 ? 25 : info.BatteryLevel == 2 ? 50 : info.BatteryLevel == 3 ? 75 : info.BatteryLevel == 4 ? 100 : -1;
                    }
                }
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            if (module != IntPtr.Zero) NativeMethods.FreeLibrary(module);
            module = IntPtr.Zero;
            getState = null;
            getBattery = null;
        }
    }

    /// <summary>
    /// Fallback for DirectInput-only controllers. It registers for raw HID input on a hidden
    /// message-only window, decodes common gamepad report layouts and caches the latest report.
    /// This is a heuristic fallback, not a full DirectInput mapping UI.
    /// </summary>
    public sealed class RawHidBackend : IControllerBackend
    {
        private sealed class DeviceInfo
        {
            public IntPtr Handle;
            public int ReportLength;
            public int DpadOffset = -1;
            public int AxisStart = -1;
            public int ButtonOffset = -1;
            public bool Bluetooth;
            public byte[] Latest;
            public long LastSeenTicks;
            public bool IsXbox360;
            public bool IsDualShock;
        }

        private readonly Dictionary<IntPtr, DeviceInfo> devices = new Dictionary<IntPtr, DeviceInfo>();
        private readonly object gate = new object();
        private Thread thread;
        private volatile bool stopRequested;
        private int detectedCount;

        public string Name { get { return "Raw HID（兼容回退）"; } }

        private static long NowMs()
        {
            return (long)(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
        }

        public RawHidBackend()
        {
            // A message-only window is created on the polling thread so GetRawInputData can run.
        }

        public void Start()
        {
            if (thread != null) return;
            stopRequested = false;
            thread = new Thread(ThreadProc);
            thread.IsBackground = true;
            thread.Name = "PulsePad Raw HID";
            thread.Start();
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hwnd);

        private const int WM_INPUT = 0x00FF;
        private IntPtr hwnd;

        private void ThreadProc()
        {
            try
            {
                hwnd = CreateWindowExW(0, "STATIC", "PulsePadInputSink", 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (hwnd == IntPtr.Zero) return;
                NativeMethods.RawInputDevice[] rid = new NativeMethods.RawInputDevice[1];
                rid[0].UsagePage = 0x01; // Generic desktop
                rid[0].Usage = 0x05;     // Game pad
                rid[0].Flags = 0x00000100; // RIDEV_INPUTSINK, receive even when unfocused
                rid[0].Target = hwnd;
                NativeMethods.RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(NativeMethods.RawInputDevice)));
                while (!stopRequested)
                {
                    NativeMethods.Msg msg;
                    while (NativeMethods.PeekMessage(out msg, IntPtr.Zero, 0, 0, 1))
                    {
                        if (msg.Message == WM_INPUT) ProcessRawInput(msg.LParam);
                        NativeMethods.TranslateMessage(ref msg);
                        NativeMethods.DispatchMessage(ref msg);
                    }
                    Thread.Sleep(4);
                }
            }
            catch { }
            finally
            {
                if (hwnd != IntPtr.Zero) { DestroyWindow(hwnd); hwnd = IntPtr.Zero; }
            }
        }

        private void ProcessRawInput(IntPtr handle)
        {
            uint size = 0;
            uint headerSize = (uint)Marshal.SizeOf(typeof(NativeMethods.RawInputHeader));
            if (NativeMethods.GetRawInputData(handle, 0x10000003, IntPtr.Zero, ref size, headerSize) != 0 || size == 0) return;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (NativeMethods.GetRawInputData(handle, 0x10000003, buffer, ref size, headerSize) != size) return;
                NativeMethods.RawInputHeader header = (NativeMethods.RawInputHeader)Marshal.PtrToStructure(buffer, typeof(NativeMethods.RawInputHeader));
                if (header.Type != 2) return;
                int hidSize = Marshal.SizeOf(typeof(NativeMethods.RawInputHid)) - 1;
                if (size <= hidSize) return;
                NativeMethods.RawInputHid hid = (NativeMethods.RawInputHid)Marshal.PtrToStructure(buffer, typeof(NativeMethods.RawInputHid));
                int reportLength = (int)(size - hidSize);
                if (hid.SizeHid == 0 || reportLength <= 0 || reportLength > 4096 || hid.SizeHid > reportLength) return;
                byte[] report = new byte[reportLength];
                Marshal.Copy(IntPtr.Add(buffer, hidSize), report, 0, reportLength);
                lock (gate)
                {
                    DeviceInfo info;
                    if (!devices.TryGetValue(header.Device, out info))
                    {
                        if (devices.Count >= 8) return;
                        info = new DeviceInfo { Handle = header.Device, ReportLength = reportLength };
                        devices.Add(header.Device, info);
                        detectedCount++;
                    }
                    info.Latest = report;
                    info.LastSeenTicks = NowMs();
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static bool IsXbox360Report(byte[] r)
        {
            if (r.Length < 14 || r[0] != 0x00) return false;
            // Common wired Xbox 360 HID report: [0]=0, [1]=0x14, buttons at 2..3, triggers 4..5, sticks 6..13.
            return r[1] == 0x14 && r.Length == 14;
        }

        public bool Poll(int preferredSlot, out int slot, out PadSnapshot state, out int batteryPercent)
        {
            state = null;
            slot = -1;
            batteryPercent = -1;
            if (detectedCount == 0) return false;
            long now = NowMs();
            byte[] copy = null;
            lock (gate)
            {
                DeviceInfo best = null;
                foreach (DeviceInfo d in devices.Values)
                {
                    if (now - d.LastSeenTicks > 1000) continue;
                    if (d.Latest == null) continue;
                    // Prefer the most recently updated supported report.
                    if (best == null || d.LastSeenTicks > best.LastSeenTicks) best = d;
                }
                if (best == null) return false;
                copy = (byte[])best.Latest.Clone();
                slot = 4;
            }
            if (copy.Length == 14 && copy[0] == 0x00 && copy[1] == 0x14)
            {
                ushort buttons = (ushort)(copy[2] | (copy[3] << 8));
                // Raw HID XInput button bits differ from XInput's bit layout.
                ushort mapped = 0;
                if ((buttons & 0x1000) != 0) mapped |= 0x1000; // A
                if ((buttons & 0x2000) != 0) mapped |= 0x2000; // B
                if ((buttons & 0x4000) != 0) mapped |= 0x4000; // X
                if ((buttons & 0x8000) != 0) mapped |= 0x8000; // Y
                if ((buttons & 0x0100) != 0) mapped |= 0x0100; // LB
                if ((buttons & 0x0200) != 0) mapped |= 0x0200; // RB
                if ((buttons & 0x0020) != 0) mapped |= 0x0020; // Back
                if ((buttons & 0x0010) != 0) mapped |= 0x0010; // Start
                if ((buttons & 0x0040) != 0) mapped |= 0x0040; // L3
                if ((buttons & 0x0080) != 0) mapped |= 0x0080; // R3
                if ((buttons & 0x0001) != 0) mapped |= 0x0001; // DPad Up
                if ((buttons & 0x0002) != 0) mapped |= 0x0002;
                if ((buttons & 0x0004) != 0) mapped |= 0x0004;
                if ((buttons & 0x0008) != 0) mapped |= 0x0008;
                state = new PadSnapshot
                {
                    Connected = true, Packet = 0, Buttons = mapped, LeftTrigger = copy[4], RightTrigger = copy[5],
                    LeftX = (short)(copy[6] | (copy[7] << 8)), LeftY = (short)(copy[8] | (copy[9] << 8)),
                    RightX = (short)(copy[10] | (copy[11] << 8)), RightY = (short)(copy[12] | (copy[13] << 8))
                };
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            stopRequested = true;
            if (thread != null && thread.IsAlive) thread.Join(300);
            thread = null;
        }
    }

    /// <summary>
    /// All user-facing output goes through SendInput. It never takes over the foreground window.
    /// </summary>
    public sealed class SendInputSink : IOutputSink
    {
        private readonly object sendGate = new object();
        private bool anyDispatched;
        private uint failedCount;
        public uint FailedCount { get { return failedCount; } }

        private void SendKeyboard(int vk, bool up)
        {
            ushort scan = (ushort)NativeMethods.MapVirtualKey((uint)vk, 0);
            NativeMethods.Input input = new NativeMethods.Input();
            input.Type = 1; // INPUT_KEYBOARD
            input.U.Keyboard.VirtualKey = (ushort)vk;
            input.U.Keyboard.ScanCode = scan;
            input.U.Keyboard.Flags = (uint)((up ? 0x0002 : 0) | (KeyNames.IsExtended(vk) ? 0x0001 : 0));
            NativeMethods.Input[] arr = new NativeMethods.Input[] { input };
            if (NativeMethods.SendInput(1, arr, Marshal.SizeOf(typeof(NativeMethods.Input))) != 1) failedCount++;
            else anyDispatched = true;
        }

        private void SendMouse(uint flags, uint mouseData)
        {
            NativeMethods.Input input = new NativeMethods.Input();
            input.Type = 0;
            input.U.Mouse.Flags = flags;
            input.U.Mouse.MouseData = mouseData;
            NativeMethods.Input[] arr = new NativeMethods.Input[] { input };
            if (NativeMethods.SendInput(1, arr, Marshal.SizeOf(typeof(NativeMethods.Input))) != 1) failedCount++;
            else anyDispatched = true;
        }

        public void KeyDown(int virtualKey) { lock (sendGate) SendKeyboard(virtualKey, false); }
        public void KeyUp(int virtualKey) { lock (sendGate) SendKeyboard(virtualKey, true); }

        public void MouseButtonDown(int button)
        {
            uint flag, data = 0;
            switch (button)
            {
                case (int)MouseCode.Right: flag = 0x0008; break;
                case (int)MouseCode.Middle: flag = 0x0020; break;
                case (int)MouseCode.X1: flag = 0x0080; data = 1; break;
                case (int)MouseCode.X2: flag = 0x0080; data = 2; break;
                default: flag = 0x0002; break;
            }
            lock (sendGate) SendMouse(flag, data);
        }

        public void MouseButtonUp(int button)
        {
            uint flag, data = 0;
            switch (button)
            {
                case (int)MouseCode.Right: flag = 0x0010; break;
                case (int)MouseCode.Middle: flag = 0x0040; break;
                case (int)MouseCode.X1: flag = 0x0100; data = 1; break;
                case (int)MouseCode.X2: flag = 0x0100; data = 2; break;
                default: flag = 0x0004; break;
            }
            lock (sendGate) SendMouse(flag, data);
        }

        public void MouseWheel(int delta) { lock (sendGate) SendMouse(0x0800, unchecked((uint)delta)); }
        public void MouseMove(int dx, int dy) { lock (sendGate) SendMouse(0x0001, ((uint)(ushort)(short)dy << 16) | (ushort)(short)dx); }
    }
}
