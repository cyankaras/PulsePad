using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using PulsePad;

namespace PulsePad.Tests
{
    internal sealed class RecordingSink : IOutputSink
    {
        public readonly List<string> Events = new List<string>();
        public readonly List<string> Errors = new List<string>();
        private readonly bool[] keys = new bool[256];
        private readonly int[] keyDepth = new int[256];
        private readonly bool[] mouse = new bool[5];

        public void KeyDown(int vk)
        {
            if (keys[vk]) Errors.Add("duplicate keydown " + vk);
            keys[vk] = true; keyDepth[vk]++;
            Events.Add("D" + KeyNames.Name(vk));
        }
        public void KeyUp(int vk)
        {
            if (!keys[vk]) Errors.Add("keyup without down " + vk);
            keys[vk] = false; keyDepth[vk]++;
            Events.Add("U" + KeyNames.Name(vk));
        }
        public void MouseButtonDown(int button)
        {
            if (mouse[button]) Errors.Add("duplicate mouse down " + button);
            mouse[button] = true; Events.Add("MD" + button);
        }
        public void MouseButtonUp(int button)
        {
            if (!mouse[button]) Errors.Add("mouse up without down " + button);
            mouse[button] = false; Events.Add("MU" + button);
        }
        public void MouseWheel(int delta) { Events.Add("W" + delta); }
        public void MouseMove(int dx, int dy) { Events.Add("M" + dx + "," + dy); }
        public bool NoHeld()
        {
            for (int i = 0; i < 256; i++) if (keys[i]) return false;
            for (int i = 0; i < 5; i++) if (mouse[i]) return false;
            return true;
        }
        public string Dump(int max = 50)
        {
            int n = Math.Min(max, Events.Count);
            return string.Join(" ", Events.GetRange(0, n).ToArray()) + (Events.Count > n ? " …" : "");
        }
    }

    internal static class TestRunner
    {
        private static int passed, failed;
        private static readonly StringBuilder report = new StringBuilder();

        private static void Check(bool condition, string name, string detail = "")
        {
            if (condition) { passed++; report.AppendLine("[PASS] " + name); }
            else { failed++; report.AppendLine("[FAIL] " + name + (detail.Length > 0 ? " :: " + detail : "")); }
        }

        private static void Section(string name) { report.AppendLine(); report.AppendLine("## " + name); }

        private static PadSnapshot Press(params ushort[] buttons)
        {
            ushort bits = 0;
            foreach (ushort b in buttons) bits |= b;
            return new PadSnapshot { Connected = true, Buttons = bits, Packet = 1 };
        }

        // XInput reports the full current button set each poll, not a delta.
        // Callers pass the keys that should remain held; this releases all others.
        private static PadSnapshot Hold(ushort held)
        {
            return Press(held);
        }

        private static Binding Map(Profile p, Source s, OutputType output, int code, ActivationMode mode = ActivationMode.Hold, int mods = 0)
        {
            Binding b = new Binding { Source = s, Output = output, Code = code, Mode = mode, Modifiers = mods, TurboHz = 10 };
            p.Mappings.Add(b);
            return b;
        }

        private static void EngineTests()
        {
            Section("Basic keyboard, mouse, wheel and modifier output");
            Profile p = new Profile { Name = "test", RightStick = new StickMouse { Enabled = false } };
            Map(p, Source.A, OutputType.Key, 0x20);
            Map(p, Source.B, OutputType.MouseButton, (int)MouseCode.Right);
            Map(p, Source.X, OutputType.Key, (int)'C', ActivationMode.Hold, Limits.ModCtrl | Limits.ModShift);
            Map(p, Source.Y, OutputType.Key, 0x5A);
            Map(p, Source.LeftTrigger, OutputType.Key, 0x51);
            Map(p, Source.DPadUp, OutputType.WheelUp, 0);
            Map(p, Source.DPadDown, OutputType.WheelDown, 0);
            RecordingSink sink = new RecordingSink();
            MappingEngine e = new MappingEngine(sink, p);
            e.SetEnabled(true);
            PadSnapshot idle = Press();
            e.Step(idle, 0);
            e.Step(Hold(0x1000), 10);
            Check(sink.Dump() == "DSpace", "A -> Space press", sink.Dump());
            e.Step(Hold(0x2000), 20);
            Check(sink.Dump() == "DSpace USpace MD1", "B -> mouse right press releases A", sink.Dump());
            e.Step(Hold(0x4000), 30);
            Check(sink.Dump(14) == "DSpace USpace MD1 MU1 D左 Ctrl D左 Shift DC", "X -> Ctrl+Shift+C chord in modifier-first order", sink.Dump(14));
            e.Step(Hold(0x8000), 40);
            Check(sink.Events.Count == 11 && sink.Dump(20) == "DSpace USpace MD1 MU1 D左 Ctrl D左 Shift DC UC U左 Shift U左 Ctrl DZ", "Y key fires once while X chord releases in reverse order", sink.Dump(20));
            e.Step(Press(), 50);
            Check(sink.NoHeld() && sink.Errors.Count == 0 && sink.Events.Count == 12 && sink.Dump(20).EndsWith("UZ"), "releasing Y emits its key-up; no orphan output", sink.Dump() + " " + string.Join(",", sink.Errors.ToArray()));
            int before = sink.Events.Count;
            e.Step(Hold(0x1000), 60); // A held again
            Check(sink.Events.Count == before + 1 && sink.Events[before] == "DSpace", "re-press after release fires again");
            e.Step(Press(), 70);
            int wheelBefore = sink.Events.Count;
            e.Step(Press(0x0001), 80);
            e.Step(Press(0x0001), 90);
            Check(sink.Events.Count == wheelBefore + 1 && sink.Events[wheelBefore] == "W120", "wheel emits exactly one notch while button is held");
            e.Step(Press(), 100);
            e.Step(Press(0x0002), 110);
            Check(sink.Events[sink.Events.Count - 1] == "W-120", "wheel down sends negative delta");
            e.Step(Press(), 120);
            sink.Events.Clear();
            e.Step(Hold(0x1000), 130);
            Check(sink.Events.Count == 1, "held key emits once");
            e.Step(Hold(0x1000), 140);
            Check(sink.Events.Count == 1, "no key-repeat while held");
            e.SetEnabled(false);
            Check(sink.NoHeld(), "disabling engine releases held outputs");
            e.Step(Hold(0x1000), 150);
            Check(sink.Events.Count == 2 && sink.NoHeld(), "disabled engine emits nothing on new input");
            e.SetEnabled(true);
            e.Step(Hold(0x1000), 160);
            Check(sink.Events.Count == 3 && !sink.NoHeld(), "re-enabling while held picks the press up again");
            e.SetEnabled(false);

            Section("Disconnect and release");
            sink.Events.Clear();
            e.SetEnabled(true);
            e.Step(Hold(0x1000), 200);
            e.Step(new PadSnapshot { Connected = false }, 210);
            Check(sink.NoHeld() && sink.Events.Count == 2, "controller unplug releases held key", sink.Dump());
            e.Step(Hold(0x1000), 220);
            Check(sink.Events.Count == 3, "held state is reset after reconnect");
            e.ReleaseAll();
            Check(sink.NoHeld(), "ReleaseAll releases outputs");

            Section("Triggers, hysteresis and directional thresholds");
            Profile analog = new Profile { TriggerPercent = 40, DirectionPercent = 55, RightStick = new StickMouse { Enabled = false } };
            Map(analog, Source.LeftTrigger, OutputType.Key, (int)'T');
            Map(analog, Source.RightTrigger, OutputType.Key, (int)'R');
            Map(analog, Source.LeftStickUp, OutputType.Key, (int)'U');
            Map(analog, Source.LeftStickDown, OutputType.Key, (int)'D');
            Map(analog, Source.LeftStickLeft, OutputType.Key, (int)'L');
            Map(analog, Source.LeftStickRight, OutputType.Key, (int)'I');
            Map(analog, Source.DPadLeft, OutputType.Key, (int)'Q');
            RecordingSink asink = new RecordingSink();
            MappingEngine ae = new MappingEngine(asink, analog);
            ae.SetEnabled(true);
            ae.Step(new PadSnapshot { Connected = true, LeftTrigger = 100 }, 0);
            Check(asink.Events.Count == 0, "trigger below threshold does nothing");
            ae.Step(new PadSnapshot { Connected = true, LeftTrigger = 102 }, 10);
            Check(asink.Dump() == "DT", "trigger activates at configured threshold (40% = 102)", asink.Dump());
            ae.Step(new PadSnapshot { Connected = true, LeftTrigger = 92 }, 20);
            Check(asink.Events.Count == 1, "trigger remains active inside hysteresis band (92 > off=91)");
            ae.Step(new PadSnapshot { Connected = true, LeftTrigger = 91 }, 30);
            Check(asink.Dump() == "DT UT", "trigger releases below off threshold", asink.Dump());
            ae.Step(new PadSnapshot { Connected = true, LeftX = 18432 }, 40);
            Check(asink.Dump(20) == "DT UT DI", "left stick right fires directional mapping", asink.Dump(20));
            ae.Step(new PadSnapshot { Connected = true, LeftX = 18432, LeftY = 30000 }, 50);
            Check(asink.Dump(20) == "DT UT DI DU" && asink.NoHeld() == false, "orthogonal stick axis can fire simultaneously");
            ae.Step(new PadSnapshot { Connected = true, LeftX = -32768, LeftY = 32767 }, 60);
            Check(asink.Dump(24) == "DT UT DI DU DL UI", "opposite axes switch directions cleanly (Right->Left while Up stays held)", asink.Dump(24));
            ae.Step(new PadSnapshot { Connected = true, LeftX = -32768, LeftY = 32767, Buttons = 0x0004 }, 70);
            Check(asink.Events[asink.Events.Count - 1] == "DQ", "dpad left fires separately");
            ae.Step(Press(), 80);
            Check(asink.NoHeld() && asink.Errors.Count == 0, "all analog directions release cleanly", string.Join(",", asink.Errors.ToArray()));

            Section("Toggle latched rapid-fire, Turbo, duplicate key refs");
            // Latched rapid fire: first press starts pulses and locks the latch; second press stops.
            // At 10 Hz the period is 100 ms and the on-time is 40 ms, so pulses start at 10, 110, 210...
            Profile modes = new Profile { RightStick = new StickMouse { Enabled = false } };
            Map(modes, Source.A, OutputType.Key, (int)'T', ActivationMode.Toggle);
            Map(modes, Source.B, OutputType.Key, (int)'K', ActivationMode.Turbo).TurboHz = 10;
            Map(modes, Source.X, OutputType.Key, (int)'T');
            RecordingSink msink = new RecordingSink();
            MappingEngine me = new MappingEngine(msink, modes);
            me.SetEnabled(true);
            me.Step(Press(), 0);
            me.Step(Hold(0x1000), 10);
            Check(msink.Dump() == "DT", "Toggle first press starts output", msink.Dump());
            me.Step(Press(), 20); // release A: latched pulse train must continue
            me.Step(Press(), 49);
            Check(msink.Dump() == "DT", "Toggle stays down for the first pulse width (40 ms at 10 Hz)");
            me.Step(Press(), 50);
            Check(msink.Dump() == "DT UT", "Toggle pulse releases itself while controller button is up", msink.Dump());
            me.Step(Press(), 60);
            me.Step(Press(), 100);
            Check(msink.Dump() == "DT UT", "Toggle stays quiet during the 60 ms gap after the pulse", msink.Dump());
            me.Step(Press(), 110);
            Check(msink.Dump() == "DT UT DT", "Toggle starts the second pulse after controller button release", msink.Dump());
            me.Step(Hold(0x1000), 120);
            Check(msink.Dump() == "DT UT DT UT", "second press stops Toggle and releases the currently held pulse", msink.Dump());
            me.Step(Press(), 130);
            me.Step(Press(), 400);
            Check(msink.Dump() == "DT UT DT UT" && msink.NoHeld(), "stopped Toggle emits no further pulses", msink.Dump());
            msink.Events.Clear();
            me.Step(Hold(0x1000), 500);
            Check(msink.Dump() == "DT", "Toggle can be re-armed after stopping", msink.Dump());
            me.Step(Press(), 520);
            me.Step(Hold(0x1000), 530); // second press during on-phase -> releases pulse immediately
            Check(msink.Dump() == "DT UT", "re-armed Toggle stops during on-phase and emits matching key-up", msink.Dump());
            me.Step(Press(), 540);
            me.Step(Press(), 800);
            Check(msink.Dump() == "DT UT" && msink.NoHeld(), "no trailing pulses after re-armed stop", msink.Dump());
            me.ReleaseAll();
            msink.Events.Clear();
            // Two independent Toggle latches sharing one output key: ref-counting keeps the key balanced.
            Profile twin = new Profile { RightStick = new StickMouse { Enabled = false } };
            Map(twin, Source.A, OutputType.Key, (int)'J', ActivationMode.Toggle).TurboHz = 10;
            Map(twin, Source.X, OutputType.Key, (int)'J', ActivationMode.Toggle).TurboHz = 10;
            RecordingSink ts = new RecordingSink();
            MappingEngine te = new MappingEngine(ts, twin);
            te.SetEnabled(true);
            te.Step(Press(), 0);
            te.Step(Press(0x5000), 100); // both latches start on the same tick
            Check(ts.Dump() == "DJ", "two Toggle sources sharing a key emit a single down", ts.Dump());
            te.Step(Press(), 140); // both on-phase end
            Check(ts.Dump() == "DJ UJ", "both latches releasing restore the shared key cleanly", ts.Dump());
            te.Step(Press(0x1000), 150); // toggle A off (during its off-phase)
            te.Step(Press(), 160);
            te.Step(Press(), 200); // only X's pulse re-acquires the key
            Check(ts.Dump() == "DJ UJ DJ", "remaining X latch keeps pulsing after A is switched off", ts.Dump());
            te.Step(Press(), 203); // release X so the next press is a fresh rising edge
            te.Step(Press(0x4000), 205); // toggle X off during on-phase
            Check(ts.Dump() == "DJ UJ DJ UJ" && ts.NoHeld() && ts.Errors.Count == 0, "turning off all Toggle sources releases the shared key with no stuck output", ts.Dump());
            te.Step(Press(), 210);
            te.Step(Press(), 400);
            Check(ts.Dump() == "DJ UJ DJ UJ" && ts.NoHeld(), "no pulse survives after both latches stop", ts.Dump());

            // Turbo (hold-to-rapid-fire) is unchanged: pulses stop immediately on controller release.
            msink.Events.Clear();
            me.Step(Press(), 900);
            me.Step(Hold(0x2000), 1000);
            me.Step(Hold(0x2000), 1039);
            me.Step(Hold(0x2000), 1040);
            me.Step(Hold(0x2000), 1099);
            me.Step(Hold(0x2000), 1100);
            Check(msink.Dump() == "DK UK DK", "Turbo generates 10 Hz pulses (40 ms on / 60 ms off)", msink.Dump());
            me.Step(Press(), 1105);
            Check(msink.NoHeld() && msink.Dump() == "DK UK DK UK", "Turbo stops and releases the active pulse on button release", msink.Dump());
            msink.Events.Clear();
            me.Step(Hold(0x2000), 1200);
            for (int t = 1205; t <= 1520; t += 5) me.Step(Hold(0x2000), t);
            int downs = 0, ups = 0;
            foreach (string ev in msink.Events) { if (ev == "DK") downs++; if (ev == "UK") ups++; }
            Check(downs >= 4 && downs <= 6 && Math.Abs(downs - ups) <= 1 && msink.Errors.Count == 0, "long Turbo run has bounded pulse count and balanced down/up", "downs=" + downs + " ups=" + ups + " " + msink.Dump(50));
            me.Step(Press(), 1525);
            Check(msink.NoHeld(), "releasing held Turbo ends all pulses");
            msink.Events.Clear();
            me.Step(Hold(0x2000), 1600); // pressed again
            me.SetEnabled(false);
            Check(msink.NoHeld(), "stopping engine while Turbo pulse is active releases it");
            me.Step(Press(), 1680);
            me.SetEnabled(true);
            msink.Events.Clear();
            // Disabling engine must clear a latched Toggle and stop its pulse train.
            me.Step(Press(), 1700);
            me.Step(Hold(0x1000), 1710);
            me.Step(Press(), 1720);
            me.SetEnabled(false);
            int afterDisable = msink.Events.Count;
            me.SetEnabled(true);
            me.Step(Press(), 1800);
            me.Step(Press(), 1900);
            Check(msink.NoHeld() && msink.Events.Count == afterDisable, "disabling mapping clears latched Toggle and it does not resume on re-enable", msink.Dump());
            // Toggle + Turbo sharing a key: reference counting leaves no orphan.
            msink.Events.Clear();
            me.Step(Hold(0x1000), 2005); // Toggle T locked on
            me.Step(Press(), 2010);
            me.Step(Hold(0x2000), 2020); // Turbo K pulses the same key as T? different key K, so no conflict; just verify both work
            Check(msink.Events.Count > 0 && msink.NoHeld() == false, "latched Toggle remains active while another held input operates");
            me.SetEnabled(false);
            Check(msink.NoHeld(), "disabling mapping releases all latched outputs");
            Section("Shift layers");
            Profile layers = new Profile { RightStick = new StickMouse { Enabled = false } };
            layers.ShiftActivators.Add(Source.LeftShoulder);
            Map(layers, Source.A, OutputType.Key, 0x20);
            Map(layers, Source.B, OutputType.Key, 0x45);
            Map(layers, Source.LeftShoulder, OutputType.Key, 0x10); // ignored as activator
            Map(layers, Source.A, OutputType.Key, (int)'F');
            Map(layers, Source.RightTrigger, OutputType.WheelUp, 0);
            layers.Mappings.Add(new Binding { Source = Source.RightTrigger, Output = OutputType.WheelUp, Code = 0 });
            layers.Mappings.Add(new Binding { Source = Source.RightTrigger, Output = OutputType.WheelDown, Code = 0 });
            RecordingSink ls = new RecordingSink();
            MappingEngine le = new MappingEngine(ls, layers);
            le.SetEnabled(true);
            le.Step(Press(), 0);
            le.Step(Hold(0x1000), 10);
            le.Step(Press(0x1100), 20);
            Check(ls.Dump() == "DSpace USpace DF", "holding Shift releases old layer then applies Shift mapping to still-held input", ls.Dump());
            le.Step(Press(0x1100, 0x2000), 30);
            Check(ls.Dump(10) == "DSpace USpace DF DE", "Shift layer maps B to E", ls.Dump(10));
            le.Step(Hold(0x1000), 40);
            Check(ls.Dump(30) == "DSpace USpace DF DE UE UF DSpace", "leaving Shift releases Shift outputs and reapplies base mapping", ls.Dump(30));
            le.Step(Press(), 50);
            Check(ls.NoHeld(), "releasing remaining input leaves no stale keys", ls.Dump());
            le.ReleaseAll();
            le.Step(Press(), 60);
            ls.Events.Clear();
            le.Step(Press(0x1100), 70);
            Check(ls.Dump() == "DF", "activating Shift while nothing else is held applies Shift layer", ls.Dump());
            le.ReleaseAll();

            Section("Macros");
            Profile mp = new Profile { RightStick = new StickMouse { Enabled = false } };
            Macro m = new Macro { Name = "testmacro", Repeat = 2 };
            m.Steps.Add(new MacroStep { Output = OutputType.Key, Code = 0x48, HoldMs = 50, DelayMs = 60 });
            m.Steps.Add(new MacroStep { Output = OutputType.MouseButton, Code = (int)MouseCode.Left, HoldMs = 30, DelayMs = 20 });
            mp.Macros.Add(m);
            Map(mp, Source.A, OutputType.Macro, 0).MacroId = m.Id;
            RecordingSink ks = new RecordingSink();
            MappingEngine ke = new MappingEngine(ks, mp);
            ke.SetEnabled(true);
            ke.Step(Press(), 0);
            ke.Step(Hold(0x1000), 100);
            ke.Step(Hold(0x1000), 150);
            ke.Step(Hold(0x1000), 209);
            ke.Step(Hold(0x1000), 210);
            ke.Step(Hold(0x1000), 240);
            ke.Step(Hold(0x1000), 260);
            ke.Step(Hold(0x1000), 309);
            ke.Step(Hold(0x1000), 310);
            ke.Step(Hold(0x1000), 370);
            ke.Step(Hold(0x1000), 400);
            ke.Step(Hold(0x1000), 420);
            Check(ks.Dump() == "DH UH MD0 MU0 DH UH MD0 MU0", "two-step macro repeats twice with hold and delay timings", ks.Dump());
            Check(ks.NoHeld(), "finished macro leaves no held keys");
            // A short tap starts one complete sequence and releases the first step at its normal hold time.
            ke.Step(Press(), 480);
            ks.Events.Clear();
            ke.Step(Hold(0x1000), 500);
            ke.Step(Press(), 510);
            ke.Step(Press(), 550);
            ke.Step(Press(), 610);
            ke.Step(Press(), 640);
            ke.Step(Press(), 660);
            ke.Step(Press(), 710);
            ke.Step(Press(), 770);
            ke.Step(Press(), 800);
            ke.Step(Press(), 820);
            Check(ks.Dump() == "DH UH MD0 MU0 DH UH MD0 MU0" && ks.NoHeld(), "short tap executes the configured repeats once and leaves no held keys", ks.Dump());

            Macro loop = new Macro { Name = "loop", Repeat = 1, LoopWhileHeld = true };
            loop.Steps.Add(new MacroStep { Output = OutputType.Key, Code = 0x4C, HoldMs = 30, DelayMs = 30 });
            mp.Macros.Add(loop);
            Map(mp, Source.B, OutputType.Macro, 0).MacroId = loop.Id;
            RecordingSink loopSink = new RecordingSink();
            MappingEngine loopEngine = new MappingEngine(loopSink, mp);
            loopEngine.SetEnabled(true);
            loopEngine.Step(Press(), 0);
            loopEngine.Step(Hold(0x2000), 1000);
            for (int t = 1030; t <= 1190; t += 30) loopEngine.Step(Hold(0x2000), t);
            loopEngine.Step(Press(), 1205);
            Check(loopSink.Events.Count >= 6 && loopSink.NoHeld(), "loop macro repeats while held and releases immediately on button up", loopSink.Dump());
            int d = 0, u = 0; foreach (string ev in loopSink.Events) { if (ev == "DL") d++; if (ev == "UL") u++; }
            Check(d == u && d >= 3, "loop macro has equal downs and ups", loopSink.Dump());
            loopEngine.Step(Press(), 1300);
            int heldCount = loopSink.Events.Count;
            loopEngine.Step(Press(), 1600);
            Check(loopSink.Events.Count == heldCount, "stopped loop macro emits nothing afterwards");
            // Long stall must not flood repeated events forever; state remains safe.
            loopSink.Events.Clear();
            loopEngine.Step(Hold(0x2000), 2000);
            loopEngine.Step(Hold(0x2000), 60000);
            Check(loopSink.NoHeld() || loopSink.Events[loopSink.Events.Count - 1] == "DL", "macro catch-up stays consistent after a long scheduling stall");
            loopEngine.SetEnabled(false);
            Check(loopSink.NoHeld(), "disabling engine cancels in-flight macro and releases keys");
        }

        private static void MouseTests()
        {
            Section("Stick to mouse conversion");
            Profile p = new Profile();
            p.RightStick.Enabled = true; p.RightStick.Sensitivity = 1000; p.RightStick.DeadzonePercent = 10; p.RightStick.CurvePercent = 100;
            RecordingSink sink = new RecordingSink();
            MappingEngine e = new MappingEngine(sink, p);
            e.SetEnabled(true);
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 0);
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 100);
            Check(sink.Dump() == "M100,0", "full right deflection yields sensitivity px/sec (100ms -> 100px)", sink.Dump());
            sink.Events.Clear();
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 150);
            Check(sink.Dump() == "M50,0", "1000px/s over 50ms emits 50px", sink.Dump());
            sink.Events.Clear();
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 200);
            Check(sink.Dump() == "M50,0", "sub-pixel remainders accumulate without loss", sink.Dump());
            sink.Events.Clear();
            e.Step(new PadSnapshot { Connected = true, RightY = 32767 }, 250);
            e.Step(new PadSnapshot { Connected = true, RightY = 32767 }, 350);
            Check(sink.Dump() == "M0,-50 M0,-100", "positive XInput Y maps to upward desktop movement", sink.Dump());
            sink.Events.Clear();
            p.RightStick.InvertY = true;
            e.Step(new PadSnapshot { Connected = true, RightY = 32767 }, 400);
            e.Step(new PadSnapshot { Connected = true, RightY = 32767 }, 500);
            Check(sink.Dump() == "M0,50 M0,100", "Invert Y flips vertical direction", sink.Dump());
            p.RightStick.InvertY = false;
            sink.Events.Clear();
            e.Step(new PadSnapshot { Connected = true, RightX = 3000 }, 520);
            e.Step(new PadSnapshot { Connected = true, RightX = 3000 }, 900);
            Check(sink.Events.Count == 0, "movement inside deadzone is ignored");
            p.RightStick.CurvePercent = 200;
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 1000);
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 1100);
            sink.Events.Clear();
            for (int t = 1200; t <= 2200; t += 100) e.Step(new PadSnapshot { Connected = true, RightX = 16384 }, t);
            int totalDx = 0;
            foreach (string ev in sink.Events)
            {
                if (ev.StartsWith("M")) totalDx += int.Parse(ev.Substring(1).Split(',')[0]);
            }
            Check(totalDx == 217 && sink.Events.Count == 11, "curve exponent shapes low-amplitude response (197.5 px/s for 1.1 s = 217.3 px)", "totalDx=" + totalDx + " " + sink.Dump());
            p.RightStick.CurvePercent = 100;
            p.LeftStick.Enabled = true; p.LeftStick.Sensitivity = 500; p.LeftStick.DeadzonePercent = 10;
            e.Step(new PadSnapshot { Connected = true, LeftX = 32767, RightX = 32767 }, 3000);
            sink.Events.Clear();
            e.Step(new PadSnapshot { Connected = true, LeftX = 32767, RightX = 32767 }, 3100);
            Check(sink.Dump() == "M150,0", "left and right stick movement combine into one delta", sink.Dump());
            e.SetEnabled(false);
            sink.Events.Clear();
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 3200);
            e.Step(new PadSnapshot { Connected = true, RightX = 32767 }, 4000);
            Check(sink.Events.Count == 0, "disabled stick mapping emits no mouse movement");
        }

        private static void StoreTests()
        {
            Section("Persistence, validation, import/export");
            string dir = Path.Combine(Path.GetTempPath(), "pulsepad-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                ProfileStore store = new ProfileStore(dir);
                store.Load();
                Check(store.Data.Profiles.Count == 3 && store.ActiveProfile.Name == "桌面导航", "fresh store seeds three usable built-in profiles");
                string originalId = store.ActiveProfile.Id;
                Profile created = store.AddProfile("测试配置");
                created.Mappings.Add(new Binding { Source = Source.A, Output = OutputType.Key, Code = 0x20 });
                store.Data.Settings.EnableOnStart = true;
                store.Data.Settings.ControllerSlot = 2;
                store.Save();
                ProfileStore reopened = new ProfileStore(dir);
                reopened.Load();
                Check(reopened.ActiveProfile.Name == "测试配置" && reopened.ActiveProfile.Mappings.Count == 1 && reopened.ActiveProfile.Mappings[0].Code == 0x20, "save and reload preserves active profile and binding");
                Check(reopened.Data.Settings.EnableOnStart && reopened.Data.Settings.ControllerSlot == 2, "save and reload preserves settings");
                Check(File.Exists(Path.Combine(dir, "profiles.json.bak")), "previous file retained as .bak on overwrite");
                Profile copy = reopened.DuplicateActive();
                Check(copy.Id != created.Id && copy.Name != created.Name && copy.Mappings.Count == 1 && copy.Mappings[0] != reopened.Data.Profiles.Find(delegate(Profile x) { return x.Id == created.Id; }).Mappings[0], "duplicate creates independent profile copy");
                string export = Path.Combine(dir, "export.pulsepad.json");
                reopened.ExportActive(export);
                int before = reopened.Data.Profiles.Count;
                Profile imported = reopened.ImportProfile(export);
                Check(reopened.Data.Profiles.Count == before + 1 && imported.Id != copy.Id && imported.Name.StartsWith(copy.Name), "export then import adds independent renamed profile");
                // Invalid entries are sanitized, not allowed to crash the engine.
                string dirty = "{\"Version\":99,\"Profiles\":[{\"Id\":\"dup\",\"Name\":\"   \",\"Mappings\":[{\"Source\":99,\"Output\":99,\"Code\":-1,\"Mode\":99,\"Modifiers\":4096,\"TurboHz\":-3},{\"Source\":0,\"Output\":1,\"Code\":500,\"Mode\":0},{\"Source\":1,\"Output\":1,\"Code\":65,\"Modifiers\":4095,\"TurboHz\":999},{\"Source\":1,\"Output\":1,\"Code\":66},{\"Source\":2,\"Output\":5,\"MacroId\":\"missing\"},{\"Source\":3,\"Output\":3,\"Code\":99,\"Modifiers\":4}],\"ShiftActivators\":[0,0,99,-1],\"Macros\":[{\"Id\":\"m\",\"Name\":\"bad\",\"Repeat\":1000,\"Steps\":[{\"Output\":99,\"Code\":0,\"HoldMs\":-2,\"DelayMs\":999999}]}],\"TriggerPercent\":0,\"DirectionPercent\":300,\"RightStick\":{\"Sensitivity\":999999,\"DeadzonePercent\":-4,\"CurvePercent\":0}}],\"Settings\":{\"ActiveProfileId\":\"nope\",\"ControllerSlot\":99}}";
                AppStore parsed = JsonCodec.Deserialize<AppStore>(dirty);
                ProfileValidator.Normalize(parsed);
                Check(parsed.Profiles.Count == 1 && parsed.Profiles[0].Name == "未命名配置", "invalid profile name falls back safely");
                Check(parsed.Settings.ActiveProfileId == parsed.Profiles[0].Id && parsed.Settings.ControllerSlot == -1, "invalid active id and slot are repaired");
                Profile s = parsed.Profiles[0];
                Check(s.Mappings.Count == 5 && s.Mappings.Exists(delegate(Binding b) { return b.Source == Source.B && b.Code == 65 && b.Modifiers == 15 && b.TurboHz == 10; }), "malformed mappings sanitized, duplicate layers bounded to two", "count=" + s.Mappings.Count + " " + string.Join("; ", s.Mappings.ConvertAll(delegate(Binding b) { return b.Source + ":" + b.Output + ":" + b.Code + ":" + b.Modifiers + ":" + b.TurboHz + ":" + b.Mode; }).ToArray()));
                Check(s.ShiftActivators.Count == 1 && s.TriggerPercent == 40 && s.DirectionPercent == 55 && s.RightStick.Sensitivity == 700 && s.RightStick.DeadzonePercent == 15 && s.RightStick.CurvePercent == 150, "numeric ranges clamped/restored to safe defaults");
                Check(s.Macros.Count == 1 && s.Macros[0].Repeat == 1 && s.Macros[0].Steps.Count == 1 && s.Macros[0].Steps[0].HoldMs == 50 && s.Macros[0].Steps[0].DelayMs == 60, "macro fields sanitized", s.Macros.Count == 1 ? "steps=" + s.Macros[0].Steps.Count + " repeat=" + s.Macros[0].Repeat + (s.Macros[0].Steps.Count > 0 ? " hold=" + s.Macros[0].Steps[0].HoldMs + " delay=" + s.Macros[0].Steps[0].DelayMs : "") : "no macro");
                // Corrupt JSON quarantine and recovery
                File.WriteAllText(Path.Combine(dir, "profiles.json"), "{ definitely not json");
                ProfileStore broken = new ProfileStore(dir);
                broken.Load();
                Check(broken.Data.Profiles.Count == 3 && !string.IsNullOrEmpty(broken.LoadWarning) && Directory.GetFiles(dir, "profiles.corrupt-*.json").Length == 1, "corrupt store is quarantined, original preserved and defaults restored");
                // Deletion keeps a valid active profile
                ProfileStore d = new ProfileStore(Path.Combine(dir, "delete"));
                d.Load();
                string aid = d.ActiveProfile.Id;
                d.DeleteProfile(aid);
                Check(d.ActiveProfile.Id != aid && d.Data.Profiles.Count == 2, "deleting active selects another profile");
                d.DeleteProfile(d.ActiveProfile.Id);
                d.DeleteProfile(d.ActiveProfile.Id);
                Check(d.Data.Profiles.Count == 1 && d.Data.Settings.ActiveProfileId == d.Data.Profiles[0].Id, "last profile cannot leave store empty");
                Check(BuiltinProfiles.Create().Count == 3, "built-ins available");
                Profile action = BuiltinProfiles.Create()[1];
                Check(action.FindMapping(Source.A).Code == 0x20 && action.Mappings.FindAll(delegate(Binding b) { return b.Source == Source.A; })[1].Code == 0x46, "action sample base and Shift mappings are present");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private sealed class FakeBackend : IControllerBackend
        {
            public string Name { get { return "FakeXInput"; } }
            public PadSnapshot Current = new PadSnapshot();
            public bool Poll(int preferred, out int slot, out PadSnapshot state, out int battery)
            {
                slot = 1; battery = 75; state = Current;
                return Current.Connected;
            }
            public void Dispose() { }
        }

        private static void ServiceTests()
        {
            Section("Service thread and safety");
            string dir = Path.Combine(Path.GetTempPath(), "pulsepad-service-" + Guid.NewGuid().ToString("N"));
            try
            {
                ProfileStore store = new ProfileStore(dir);
                store.Load();
                FakeBackend fake = new FakeBackend();
                using (MappingService service = new MappingService(store, fake))
                {
                    service.Start();
                    fake.Current = new PadSnapshot { Connected = true, Buttons = 0x1000, Packet = 1 };
                    System.Threading.Thread.Sleep(260);
                    Check(service.Status.Connected && service.Status.Slot == 1 && service.Status.BatteryPercent == 75, "service detects controller and publishes battery/slot status");
                    Check(service.Latest.Buttons == 0x1000, "service publishes latest pad snapshot");
                    Check(!service.IsEnabled, "service starts disarmed");
                    service.SetEnabled(true);
                    System.Threading.Thread.Sleep(90);
                    Check(service.IsEnabled, "service can be armed");
                    fake.Current = new PadSnapshot { Connected = false };
                    System.Threading.Thread.Sleep(210);
                    Check(!service.Status.Connected && service.FailedOutputCount == 0, "service handles disconnect and releases outputs");
                    service.SetEnabled(false);
                }
                Check(true, "service disposes without hanging");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
        private static void NativeTests()
        {
            Section("Native APIs available on this machine");
            try
            {
                using (XInputBackend xi = new XInputBackend())
                {
                    Check(!string.IsNullOrEmpty(xi.Name), "XInput DLL loads through GetProcAddress", xi.Name);
                    int slot, battery;
                    PadSnapshot snap;
                    bool connected = xi.Poll(-1, out slot, out snap, out battery);
                    report.AppendLine("  XInput backend=" + xi.Name + ", connected=" + connected + ", slot=" + slot);
                }
                uint scan = MapVirtualKey(0x41, 0);
                Check(scan != 0, "MapVirtualKey resolves scan codes for SendInput", "scan=" + scan);
                // End-to-end OS output probe using VK_F13 (a harmless function key with no text effect).
                SendInputSink probe = new SendInputSink();
                probe.KeyDown(0x7C);
                System.Threading.Thread.Sleep(90);
                bool down = (GetAsyncKeyState(0x7C) & 0x8000) != 0;
                probe.KeyUp(0x7C);
                System.Threading.Thread.Sleep(90);
                bool up = (GetAsyncKeyState(0x7C) & 0x8000) == 0;
                report.AppendLine("  SendInput probe F13: down=" + down + ", released=" + up + ", failures=" + probe.FailedCount);
                Check(down && up && probe.FailedCount == 0, "SendInputSink delivers a real F13 down/up and leaves it released");
            }
            catch (Exception ex) { Check(false, "native API smoke", ex.Message); }
        }

        private static void MoreEngineTests()
        {
            Section("Edge cases");
            Profile p = new Profile { RightStick = new StickMouse { Enabled = false } };
            Map(p, Source.A, OutputType.Key, 0x20, ActivationMode.Toggle);
            Map(p, Source.B, OutputType.Key, 0x20, ActivationMode.Turbo);
            Map(p, Source.X, OutputType.Key, (int)'M', ActivationMode.Toggle);
            Macro mc = new Macro { Name = "modmacro", Repeat = 1 };
            mc.Steps.Add(new MacroStep { Output = OutputType.Key, Code = (int)'S', Modifiers = Limits.ModCtrl | Limits.ModAlt, HoldMs = 30, DelayMs = 20 });
            p.Macros.Add(mc);
            Map(p, Source.Y, OutputType.Macro, 0).MacroId = mc.Id;
            RecordingSink s = new RecordingSink();
            MappingEngine e = new MappingEngine(s, p);
            e.SetEnabled(true);
            e.Step(Press(), 0);
            e.Step(Hold(0x1000), 10); // A toggles Space on
            e.Step(Press(), 20);
            e.Step(Hold(0x2000), 30); // B starts turbo pulsing Space too
            for (int t = 40; t <= 130; t += 10) e.Step(Hold(0x2000), t);
            e.Step(Press(), 135);
            Check(!s.NoHeld(), "disarming Turbo leaves shared key held by Toggle (refcount is exact)", s.Dump());
            e.Step(Hold(0x1000), 150); // A toggles Space off
            e.Step(Press(), 160);
            Check(s.NoHeld(), "toggling off clears remaining Space reference");
            s.Events.Clear();
            e.Step(Hold(0x8000), 200); // Y macro chord down
            e.Step(Press(), 231); // chord hold ended
            e.Step(Press(), 252);
            Check(s.Dump() == "D左 Ctrl D左 Alt DS US U左 Alt U左 Ctrl" && s.NoHeld(), "macro modifier chord uses correct down/reverse-up order", s.Dump());
            s.Events.Clear();
            e.Step(Hold(0x4000), 300);
            e.Step(Press(), 310);
            Check(s.Dump() == "DM", "Toggle M down", s.Dump());
            e.ReleaseAll();
            Check(s.NoHeld(), "ReleaseAll clears latched Toggle");
            e.Step(Press(), 320);
            e.Step(Hold(0x4000), 330);
            e.Step(Press(), 340);
            Check(s.Events.Count == 3 && s.Events[1] == "UM" && s.Events[2] == "DM" && !s.NoHeld(), "Toggle state resets after ReleaseAll (next press latches on again)", s.Dump());
            e.ReleaseAll();

            // Duplicate output from a Macro and a Hold key: each path keeps its own reference.
            Profile dup = new Profile { RightStick = new StickMouse { Enabled = false } };
            Macro m = new Macro { Name = "dup", Repeat = 2 };
            m.Steps.Add(new MacroStep { Output = OutputType.Key, Code = 0x20, HoldMs = 50, DelayMs = 10 });
            dup.Macros.Add(m);
            Map(dup, Source.A, OutputType.Macro, 0).MacroId = m.Id;
            Map(dup, Source.B, OutputType.Key, 0x20);
            RecordingSink ds = new RecordingSink();
            MappingEngine de = new MappingEngine(ds, dup);
            de.SetEnabled(true);
            de.Step(Press(), 0);
            de.Step(Hold(0x2000), 10); // B holds space -> DSpace
            de.Step(Hold(0x3000), 20); // A macro also starts using Space (same key, ref 2)
            de.Step(Hold(0x2000), 70); // macro releases first pulse; B keeps Space down
            Check(ds.Dump() == "DSpace", "Macro releasing a shared key does not emit key-up while Hold source still holds it", ds.Dump());
            de.Step(Hold(0x2000), 80); // macro re-acquires Space for repeat 2
            de.Step(Hold(0x2000), 130); // macro releases again; B still holds
            de.Step(Hold(0x2000), 140); // macro finishes
            Check(ds.Dump() == "DSpace" && !ds.NoHeld(), "Macro and Hold sharing a key never releases it early or double-emits down", ds.Dump());
            de.Step(Press(), 150); // final source (B) releases
            Check(ds.NoHeld() && ds.Errors.Count == 0, "Macro and Hold sharing a key never releases it early or double-releases", ds.Dump() + " " + string.Join(",", ds.Errors.ToArray()));
            int spaceDowns = 0, spaceUps = 0;
            foreach (string ev in ds.Events) { if (ev == "DSpace") spaceDowns++; if (ev == "USpace") spaceUps++; }
            Check(spaceDowns == 1 && spaceUps == 1, "shared Space is emitted exactly once down and once up", ds.Dump());

            // Shift activators can be triggers or stick directions.
            Profile analog = new Profile { RightStick = new StickMouse { Enabled = false } };
            analog.ShiftActivators.Add(Source.LeftTrigger);
            Map(analog, Source.A, OutputType.Key, (int)'A');
            Map(analog, Source.A, OutputType.Key, (int)'B');
            RecordingSink asink = new RecordingSink();
            MappingEngine ae = new MappingEngine(asink, analog);
            ae.SetEnabled(true);
            ae.Step(new PadSnapshot { Connected = true }, 0);
            ae.Step(new PadSnapshot { Connected = true, LeftTrigger = 200 }, 10);
            ae.Step(new PadSnapshot { Connected = true, LeftTrigger = 200, Buttons = 0x1000 }, 20);
            ae.Step(new PadSnapshot { Connected = true, LeftTrigger = 0, Buttons = 0x1000 }, 30);
            ae.Step(Press(), 40);
            Check(asink.Dump() == "DB UB DA UA", "trigger as Shift activator switches layers and releases cleanly", asink.Dump());

            // Invalid layer records and duplicate presses do not break the engine.
            Profile bare = new Profile { RightStick = new StickMouse { Enabled = false } };
            Map(bare, Source.A, OutputType.Key, 0x41);
            RecordingSink bs = new RecordingSink();
            MappingEngine be = new MappingEngine(bs, bare);
            be.Step(Press(0x1000), 0);
            Check(bs.Events.Count == 0, "disarmed engine ignores input from the first sample");
            be.SetEnabled(true);
            be.Step(Hold(0x1000), 10);
            be.SetProfile(null);
            Check(bs.NoHeld(), "setting a null profile releases outputs and is safe");
        }

        private static void LoopToggleTests()
        {
            Section("Macro loop-toggle (press to start, press again to stop)");
            Profile p = new Profile { RightStick = new StickMouse { Enabled = false } };
            Macro m = new Macro { Name = "toggleLoop", Repeat = 1, LoopToggle = true };
            m.Steps.Add(new MacroStep { Output = OutputType.Key, Code = 0x4C, HoldMs = 30, DelayMs = 30 });
            p.Macros.Add(m);
            Map(p, Source.A, OutputType.Macro, 0).MacroId = m.Id;
            RecordingSink s = new RecordingSink();
            MappingEngine e = new MappingEngine(s, p);
            e.SetEnabled(true);
            e.Step(Press(), 0);
            e.Step(Hold(0x1000), 100); // press once: starts
            e.Step(Press(), 130);  // released: still running
            for (int t = 140; t <= 330; t += 10) e.Step(Press(), t);
            Check(s.Dump().StartsWith("DL UL DL"), "loop toggle starts after first press and continues after release", s.Dump());
            e.Step(Hold(0x1000), 340); // second press: stop
            e.Step(Press(), 350);
            Check(s.NoHeld() && s.Errors.Count == 0, "second press stops loop-toggle immediately with balanced key down/up", s.Dump() + " " + string.Join(",", s.Errors.ToArray()));
            int stoppedAt = s.Events.Count;
            for (int t = 400; t <= 900; t += 10) e.Step(Press(), t);
            Check(s.Events.Count == stoppedAt && s.NoHeld(), "stopped loop-toggle macro produces no further events", s.Dump());
            s.Events.Clear();
            e.Step(Hold(0x1000), 1000); // start again
            e.Step(Press(), 1030);
            e.Step(Hold(0x1000), 1050); // stop while first step is still held
            e.Step(Press(), 1060);
            Check(s.NoHeld() && s.Events.Count >= 2, "stopping during a long hold releases that step", s.Dump());
            int done = s.Events.Count;
            e.Step(Press(), 1400);
            Check(s.Events.Count == done, "no late step runs after early stop", s.Dump());

            // Two different mappings can run the same macro definition independently.
            Map(p, Source.B, OutputType.Macro, 0).MacroId = m.Id;
            s.Events.Clear();
            e.Step(Hold(0x1000), 2000); // start A
            e.Step(Hold(0x1000), 2100); // release A; A still looping
            e.Step(Hold(0x2000), 2110); // start B while A running
            Check(s.Events.Count >= 2, "a second input may start the same loop-toggle macro while first is running", s.Dump());
            Check(s.NoHeld() == false, "at least one loop is actively emitting");
            e.Step(Press(), 2200);
            e.Step(Hold(0x1000), 2250); // stop A
            e.Step(Press(), 2260);
            int afterA = s.Events.Count;
            e.Step(Press(), 2400);
            Check(s.Events.Count > afterA, "stopping A leaves B looping independently", s.Dump());
            e.Step(Hold(0x2000), 2440); // stop B
            e.Step(Press(), 2450);
            Check(s.NoHeld(), "stopping B ends the last loop with no orphan", s.Dump());
            int finalCount = s.Events.Count;
            e.Step(Press(), 3000);
            Check(s.Events.Count == finalCount && s.NoHeld(), "both independent loops remain stopped", s.Dump());

            // Disabling mapping, switching layers, or releasing all output cancels latched loops.
            e.Step(Hold(0x1000), 3000);
            e.Step(Press(), 3020);
            e.SetEnabled(false);
            Check(s.NoHeld(), "disabling mapping stops latched loop-toggle macro and releases keys");
            e.SetEnabled(true);
            s.Events.Clear();
            e.Step(Press(), 3100);
            e.Step(Press(), 3500);
            Check(s.Events.Count == 0, "latched loop does not resume after engine is re-enabled", s.Dump());
            e.Step(Press(), 3600);
            e.Step(Hold(0x1000), 3610);
            e.Step(Press(), 3620);
            e.ReleaseAll();
            Check(s.NoHeld(), "ReleaseAll stops a running loop-toggle macro");
            int cleared = s.Events.Count;
            e.Step(Press(), 4000);
            Check(s.Events.Count == cleared, "released loop-toggle stays stopped", s.Dump());

            // Macro disabled by repeat count vs loop mode: one-shot remains bounded and hold-loop remains release-bound.
            Macro once = new Macro { Name = "once", Repeat = 2 };
            once.Steps.Add(new MacroStep { Output = OutputType.Key, Code = 0x4F, HoldMs = 20, DelayMs = 20 });
            p.Macros.Add(once);
            Map(p, Source.X, OutputType.Macro, 0).MacroId = once.Id;
            RecordingSink os = new RecordingSink();
            MappingEngine oe = new MappingEngine(os, p);
            oe.SetEnabled(true);
            oe.Step(Press(), 0);
            oe.Step(Press(0x4000), 50);
            oe.Step(Press(), 140);
            Check(os.Dump() == "DO UO DO UO" && os.NoHeld(), "non-loop macro with Repeat=2 still runs exactly twice after one tap", os.Dump());
            oe.Step(Press(), 300);
            Check(os.NoHeld(), "non-loop macro remains idle afterwards");

            Macro hold = new Macro { Name = "holdLoop", Repeat = 1, LoopWhileHeld = true };
            hold.Steps.Add(new MacroStep { Output = OutputType.Key, Code = 0x50, HoldMs = 25, DelayMs = 25 });
            p.Macros.Add(hold);
            Map(p, Source.Y, OutputType.Macro, 0).MacroId = hold.Id;
            RecordingSink hs = new RecordingSink();
            MappingEngine he = new MappingEngine(hs, p);
            he.SetEnabled(true);
            he.Step(Press(), 0);
            he.Step(Press(0x8000), 100);
            he.Step(Press(), 160);
            Check(hs.Dump() == "DP UP" && hs.NoHeld(), "hold-loop macro stops on controller release", hs.Dump());
            int holdCount = hs.Events.Count;
            he.Step(Press(), 400);
            Check(hs.Events.Count == holdCount, "hold-loop macro stays stopped after release");

            // Validator clamps ambiguous dual-loop flags to toggle-loop and JSON round-trip preserves mode.
            Macro both = new Macro { Name = "both", LoopToggle = true, LoopWhileHeld = true };
            both.Steps.Add(new MacroStep());
            p.Macros.Add(both);
            ProfileValidator.NormalizeProfile(p);
            Check(both.LoopToggle && !both.LoopWhileHeld, "normalization makes loop flags mutually exclusive (toggle wins)");
            p.Macros.Remove(both);
            string json = JsonCodec.Serialize(p);
            Profile restored = JsonCodec.Deserialize<Profile>(json);
            Check(restored.FindMacro(m.Id).LoopToggle && !restored.FindMacro(once.Id).LoopToggle && restored.FindMacro(once.Id).Repeat == 2, "LoopToggle persists independently of Repeat and hold-loop flags");
        }
        private static int Main(string[] args)
        {
            try
            {
                EngineTests();
                MouseTests();
                StoreTests();
                ServiceTests();
                NativeTests();
                MoreEngineTests();
                LoopToggleTests();
            }
            catch (Exception ex)
            {
                failed++;
                report.AppendLine("[ERROR] unhandled exception: " + ex);
            }
            report.Insert(0, "PulsePad automated verification" + Environment.NewLine + "Passed: " + passed + "  Failed: " + failed + Environment.NewLine);
            report.AppendLine();
            report.AppendLine("RESULT " + (failed == 0 ? "OK" : "FAILED") + " passed=" + passed + " failed=" + failed);
            string text = report.ToString();
            Console.OutputEncoding = Encoding.UTF8;
            Console.Write(text);
            string output = args.Length > 0 ? args[0] : null;
            if (!string.IsNullOrEmpty(output)) File.WriteAllText(output, text, new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
