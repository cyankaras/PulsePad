using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PulsePad
{
    public enum Source
    {
        None = -1,
        A = 0, B, X, Y,
        LeftShoulder, RightShoulder, LeftTrigger, RightTrigger,
        Back, Start, LeftThumb, RightThumb,
        DPadUp, DPadDown, DPadLeft, DPadRight,
        LeftStickUp, LeftStickDown, LeftStickLeft, LeftStickRight,
        RightStickUp, RightStickDown, RightStickLeft, RightStickRight
    }

    public enum OutputType
    {
        None = 0, Key = 1, MouseButton = 2, WheelUp = 3, WheelDown = 4, Macro = 5
    }

    public enum ActivationMode
    {
        /// <summary>Output down while the controller input is held; released on button up.</summary>
        Hold = 0, Toggle = 1, Turbo = 2
    }

    public enum MouseCode
    {
        Left = 0, Right = 1, Middle = 2, X1 = 3, X2 = 4
    }

    public static class Limits
    {
        public const int SourceCount = 24;
        public const int MaxProfiles = 64;
        public const int MaxMacros = 64;
        public const int MaxSteps = 128;
        public const int MaxNameLength = 48;
        public const int ModCtrl = 1;
        public const int ModAlt = 2;
        public const int ModShift = 4;
        public const int ModWin = 8;
    }

    public sealed class PadSnapshot
    {
        public bool Connected { get; set; }
        public uint Packet { get; set; }
        public ushort Buttons { get; set; }
        public byte LeftTrigger { get; set; }
        public byte RightTrigger { get; set; }
        public short LeftX { get; set; }
        public short LeftY { get; set; }
        public short RightX { get; set; }
        public short RightY { get; set; }
    }

    public interface IOutputSink
    {
        void KeyDown(int virtualKey);
        void KeyUp(int virtualKey);
        void MouseButtonDown(int button);
        void MouseButtonUp(int button);
        void MouseWheel(int delta);
        void MouseMove(int dx, int dy);
    }

    public sealed class Binding
    {
        public Source Source { get; set; }
        public OutputType Output { get; set; }
        public int Code { get; set; }
        public int Modifiers { get; set; }
        public ActivationMode Mode { get; set; }
        public int TurboHz { get; set; }
        public string MacroId { get; set; }

        public Binding()
        {
            Output = OutputType.None;
            Mode = ActivationMode.Hold;
            TurboHz = 10;
            MacroId = "";
        }

        public Binding Clone()
        {
            return new Binding
            {
                Source = Source, Output = Output, Code = Code, Modifiers = Modifiers,
                Mode = Mode, TurboHz = TurboHz, MacroId = MacroId ?? ""
            };
        }
    }

    public sealed class StickMouse
    {
        public bool Enabled { get; set; }
        public int Sensitivity { get; set; }
        public int DeadzonePercent { get; set; }
        public int CurvePercent { get; set; }
        public bool InvertY { get; set; }

        public StickMouse()
        {
            Enabled = false;
            Sensitivity = 700;
            DeadzonePercent = 15;
            CurvePercent = 150;
            InvertY = false;
        }
    }

    public sealed class MacroStep
    {
        public OutputType Output { get; set; }
        public int Code { get; set; }
        public int Modifiers { get; set; }
        public int HoldMs { get; set; }
        public int DelayMs { get; set; }

        public MacroStep()
        {
            Output = OutputType.Key;
            Code = 0x20;
            Modifiers = 0;
            HoldMs = 50;
            DelayMs = 60;
        }
    }

    public sealed class Macro
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<MacroStep> Steps { get; set; }
        public int Repeat { get; set; }
        public bool LoopWhileHeld { get; set; }
        /// <summary>Press once to start looping the steps; press the same input again to stop.</summary>
        public bool LoopToggle { get; set; }

        public Macro()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "新宏";
            Steps = new List<MacroStep>();
            Repeat = 1;
            LoopWhileHeld = false;
            LoopToggle = false;
        }

        public Macro Clone()
        {
            Macro m = new Macro { Id = Guid.NewGuid().ToString("N"), Name = Name, Repeat = Repeat, LoopWhileHeld = LoopWhileHeld, LoopToggle = LoopToggle };
            if (Steps != null)
            {
                foreach (MacroStep s in Steps)
                {
                    if (s != null) m.Steps.Add(new MacroStep { Output = s.Output, Code = s.Code, Modifiers = s.Modifiers, HoldMs = s.HoldMs, DelayMs = s.DelayMs });
                }
            }
            return m;
        }
    }

    public sealed class Profile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<Binding> Mappings { get; set; }
        public List<Source> ShiftActivators { get; set; }
        public List<Macro> Macros { get; set; }
        public StickMouse LeftStick { get; set; }
        public StickMouse RightStick { get; set; }
        public int TriggerPercent { get; set; }
        public int DirectionPercent { get; set; }

        public Profile()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "新配置";
            Mappings = new List<Binding>();
            ShiftActivators = new List<Source>();
            Macros = new List<Macro>();
            LeftStick = new StickMouse();
            RightStick = new StickMouse { Enabled = true };
            TriggerPercent = 40;
            DirectionPercent = 55;
        }

        public Binding FindMapping(Source source)
        {
            if (Mappings != null)
            {
                foreach (Binding b in Mappings)
                {
                    if (b != null && b.Source == source) return b;
                }
            }
            return null;
        }

        public Binding GetOrCreateMapping(Source source)
        {
            Binding b = FindMapping(source);
            if (b == null)
            {
                b = new Binding { Source = source };
                Mappings.Add(b);
            }
            return b;
        }

        public Macro FindMacro(string id)
        {
            if (string.IsNullOrEmpty(id) || Macros == null) return null;
            foreach (Macro m in Macros)
            {
                if (m != null && m.Id == id) return m;
            }
            return null;
        }

        public bool IsShiftActivator(Source source)
        {
            return ShiftActivators != null && ShiftActivators.Contains(source);
        }
    }

    public sealed class AppSettings
    {
        public string ActiveProfileId { get; set; }
        public bool EnableOnStart { get; set; }
        public int ControllerSlot { get; set; }

        public AppSettings()
        {
            ActiveProfileId = "";
            EnableOnStart = false;
            ControllerSlot = -1;
        }
    }

    public sealed class AppStore
    {
        public int Version { get; set; }
        public List<Profile> Profiles { get; set; }
        public AppSettings Settings { get; set; }

        public AppStore()
        {
            Version = 1;
            Profiles = new List<Profile>();
            Settings = new AppSettings();
        }
    }

    public static class SourceCatalog
    {
        public static readonly Source[] Ordered = new Source[]
        {
            Source.A, Source.B, Source.X, Source.Y,
            Source.LeftShoulder, Source.RightShoulder, Source.LeftTrigger, Source.RightTrigger,
            Source.Back, Source.Start, Source.LeftThumb, Source.RightThumb,
            Source.DPadUp, Source.DPadDown, Source.DPadLeft, Source.DPadRight,
            Source.LeftStickUp, Source.LeftStickDown, Source.LeftStickLeft, Source.LeftStickRight,
            Source.RightStickUp, Source.RightStickDown, Source.RightStickLeft, Source.RightStickRight
        };

        private static readonly string[] Names = new string[]
        {
            "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "Back", "Start", "L3", "R3",
            "十字键 ↑", "十字键 ↓", "十字键 ←", "十字键 →",
            "左摇杆 ↑", "左摇杆 ↓", "左摇杆 ←", "左摇杆 →",
            "右摇杆 ↑", "右摇杆 ↓", "右摇杆 ←", "右摇杆 →"
        };

        private static readonly string[] Groups = new string[]
        {
            "ABXY", "ABXY", "ABXY", "ABXY", "肩键与扳机", "肩键与扳机", "肩键与扳机", "肩键与扳机",
            "菜单与摇杆按压", "菜单与摇杆按压", "菜单与摇杆按压", "菜单与摇杆按压",
            "方向键", "方向键", "方向键", "方向键", "左摇杆方向", "左摇杆方向", "左摇杆方向", "左摇杆方向",
            "右摇杆方向", "右摇杆方向", "右摇杆方向", "右摇杆方向"
        };

        public static string Name(Source s)
        {
            int i = (int)s;
            return i >= 0 && i < Names.Length ? Names[i] : "未知输入";
        }

        public static string ShortName(Source s)
        {
            switch (s)
            {
                case Source.DPadUp: return "D-Pad ↑";
                case Source.DPadDown: return "D-Pad ↓";
                case Source.DPadLeft: return "D-Pad ←";
                case Source.DPadRight: return "D-Pad →";
                case Source.LeftStickUp: return "L 摇杆 ↑";
                case Source.LeftStickDown: return "L 摇杆 ↓";
                case Source.LeftStickLeft: return "L 摇杆 ←";
                case Source.LeftStickRight: return "L 摇杆 →";
                case Source.RightStickUp: return "R 摇杆 ↑";
                case Source.RightStickDown: return "R 摇杆 ↓";
                case Source.RightStickLeft: return "R 摇杆 ←";
                case Source.RightStickRight: return "R 摇杆 →";
                default: return Name(s);
            }
        }

        public static string Group(Source s)
        {
            int i = (int)s;
            return i >= 0 && i < Groups.Length ? Groups[i] : "";
        }

        public static int OrderedIndex(Source s)
        {
            for (int i = 0; i < Ordered.Length; i++) if (Ordered[i] == s) return i;
            return 0;
        }

        public static string ShiftDescription(Source s)
        {
            switch (s)
            {
                case Source.LeftTrigger:
                case Source.RightTrigger:
                case Source.LeftStickUp:
                case Source.LeftStickDown:
                case Source.LeftStickLeft:
                case Source.LeftStickRight:
                case Source.RightStickUp:
                case Source.RightStickDown:
                case Source.RightStickLeft:
                case Source.RightStickRight:
                    return "模拟输入（扳机 / 摇杆方向）";
                default:
                    return "按键";
            }
        }

        public static string Label(Source s)
        {
            return s == Source.LeftThumb ? "L3" : s == Source.RightThumb ? "R3" : ShortName(s);
        }
    }

    public static class KeyNames
    {
        public const int VkBack = 0x08, VkTab = 0x09, VkEnter = 0x0D, VkShift = 0x10, VkControl = 0x11, VkAlt = 0x12;
        public const int VkEscape = 0x1B, VkSpace = 0x20, VkLeft = 0x25, VkUp = 0x26, VkRight = 0x27, VkDown = 0x28;
        public const int VkLShift = 0xA0, VkRShift = 0xA1, VkLControl = 0xA2, VkRControl = 0xA3, VkLAlt = 0xA4, VkRAlt = 0xA5;
        public const int VkLWin = 0x5B, VkRWin = 0x5C;

        public static string Format(int vk, int modifiers)
        {
            List<string> parts = new List<string>();
            if ((modifiers & Limits.ModCtrl) != 0) parts.Add("Ctrl");
            if ((modifiers & Limits.ModAlt) != 0) parts.Add("Alt");
            if ((modifiers & Limits.ModShift) != 0) parts.Add("Shift");
            if ((modifiers & Limits.ModWin) != 0) parts.Add("Win");
            parts.Add(Name(vk));
            return string.Join(" + ", parts.ToArray());
        }

        public static string MouseName(int code)
        {
            switch (code)
            {
                case (int)MouseCode.Left: return "鼠标左键";
                case (int)MouseCode.Right: return "鼠标右键";
                case (int)MouseCode.Middle: return "鼠标中键";
                case (int)MouseCode.X1: return "鼠标侧键 1";
                case (int)MouseCode.X2: return "鼠标侧键 2";
                default: return "鼠标按键";
            }
        }

        public static string Name(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x14: return "CapsLock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "←";
                case 0x26: return "↑";
                case 0x27: return "→";
                case 0x28: return "↓";
                case 0x2C: return "PrintScreen";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x5B: return "左 Win";
                case 0x5C: return "右 Win";
                case 0x5D: return "菜单键";
                case 0x6A: return "Num *";
                case 0x6B: return "Num +";
                case 0x6D: return "Num -";
                case 0x6E: return "Num .";
                case 0x6F: return "Num /";
                case 0x90: return "NumLock";
                case 0x91: return "ScrollLock";
                case 0xA0: return "左 Shift";
                case 0xA1: return "右 Shift";
                case 0xA2: return "左 Ctrl";
                case 0xA3: return "右 Ctrl";
                case 0xA4: return "左 Alt";
                case 0xA5: return "右 Alt";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
                case 0xE2: return "OEM 102";
                default: return "VK 0x" + vk.ToString("X2");
            }
        }

        public static int ModifierBit(int vk)
        {
            switch (vk)
            {
                case 0x11: case 0xA2: case 0xA3: return Limits.ModCtrl;
                case 0x12: case 0xA4: case 0xA5: return Limits.ModAlt;
                case 0x10: case 0xA0: case 0xA1: return Limits.ModShift;
                case 0x5B: case 0x5C: return Limits.ModWin;
                default: return 0;
            }
        }

        public static bool IsExtended(int vk)
        {
            switch (vk)
            {
                case 0x21: case 0x22: case 0x23: case 0x24: case 0x25: case 0x26: case 0x27: case 0x28:
                case 0x2D: case 0x2E: case 0x90: case 0x2C:
                case 0xA3: case 0xA5: case 0x5B: case 0x5C: case 0x5D: case 0x6F:
                    return true;
                default: return false;
            }
        }
    }

    /// <summary>
    /// Pure, allocation-light mapping state machine. One instance is driven by a polling thread.
    /// All time-dependent behaviour uses the caller-supplied monotonic millisecond clock.
    /// </summary>
    public sealed class MappingEngine
    {
        private sealed class MacroRuntime
        {
            public Macro Macro;
            public int Step;
            public int RepeatsDone;
            public bool Holding;
            public long NextChangeMs;
        }

        private readonly IOutputSink sink;
        private readonly bool[] prevActive = new bool[Limits.SourceCount];
        // toggled[i] is the latched rapid-fire state of a Toggle binding on input i.
        private readonly bool[] toggled = new bool[Limits.SourceCount];
        private readonly bool[] pulseDown = new bool[Limits.SourceCount];
        private readonly long[] pulseNext = new long[Limits.SourceCount];
        private readonly int[] pulsePeriod = new int[Limits.SourceCount];
        private readonly int[] pulseOn = new int[Limits.SourceCount];
        private readonly MacroRuntime[] macroRuns = new MacroRuntime[Limits.SourceCount];
        private readonly int[] keyRefs = new int[256];
        private readonly int[] mouseRefs = new int[5];
        private Profile profile;
        private bool enabled;
        private bool connected;
        private int layer;
        private long lastTimeMs = -1;
        private double accumX;
        private double accumY;

        public MappingEngine(IOutputSink sink, Profile profile)
        {
            if (sink == null) throw new ArgumentNullException("sink");
            this.sink = sink;
            this.profile = profile;
        }

        public Profile Profile { get { return profile; } }
        public bool Enabled { get { return enabled; } }
        public int Layer { get { return layer; } }
        public uint ActiveMask { get; private set; }
        public int PendingKeyCount
        {
            get
            {
                int n = 0;
                for (int i = 1; i < 256; i++) if (keyRefs[i] > 0) n++;
                for (int i = 0; i < 5; i++) if (mouseRefs[i] > 0) n++;
                return n;
            }
        }

        public void SetProfile(Profile value)
        {
            ReleaseAll();
            profile = value;
            lastTimeMs = -1;
        }

        public void SetEnabled(bool value)
        {
            if (enabled == value) return;
            ReleaseAll();
            enabled = value;
            lastTimeMs = -1;
        }

        /// <summary>Releases every simulated key/button and clears toggles, pulses and running macros.</summary>
        public void ReleaseAll()
        {
            ReleaseAllOutputs();
            for (int i = 0; i < Limits.SourceCount; i++)
            {
                prevActive[i] = false;
                toggled[i] = false;
                pulseDown[i] = false;
                pulseNext[i] = 0;
                macroRuns[i] = null;
            }
            layer = 0;
            accumX = 0;
            accumY = 0;
            lastTimeMs = -1;
        }

        private void ReleaseAllOutputs()
        {
            // Main keys are usually below the extended modifier range, so release them first.
            for (int vk = 1; vk < 256; vk++)
            {
                if (keyRefs[vk] > 0)
                {
                    keyRefs[vk] = 0;
                    sink.KeyUp(vk);
                }
            }
            for (int b = 0; b < 5; b++)
            {
                if (mouseRefs[b] > 0)
                {
                    mouseRefs[b] = 0;
                    sink.MouseButtonUp(b);
                }
            }
        }

        private void KeyDownRef(int vk)
        {
            if (vk <= 0 || vk > 255) return;
            if (keyRefs[vk]++ == 0) sink.KeyDown(vk);
        }

        private void KeyUpRef(int vk)
        {
            if (vk <= 0 || vk > 255) return;
            if (keyRefs[vk] <= 0) return;
            if (--keyRefs[vk] == 0) sink.KeyUp(vk);
        }

        private void MouseDownRef(int b)
        {
            if (b < 0 || b > 4) return;
            if (mouseRefs[b]++ == 0) sink.MouseButtonDown(b);
        }

        private void MouseUpRef(int b)
        {
            if (b < 0 || b > 4) return;
            if (mouseRefs[b] <= 0) return;
            if (--mouseRefs[b] == 0) sink.MouseButtonUp(b);
        }

        private void AcquireChord(int key, int mods)
        {
            if (key <= 0 || key > 255) return;
            if ((mods & Limits.ModCtrl) != 0) KeyDownRef(KeyNames.VkLControl);
            if ((mods & Limits.ModAlt) != 0) KeyDownRef(KeyNames.VkLAlt);
            if ((mods & Limits.ModShift) != 0) KeyDownRef(KeyNames.VkLShift);
            if ((mods & Limits.ModWin) != 0) KeyDownRef(KeyNames.VkLWin);
            KeyDownRef(key);
        }

        private void ReleaseChord(int key, int mods)
        {
            if (key <= 0 || key > 255) return;
            KeyUpRef(key);
            if ((mods & Limits.ModWin) != 0) KeyUpRef(KeyNames.VkLWin);
            if ((mods & Limits.ModShift) != 0) KeyUpRef(KeyNames.VkLShift);
            if ((mods & Limits.ModAlt) != 0) KeyUpRef(KeyNames.VkLAlt);
            if ((mods & Limits.ModCtrl) != 0) KeyUpRef(KeyNames.VkLControl);
        }

        private void AcquireBinding(Binding b)
        {
            if (b.Output == OutputType.Key) AcquireChord(b.Code, b.Modifiers);
            else if (b.Output == OutputType.MouseButton) MouseDownRef(b.Code);
        }

        private void ReleaseBinding(Binding b)
        {
            if (b.Output == OutputType.Key) ReleaseChord(b.Code, b.Modifiers);
            else if (b.Output == OutputType.MouseButton) MouseUpRef(b.Code);
        }

        private void AcquireStep(MacroStep s)
        {
            if (s.Output == OutputType.Key) AcquireChord(s.Code, s.Modifiers);
            else if (s.Output == OutputType.MouseButton) MouseDownRef(s.Code);
        }

        private void ReleaseStep(MacroStep s)
        {
            if (s.Output == OutputType.Key) ReleaseChord(s.Code, s.Modifiers);
            else if (s.Output == OutputType.MouseButton) MouseUpRef(s.Code);
        }

        private bool Eval(Source s, PadSnapshot p, bool wasActive)
        {
            int onTrig = (profile.TriggerPercent * 255 + 50) / 100;
            int offTrig = ((profile.TriggerPercent - 4) * 255) / 100;
            int onDir = (profile.DirectionPercent * 32767 + 50) / 100;
            int offDir = ((profile.DirectionPercent - 8) * 32767) / 100;
            if (offTrig < 0) offTrig = 0;
            if (offDir < 0) offDir = 0;
            int raw;
            switch (s)
            {
                case Source.A: return (p.Buttons & 0x1000) != 0;
                case Source.B: return (p.Buttons & 0x2000) != 0;
                case Source.X: return (p.Buttons & 0x4000) != 0;
                case Source.Y: return (p.Buttons & 0x8000) != 0;
                case Source.LeftShoulder: return (p.Buttons & 0x0100) != 0;
                case Source.RightShoulder: return (p.Buttons & 0x0200) != 0;
                case Source.Back: return (p.Buttons & 0x0020) != 0;
                case Source.Start: return (p.Buttons & 0x0010) != 0;
                case Source.LeftThumb: return (p.Buttons & 0x0040) != 0;
                case Source.RightThumb: return (p.Buttons & 0x0080) != 0;
                case Source.DPadUp: return (p.Buttons & 0x0001) != 0;
                case Source.DPadDown: return (p.Buttons & 0x0002) != 0;
                case Source.DPadLeft: return (p.Buttons & 0x0004) != 0;
                case Source.DPadRight: return (p.Buttons & 0x0008) != 0;
                case Source.LeftTrigger: raw = p.LeftTrigger; return wasActive ? raw > offTrig : raw >= onTrig;
                case Source.RightTrigger: raw = p.RightTrigger; return wasActive ? raw > offTrig : raw >= onTrig;
                case Source.LeftStickUp: raw = p.LeftY; return wasActive ? raw > offDir : raw >= onDir;
                case Source.LeftStickDown: raw = -p.LeftY; return wasActive ? raw > offDir : raw >= onDir;
                case Source.LeftStickLeft: raw = -p.LeftX; return wasActive ? raw > offDir : raw >= onDir;
                case Source.LeftStickRight: raw = p.LeftX; return wasActive ? raw > offDir : raw >= onDir;
                case Source.RightStickUp: raw = p.RightY; return wasActive ? raw > offDir : raw >= onDir;
                case Source.RightStickDown: raw = -p.RightY; return wasActive ? raw > offDir : raw >= onDir;
                case Source.RightStickLeft: raw = -p.RightX; return wasActive ? raw > offDir : raw >= onDir;
                case Source.RightStickRight: raw = p.RightX; return wasActive ? raw > offDir : raw >= onDir;
                default: return false;
            }
        }

        private Binding CurrentBinding(int i)
        {
            if (profile == null || profile.Mappings == null) return null;
            Binding found = null;
            foreach (Binding b in profile.Mappings)
            {
                if (b == null || (int)b.Source != i) continue;
                if (layer == 0) return b;
                found = b; // Shift layer is stored as a second entry for the same source.
            }
            return found;
        }

        private void OnPress(int i, Binding b, long now)
        {
            if (b == null || b.Output == OutputType.None) return;
            if (b.Output == OutputType.WheelUp) { sink.MouseWheel(120); return; }
            if (b.Output == OutputType.WheelDown) { sink.MouseWheel(-120); return; }
            if (b.Output == OutputType.Macro)
            {
                Macro m = profile.FindMacro(b.MacroId);
                if (m == null || m.Steps == null || m.Steps.Count == 0) return;
                MacroRuntime existing = macroRuns[i];
                if (existing != null)
                {
                    // Loop-toggle macros use a second press of the same input as the stop command.
                    if (m.LoopToggle) StopMacro(i, existing);
                    return;
                }
                MacroRuntime run = new MacroRuntime { Macro = m, Step = 0, RepeatsDone = 0, Holding = true, NextChangeMs = now + m.Steps[0].HoldMs };
                macroRuns[i] = run;
                AcquireStep(m.Steps[0]);
                return;
            }
            if (b.Mode == ActivationMode.Toggle)
            {
                // Toggle is latched rapid fire: first press starts pulsing, second press stops.
                if (toggled[i])
                {
                    StopPulse(i, b);
                }
                else
                {
                    toggled[i] = true;
                    StartPulse(i, b, now);
                }
                return;
            }
            if (b.Mode == ActivationMode.Turbo)
            {
                StartPulse(i, b, now);
                return;
            }
            AcquireBinding(b);
        }

        private void StartPulse(int i, Binding b, long now)
        {
            if (b.Output != OutputType.Key && b.Output != OutputType.MouseButton) return;
            int hz = Math.Max(1, Math.Min(50, b.TurboHz));
            pulsePeriod[i] = Math.Max(20, 1000 / hz);
            pulseOn[i] = Math.Min(40, Math.Max(12, pulsePeriod[i] / 2));
            AcquireBinding(b);
            pulseDown[i] = true;
            pulseNext[i] = now + pulseOn[i];
        }

        private void StopPulse(int i, Binding b)
        {
            if (pulseDown[i] && b != null)
            {
                ReleaseBinding(b);
                pulseDown[i] = false;
            }
            pulseNext[i] = 0;
            toggled[i] = false;
        }

        private void OnRelease(int i, Binding b, long now)
        {
            if (b == null) return;
            if (b.Output == OutputType.Macro)
            {
                MacroRuntime run = macroRuns[i];
                // Loop-toggle runs deliberately survive the release; a second press stops them.
                if (run != null && run.Macro.LoopWhileHeld) StopMacro(i, run);
                return;
            }
            if (b.Output == OutputType.WheelUp || b.Output == OutputType.WheelDown || b.Output == OutputType.None) return;
            if (b.Mode == ActivationMode.Toggle) return; // Latched: release never stops the pulse train.
            if (b.Mode == ActivationMode.Turbo)
            {
                StopPulse(i, b);
                return;
            }
            ReleaseBinding(b);
        }

        private void StopMacro(int i, MacroRuntime run)
        {
            if (run == null) return;
            if (run.Holding && run.Step >= 0 && run.Step < run.Macro.Steps.Count) ReleaseStep(run.Macro.Steps[run.Step]);
            run.Holding = false;
            macroRuns[i] = null;
        }

        private void UpdateMacro(int i, long now)
        {
            MacroRuntime run = macroRuns[i];
            int guard = 0;
            while (run != null && now >= run.NextChangeMs && guard++ < 4096)
            {
                Macro m = run.Macro;
                MacroStep current = m.Steps[run.Step];
                if (run.Holding)
                {
                    ReleaseStep(current);
                    run.Holding = false;
                    run.NextChangeMs += Math.Max(0, current.DelayMs);
                    continue;
                }
                run.Step++;
                if (run.Step >= m.Steps.Count)
                {
                    run.RepeatsDone++;
                    run.Step = 0;
                    if (!m.LoopWhileHeld && !m.LoopToggle && run.RepeatsDone >= m.Repeat)
                    {
                        StopMacro(i, run);
                        return;
                    }
                }
                MacroStep next = m.Steps[run.Step];
                AcquireStep(next);
                run.Holding = true;
                run.NextChangeMs += Math.Max(1, next.HoldMs);
            }
        }

        private void UpdatePulse(int i, Binding b, long now)
        {
            if (b == null) return;
            if (b.Output != OutputType.Key && b.Output != OutputType.MouseButton) return;
            int guard = 0;
            while (now >= pulseNext[i] && guard++ < 1024)
            {
                if (pulseDown[i])
                {
                    ReleaseBinding(b);
                    pulseDown[i] = false;
                    pulseNext[i] += pulsePeriod[i] - pulseOn[i];
                }
                if (!pulseDown[i] && now >= pulseNext[i])
                {
                    AcquireBinding(b);
                    pulseDown[i] = true;
                    pulseNext[i] += pulseOn[i];
                }
            }
        }

        private void AccumulateStick(short rawX, short rawY, StickMouse cfg, double dt, ref double ax, ref double ay)
        {
            if (cfg == null || !cfg.Enabled || dt <= 0) return;
            double x = rawX / 32767.0;
            double y = rawY / 32767.0;
            double mag = Math.Sqrt(x * x + y * y);
            double dz = Math.Max(0.0, Math.Min(0.95, cfg.DeadzonePercent / 100.0));
            if (mag <= dz) return;
            double scaled = Math.Min(1.0, (mag - dz) / (1.0 - dz));
            double exp = Math.Max(0.2, Math.Min(5.0, cfg.CurvePercent / 100.0));
            double strength = Math.Pow(scaled, exp);
            double speed = Math.Max(0, Math.Min(8000, cfg.Sensitivity)) * strength;
            double dx = x / mag * speed;
            double dy = y / mag * speed;
            if (!cfg.InvertY) dy = -dy; // XInput Y is up-positive, desktop Y is down-positive.
            ax += dx * dt;
            ay += dy * dt;
        }

        private static int TakeWhole(ref double value)
        {
            int whole = (int)Math.Truncate(value);
            value -= whole;
            return whole;
        }

        public void Step(PadSnapshot state, long nowMs)
        {
            if (state == null) state = new PadSnapshot();
            if (profile == null) return;
            if (!state.Connected)
            {
                if (connected) ReleaseAll();
                connected = false;
                ActiveMask = 0;
                lastTimeMs = -1;
                return;
            }
            if (!connected)
            {
                connected = true;
                lastTimeMs = -1;
            }
            uint mask = 0;
            for (int i = 0; i < Limits.SourceCount; i++)
            {
                bool on = Eval((Source)i, state, prevActive[i]);
                if (on) mask |= (1u << i);
            }
            ActiveMask = mask;
            if (!enabled)
            {
                for (int i = 0; i < Limits.SourceCount; i++) prevActive[i] = (mask & (1u << i)) != 0;
                lastTimeMs = nowMs;
                return;
            }

            bool wantShift = false;
            if (profile.ShiftActivators != null)
            {
                foreach (Source act in profile.ShiftActivators)
                {
                    if ((int)act >= 0 && (int)act < Limits.SourceCount && (mask & (1u << (int)act)) != 0) { wantShift = true; break; }
                }
            }
            int wantLayer = wantShift ? 1 : 0;
            if (wantLayer != layer)
            {
                // Changing layers releases everything from the old layer, then re-evaluates held inputs.
                ReleaseAllOutputs();
                for (int i = 0; i < Limits.SourceCount; i++)
                {
                    prevActive[i] = false;
                    toggled[i] = false;
                    pulseDown[i] = false;
                    pulseNext[i] = 0;
                    macroRuns[i] = null;
                }
                layer = wantLayer;
                accumX = 0;
                accumY = 0;
            }

            for (int i = 0; i < Limits.SourceCount; i++)
            {
                bool active = (mask & (1u << i)) != 0;
                bool was = prevActive[i];
                if (active == was) continue;
                prevActive[i] = active;
                if (profile.IsShiftActivator((Source)i)) continue;
                Binding b = CurrentBinding(i);
                if (active) OnPress(i, b, nowMs);
                else OnRelease(i, b, nowMs);
            }
            for (int i = 0; i < Limits.SourceCount; i++)
            {
                if (macroRuns[i] != null) UpdateMacro(i, nowMs);
                Binding pulseBinding = CurrentBinding(i);
                if (pulseBinding == null) continue;
                bool heldTurbo = pulseBinding.Mode == ActivationMode.Turbo && (mask & (1u << i)) != 0;
                bool latchedToggle = pulseBinding.Mode == ActivationMode.Toggle && toggled[i];
                if (heldTurbo || latchedToggle) UpdatePulse(i, pulseBinding, nowMs);
            }

            if (lastTimeMs >= 0)
            {
                double dt = Math.Min(100, Math.Max(0, nowMs - lastTimeMs)) / 1000.0;
                if (dt > 0)
                {
                    AccumulateStick(state.LeftX, state.LeftY, profile.LeftStick, dt, ref accumX, ref accumY);
                    AccumulateStick(state.RightX, state.RightY, profile.RightStick, dt, ref accumX, ref accumY);
                    int dx = TakeWhole(ref accumX);
                    int dy = TakeWhole(ref accumY);
                    if (dx != 0 || dy != 0) sink.MouseMove(dx, dy);
                }
            }
            lastTimeMs = nowMs;
        }
    }

    public static class ProfileValidator
    {
        public static void Normalize(AppStore store)
        {
            if (store == null) throw new ArgumentNullException("store");
            if (store.Profiles == null) store.Profiles = new List<Profile>();
            if (store.Settings == null) store.Settings = new AppSettings();
            List<Profile> clean = new List<Profile>();
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Profile p in store.Profiles)
            {
                if (p == null) continue;
                NormalizeProfile(p);
                if (string.IsNullOrEmpty(p.Id) || !ids.Add(p.Id)) { p.Id = Guid.NewGuid().ToString("N"); ids.Add(p.Id); }
                clean.Add(p);
                if (clean.Count >= Limits.MaxProfiles) break;
            }
            store.Profiles = clean;
            if (store.Profiles.Count == 0) store.Profiles.AddRange(BuiltinProfiles.Create());
            if (string.IsNullOrEmpty(store.Settings.ActiveProfileId) || store.Profiles.Find(delegate(Profile x) { return x.Id == store.Settings.ActiveProfileId; }) == null)
            {
                store.Settings.ActiveProfileId = store.Profiles[0].Id;
            }
            if (store.Settings.ControllerSlot < -1 || store.Settings.ControllerSlot > 3) store.Settings.ControllerSlot = -1;
        }

        public static void NormalizeProfile(Profile p)
        {
            if (p == null) throw new ArgumentNullException("p");
            if (string.IsNullOrEmpty(p.Id)) p.Id = Guid.NewGuid().ToString("N");
            p.Name = CleanName(p.Name, "未命名配置", Limits.MaxNameLength);
            if (p.LeftStick == null) p.LeftStick = new StickMouse();
            if (p.RightStick == null) p.RightStick = new StickMouse();
            NormalizeStick(p.LeftStick);
            NormalizeStick(p.RightStick);
            p.TriggerPercent = Clamp(p.TriggerPercent, 5, 95, 40);
            p.DirectionPercent = Clamp(p.DirectionPercent, 15, 95, 55);
            if (p.ShiftActivators == null) p.ShiftActivators = new List<Source>();
            List<Source> acts = new List<Source>();
            foreach (Source s in p.ShiftActivators)
            {
                if ((int)s >= 0 && (int)s < Limits.SourceCount && !acts.Contains(s)) acts.Add(s);
            }
            p.ShiftActivators = acts;
            if (p.Macros == null) p.Macros = new List<Macro>();
            List<Macro> macros = new List<Macro>();
            HashSet<string> macroIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Macro m in p.Macros)
            {
                if (m == null) continue;
                if (string.IsNullOrEmpty(m.Id) || !macroIds.Add(m.Id)) { m.Id = Guid.NewGuid().ToString("N"); macroIds.Add(m.Id); }
                m.Name = CleanName(m.Name, "未命名宏", Limits.MaxNameLength);
                m.Repeat = Clamp(m.Repeat, 1, 50, 1);
                // Loop modes are mutually exclusive; Toggle wins for hand-edited/legacy ambiguous data.
                if (m.LoopToggle) m.LoopWhileHeld = false;
                if (m.Steps == null) m.Steps = new List<MacroStep>();
                List<MacroStep> steps = new List<MacroStep>();
                foreach (MacroStep s in m.Steps)
                {
                    if (s == null) continue;
                    if (s.Output != OutputType.Key && s.Output != OutputType.MouseButton) s.Output = OutputType.Key;
                    if (s.Output == OutputType.Key)
                    {
                        if (s.Code < 1 || s.Code > 254) s.Code = KeyNames.VkSpace;
                        s.Modifiers &= 15;
                    }
                    else
                    {
                        s.Code = Clamp(s.Code, 0, 4, 0);
                        s.Modifiers = 0;
                    }
                    s.HoldMs = Clamp(s.HoldMs, 5, 60000, 50);
                    s.DelayMs = Clamp(s.DelayMs, 0, 60000, 60);
                    steps.Add(s);
                    if (steps.Count >= Limits.MaxSteps) break;
                }
                m.Steps = steps;
                macros.Add(m);
                if (macros.Count >= Limits.MaxMacros) break;
            }
            p.Macros = macros;
            if (p.Mappings == null) p.Mappings = new List<Binding>();
            List<Binding> mappings = new List<Binding>();
            bool[] seenBase = new bool[Limits.SourceCount];
            bool[] seenShift = new bool[Limits.SourceCount];
            foreach (Binding b in p.Mappings)
            {
                if (b == null) continue;
                int idx = (int)b.Source;
                if (idx < 0 || idx >= Limits.SourceCount) continue;
                // Layer is inferred from duplicate source entries: first = base, second = Shift.
                bool[] seen = seenBase[idx] ? seenShift : seenBase;
                if (seen[idx]) continue;
                seen[idx] = true;
                if (!Enum.IsDefined(typeof(OutputType), b.Output)) b.Output = OutputType.None;
                if (!Enum.IsDefined(typeof(ActivationMode), b.Mode)) b.Mode = ActivationMode.Hold;
                b.Modifiers &= 15;
                b.TurboHz = Clamp(b.TurboHz, 1, 50, 10);
                b.MacroId = b.MacroId ?? "";
                if (b.Output == OutputType.Key)
                {
                    if (b.Code < 1 || b.Code > 254) b.Output = OutputType.None;
                }
                else if (b.Output == OutputType.MouseButton)
                {
                    b.Modifiers = 0;
                    if (b.Code < 0 || b.Code > 4) b.Output = OutputType.None;
                }
                else if (b.Output == OutputType.WheelUp || b.Output == OutputType.WheelDown)
                {
                    b.Code = 0;
                    b.Modifiers = 0;
                }
                else if (b.Output == OutputType.Macro)
                {
                    b.Code = 0;
                    b.Modifiers = 0;
                    if (p.FindMacro(b.MacroId) == null) b.Output = OutputType.None;
                }
                if (b.Output == OutputType.None) { b.Code = 0; b.Modifiers = 0; b.MacroId = ""; }
                mappings.Add(b);
            }
            p.Mappings = mappings;
        }

        private static void NormalizeStick(StickMouse s)
        {
            s.Sensitivity = Clamp(s.Sensitivity, 100, 4000, 700);
            s.DeadzonePercent = Clamp(s.DeadzonePercent, 5, 50, 15);
            s.CurvePercent = Clamp(s.CurvePercent, 100, 300, 150);
        }

        public static int Clamp(int value, int min, int max, int fallback)
        {
            if (value < min || value > max) return fallback;
            return value;
        }

        public static string CleanName(string value, string fallback, int maxLength)
        {
            string s = (value ?? "").Trim();
            if (s.Length == 0) s = fallback;
            if (s.Length > maxLength) s = s.Substring(0, maxLength);
            return s;
        }
    }

    public static class BuiltinProfiles
    {
        private static Binding M(Source s, OutputType output, int code, ActivationMode mode, int mods)
        {
            return new Binding { Source = s, Output = output, Code = code, Mode = mode, Modifiers = mods };
        }

        private static Binding Key(Source s, int vk) { return M(s, OutputType.Key, vk, ActivationMode.Hold, 0); }
        private static Binding Key(Source s, int vk, int mods) { return M(s, OutputType.Key, vk, ActivationMode.Hold, mods); }
        private static Binding Mouse(Source s, MouseCode b) { return M(s, OutputType.MouseButton, (int)b, ActivationMode.Hold, 0); }

        public static List<Profile> Create()
        {
            List<Profile> list = new List<Profile>();

            Profile desktop = new Profile { Name = "桌面导航", RightStick = new StickMouse { Enabled = true, Sensitivity = 650, DeadzonePercent = 15, CurvePercent = 150 } };
            desktop.Mappings.Add(Key(Source.DPadUp, KeyNames.VkUp));
            desktop.Mappings.Add(Key(Source.DPadDown, KeyNames.VkDown));
            desktop.Mappings.Add(Key(Source.DPadLeft, KeyNames.VkLeft));
            desktop.Mappings.Add(Key(Source.DPadRight, KeyNames.VkRight));
            desktop.Mappings.Add(Key(Source.A, KeyNames.VkEnter));
            desktop.Mappings.Add(Key(Source.B, KeyNames.VkEscape));
            desktop.Mappings.Add(Key(Source.X, KeyNames.VkBack));
            desktop.Mappings.Add(Key(Source.Y, KeyNames.VkSpace));
            desktop.Mappings.Add(Key(Source.LeftShoulder, 0x21)); // PageUp
            desktop.Mappings.Add(Key(Source.RightShoulder, 0x22)); // PageDown
            desktop.Mappings.Add(Key(Source.Back, KeyNames.VkLeft, Limits.ModAlt));
            desktop.Mappings.Add(Key(Source.Start, KeyNames.VkTab));
            list.Add(desktop);

            Profile action = new Profile
            {
                Name = "动作游戏示例",
                RightStick = new StickMouse { Enabled = true, Sensitivity = 800, DeadzonePercent = 12, CurvePercent = 150 },
                LeftStick = new StickMouse { Enabled = false, Sensitivity = 600, DeadzonePercent = 18, CurvePercent = 150 },
                ShiftActivators = new List<Source> { Source.LeftShoulder }
            };
            // Base layer
            action.Mappings.Add(Key(Source.A, KeyNames.VkSpace));
            action.Mappings.Add(Key(Source.B, KeyNames.VkLShift));
            action.Mappings.Add(Key(Source.X, 0x52)); // R
            action.Mappings.Add(Key(Source.Y, 0x45)); // E
            action.Mappings.Add(Key(Source.RightShoulder, 0x47)); // G
            action.Mappings.Add(Mouse(Source.LeftTrigger, MouseCode.Right));
            action.Mappings.Add(Mouse(Source.RightTrigger, MouseCode.Left));
            action.Mappings.Add(Key(Source.Back, KeyNames.VkTab));
            action.Mappings.Add(Key(Source.Start, KeyNames.VkEscape));
            action.Mappings.Add(Key(Source.LeftThumb, KeyNames.VkLControl));
            action.Mappings.Add(Mouse(Source.RightThumb, MouseCode.Middle));
            action.Mappings.Add(Key(Source.DPadUp, 0x31));
            action.Mappings.Add(Key(Source.DPadDown, 0x32));
            action.Mappings.Add(Key(Source.DPadLeft, 0x33));
            action.Mappings.Add(Key(Source.DPadRight, 0x34));
            // Shift layer (LeftShoulder held). First entry for a source is base, second is Shift.
            // Only mappings that were actually defined in the base layer get a Shift counterpart.
            // (LeftTrigger/RightTrigger remain mouse buttons in both layers unless explicitly reassigned.)
            action.Mappings.Add(Key(Source.A, 0x46)); // F
            action.Mappings.Add(Key(Source.B, 0x43)); // C
            action.Mappings.Add(Key(Source.X, 0x56)); // V
            action.Mappings.Add(Key(Source.Y, 0x54)); // T
            action.Mappings.Add(Key(Source.RightShoulder, 0x48)); // H
            action.Mappings.Add(Key(Source.DPadUp, 0x35));
            action.Mappings.Add(Key(Source.DPadDown, 0x36));
            action.Mappings.Add(Key(Source.DPadLeft, 0x37));
            action.Mappings.Add(Key(Source.DPadRight, 0x38));
            list.Add(action);

            Profile blank = new Profile { Name = "空白配置", RightStick = new StickMouse { Enabled = false } };
            list.Add(blank);
            return list;
        }
    }

    public static class JsonCodec
    {
        private static JavaScriptSerializer Create()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 4 * 1024 * 1024;
            s.RecursionLimit = 32;
            return s;
        }

        public static string Serialize(object value)
        {
            return Create().Serialize(value);
        }

        public static T Deserialize<T>(string json)
        {
            return Create().Deserialize<T>(json);
        }

        public static T Clone<T>(T value)
        {
            return Deserialize<T>(Serialize(value));
        }
    }

    public sealed class ProfileStore
    {
        public string DirectoryPath { get; private set; }
        public string FilePath { get; private set; }
        public AppStore Data { get; private set; }
        public string LoadWarning { get; private set; }
        private readonly Encoding utf8 = new UTF8Encoding(false);

        public ProfileStore(string directory)
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("directory");
            DirectoryPath = Path.GetFullPath(directory);
            FilePath = Path.Combine(DirectoryPath, "profiles.json");
            Data = new AppStore();
        }

        public void Load()
        {
            LoadWarning = null;
            Directory.CreateDirectory(DirectoryPath);
            if (!File.Exists(FilePath))
            {
                Data = CreateDefaultData();
                Save();
                return;
            }
            try
            {
                string json = File.ReadAllText(FilePath, Encoding.UTF8);
                AppStore loaded = JsonCodec.Deserialize<AppStore>(json);
                if (loaded == null) throw new InvalidDataException("配置文件的根节点为空。");
                if (loaded.Version <= 0) loaded.Version = 1;
                ProfileValidator.Normalize(loaded);
                Data = loaded;
            }
            catch (Exception ex)
            {
                string quarantine = Path.Combine(DirectoryPath, "profiles.corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                try { File.Copy(FilePath, quarantine, true); } catch { }
                LoadWarning = "原配置无法读取，已另存为 " + Path.GetFileName(quarantine) + "，并载入内置示例。";
                Data = CreateDefaultData();
                try { Save(); } catch { }
            }
        }

        private static AppStore CreateDefaultData()
        {
            AppStore s = new AppStore();
            s.Profiles.AddRange(BuiltinProfiles.Create());
            s.Settings.ActiveProfileId = s.Profiles[0].Id;
            return s;
        }

        public Profile ActiveProfile
        {
            get
            {
                Profile p = Data.Profiles.Find(delegate(Profile x) { return x.Id == Data.Settings.ActiveProfileId; });
                if (p == null)
                {
                    if (Data.Profiles.Count == 0) Data.Profiles.Add(new Profile());
                    p = Data.Profiles[0];
                    Data.Settings.ActiveProfileId = p.Id;
                }
                return p;
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(DirectoryPath);
            string json = JsonCodec.Serialize(Data);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json, utf8);
            if (File.Exists(FilePath))
            {
                try
                {
                    File.Replace(tmp, FilePath, FilePath + ".bak", true);
                }
                catch
                {
                    File.Copy(FilePath, FilePath + ".bak", true);
                    File.Copy(tmp, FilePath, true);
                    File.Delete(tmp);
                }
            }
            else
            {
                File.Move(tmp, FilePath);
            }
        }

        public string UniqueName(string desired)
        {
            string root = ProfileValidator.CleanName(desired, "新配置", Limits.MaxNameLength - 8);
            string candidate = root;
            int n = 2;
            while (Data.Profiles.Exists(delegate(Profile p) { return string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase); }))
            {
                candidate = root + " " + n;
                n++;
            }
            return candidate;
        }

        public Profile AddProfile(string name)
        {
            if (Data.Profiles.Count >= Limits.MaxProfiles) throw new InvalidOperationException("配置数量已达上限（" + Limits.MaxProfiles + " 个）。");
            Profile p = new Profile { Name = UniqueName(name) };
            p.RightStick.Enabled = false;
            Data.Profiles.Add(p);
            Data.Settings.ActiveProfileId = p.Id;
            Save();
            return p;
        }

        public Profile DuplicateActive()
        {
            if (Data.Profiles.Count >= Limits.MaxProfiles) throw new InvalidOperationException("配置数量已达上限（" + Limits.MaxProfiles + " 个）。");
            Profile copy = JsonCodec.Clone(ActiveProfile);
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = UniqueName(ActiveProfile.Name + " 副本");
            // Macro references are internal to the profile; remap ids so copies stay independent.
            Dictionary<string, string> newMacroIds = new Dictionary<string, string>();
            foreach (Macro m in copy.Macros) { string id = Guid.NewGuid().ToString("N"); newMacroIds[m.Id] = id; m.Id = id; }
            foreach (Binding b in copy.Mappings) { string nid; if (b.Output == OutputType.Macro && newMacroIds.TryGetValue(b.MacroId ?? "", out nid)) b.MacroId = nid; }
            ProfileValidator.NormalizeProfile(copy);
            Data.Profiles.Add(copy);
            Data.Settings.ActiveProfileId = copy.Id;
            Save();
            return copy;
        }

        public void DeleteProfile(string id)
        {
            int idx = Data.Profiles.FindIndex(delegate(Profile p) { return p.Id == id; });
            if (idx < 0) return;
            Data.Profiles.RemoveAt(idx);
            if (Data.Profiles.Count == 0)
            {
                Profile p = new Profile { Name = "空白配置" };
                p.RightStick.Enabled = false;
                Data.Profiles.Add(p);
            }
            if (Data.Settings.ActiveProfileId == id)
            {
                Profile next = Data.Profiles[Math.Min(idx, Data.Profiles.Count - 1)];
                Data.Settings.ActiveProfileId = next.Id;
            }
            Save();
        }

        public void ExportActive(string path)
        {
            File.WriteAllText(path, JsonCodec.Serialize(ActiveProfile), utf8);
        }

        public Profile ImportProfile(string path)
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            if (json.Length > 4 * 1024 * 1024) throw new InvalidDataException("配置文件过大。");
            Profile p = JsonCodec.Deserialize<Profile>(json);
            if (p == null) throw new InvalidDataException("这不是有效的 PulsePad 配置文件。");
            if (Data.Profiles.Count >= Limits.MaxProfiles) throw new InvalidOperationException("配置数量已达上限（" + Limits.MaxProfiles + " 个）。");
            p.Id = Guid.NewGuid().ToString("N");
            p.Name = UniqueName(p.Name ?? "导入的配置");
            ProfileValidator.NormalizeProfile(p);
            Data.Profiles.Add(p);
            Data.Settings.ActiveProfileId = p.Id;
            Save();
            return p;
        }

        public void RestoreBuiltins()
        {
            List<Profile> defaults = BuiltinProfiles.Create();
            foreach (Profile d in defaults)
            {
                if (!Data.Profiles.Exists(delegate(Profile p) { return p.Name == d.Name; }))
                {
                    if (Data.Profiles.Count >= Limits.MaxProfiles) break;
                    Data.Profiles.Add(d);
                }
            }
            if (Data.Profiles.Count > 0 && (string.IsNullOrEmpty(Data.Settings.ActiveProfileId) || !Data.Profiles.Exists(delegate(Profile p) { return p.Id == Data.Settings.ActiveProfileId; })))
                Data.Settings.ActiveProfileId = Data.Profiles[0].Id;
            Save();
        }
    }
}
