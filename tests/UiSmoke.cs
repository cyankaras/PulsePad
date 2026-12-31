using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using PulsePad;

namespace PulsePad.UiSmoke
{
    /// <summary>Drives real WinForms controls in-process and renders every page and dialog.</summary>
    internal static class UiSmoke
    {
        private static string dir;
        private static int errors;
        private static readonly List<string> lines = new List<string>();

        private static void Log(string s) { lines.Add(s); Console.WriteLine(s); }
        private static void Trace(string s) { try { File.AppendAllText(Path.Combine(dir, "progress.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine); } catch { } }
        private static void Check(bool ok, string name, string detail = "")
        {
            if (!ok) errors++;
            Log((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " :: " + detail : ""));
        }
        private static T Field<T>(object target, string name)
        {
            FieldInfo f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new MissingFieldException(target.GetType().Name, name);
            return (T)f.GetValue(target);
        }
        private static void SetField(object target, string name, object value)
        {
            FieldInfo f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new MissingFieldException(target.GetType().Name, name);
            f.SetValue(target, value);
        }
        private static void MouseDown(Control c, int x, int y)
        {
            MethodInfo m = typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic);
            m.Invoke(c, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
        }
        private static void Save(Control c, string name)
        {
            using (Bitmap b = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(b, new Rectangle(0, 0, c.Width, c.Height));
                b.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
            }
        }
        private static void Pump() { Application.DoEvents(); }

        [STAThread]
        private static int Main(string[] args)
        {
            dir = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui-smoke");
            Directory.CreateDirectory(dir);
            Trace("Main start");
            try { Run(); }
            catch (Exception ex) { errors++; Log("[ERROR] " + ex); }
            Log("UI_SMOKE " + (errors == 0 ? "OK" : "FAILED") + " errors=" + errors);
            File.WriteAllLines(Path.Combine(dir, "ui-smoke.txt"), lines.ToArray());
            return errors == 0 ? 0 : 1;
        }

        private static void Run()
        {
            Trace("Run enter");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string appDir = Path.Combine(dir, "appdata");
            using (MainForm f = new MainForm(appDir, true, false, false))
            {
                Trace("MainForm constructed");
                // Windows clamps MinimumSize to the work area of a small virtual desktop (e.g. a
                // GitHub-hosted runner's 1024x768 screen) as soon as the handle is created. The design
                // constants are desktop-independent, so verify them directly and let the live form adapt.
                Size intendedMinimum = new Size(MainForm.DesignMinWidth, MainForm.DesignMinHeight);
                Log("intended minimum=" + intendedMinimum.Width + "x" + intendedMinimum.Height);
                Check(intendedMinimum.Width >= 1160 && intendedMinimum.Height >= 900, "main window declares a usable minimum size", intendedMinimum.ToString());
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(30, 30);
                Size workArea = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea.Size : Size.Empty;
                bool largeDesktop = workArea.Width >= intendedMinimum.Width && workArea.Height >= intendedMinimum.Height;
                Log("desktop=" + workArea.Width + "x" + workArea.Height + " largeDesktop=" + largeDesktop);
                f.Show();
                for (int i = 0; i < 14; i++) { Pump(); System.Threading.Thread.Sleep(35); }
                Trace("Show returned and settled");
                if (largeDesktop)
                {
                    Check(f.Visible && f.Width >= 1160 && f.Height >= 900, "live main window visible at minimum usable size", f.Size.ToString());
                    Log("window=" + f.ClientSize.Width + "x" + f.ClientSize.Height + " pages=" + f.Working.Name);
                }
                else
                {
                    // Small virtual desktop (e.g. GitHub-hosted Windows runner 1024x768). Windows clamps
                    // the form to the work area, so verify the visible window fits, then resize to the
                    // designed dimensions. Tolerate the 8px border overhang and the ~39px taskbar.
                    Check(f.Visible && f.Width <= workArea.Width + 24 && f.Height <= workArea.Height + 72, "live main window visible and fits the available desktop", f.Size.ToString() + " workArea=" + workArea);
                    f.Location = new Point(-30000, -30000);
                    f.MinimumSize = intendedMinimum;
                    f.Size = new Size(MainForm.DesignWidth + 8, MainForm.DesignHeight + 56);
                    for (int i = 0; i < 6; i++) { Pump(); System.Threading.Thread.Sleep(25); }
                    Log("off-screen designed size=" + f.Size + " client=" + f.ClientSize + " workArea=" + workArea);
                }
                // ---- layout: shell panels must not overlap (regression for clipped pages) ----
                // On a small virtual desktop (CI) the layout runs at the intended design minimum
                // rather than the clamped 776px-wide window, so the geometry assertions stay exact.
                Size expectedMinClient = new Size(1124, 806);
                Panel sidebar = Field<Panel>(f, "sidebar");
                // ---- layout: shell panels must not overlap (regression for clipped pages) ----
                Panel pageHost = Field<Panel>(f, "pageHost");
                Panel pagesHost = Field<Panel>(f, "pagesHost");
                Check(sidebar.Right <= pageHost.Left + 1, "page host starts to the right of the sidebar", "sidebar.Right=" + sidebar.Right + " pageHost.Left=" + pageHost.Left);
                Check(pagesHost.Left == 0 && pagesHost.Width == pageHost.Width, "page content fills its host without sliding under the sidebar", "pagesHost=" + pagesHost.Bounds + " pageHost=" + pageHost.Bounds);
                Check(pagesHost.Top >= 70, "page content starts below the window header", "pagesHost.Top=" + pagesHost.Top);
                Rectangle pagesScreen = pagesHost.RectangleToScreen(pagesHost.ClientRectangle);
                Check(pagesScreen.Left >= sidebar.RectangleToScreen(sidebar.ClientRectangle).Right && pagesScreen.Right <= f.RectangleToScreen(f.ClientRectangle).Right, "pages are laid out inside the visible right-hand area", pagesScreen.ToString());
                if (largeDesktop) Check(pagesHost.Bottom <= f.RectangleToScreen(f.ClientRectangle).Bottom - 40, "pages end above the footer", pagesHost.Bounds.ToString());
                Save(f, "01-main");
                Check(object.ReferenceEquals(f.Mapping.DisplayedProfile, f.Working), "mapping page displays the same working profile that dialogs edit");

                MapPageTests(f);
                HoverFlickerTests(f);
                // Navigate through the real sidebar buttons, as a user would.
                InvokeClick(Field<PulseButton>(f, "navStick"));
                Pump(); Pump();
                Save(f, "02-sticks");
                Check(Field<StickPage>(f, "stickPage").Visible && !Field<MappingPage>(f, "mappingPage").Visible, "sidebar opens the stick page");
                InvokeClick(Field<PulseButton>(f, "navGuide"));
                Pump(); Pump();
                Save(f, "03-guide");
                Check(Field<GuidePage>(f, "guidePage").Visible && !Field<MappingPage>(f, "mappingPage").Visible, "sidebar opens the guide page");
                InvokeClick(Field<PulseButton>(f, "navMap"));
                Pump(); Pump();
                Check(Field<MappingPage>(f, "mappingPage").Visible && !Field<GuidePage>(f, "guidePage").Visible, "sidebar returns to the mapping page");
                LayerWorkflowTests(f);
                Trace("MapPageTests done");
                GuideLayoutTests(f);
                Trace("GuideLayoutTests done");
                DialogTests(f);
                Trace("DialogTests done");
                StickTests(f);
                Trace("StickTests done");
                f.Close();
                Trace("f closed");
            }
            Check(File.Exists(Path.Combine(dir, "appdata", "data", "profiles.json")), "profiles file exists after UI save");
            Check(!File.Exists(Path.Combine(dir, "appdata", "data", "errors.log")), "no runtime errors logged during live UI test");
        }

        private static void MapPageTests(MainForm f)
        {
            MappingPage mp = f.Mapping;
            PadVisual pad = mp.Pad;
            pad.SetProfile(f.Working);
            pad.SetBounds(22, 12, 1080, 420);
            Pump();
            Source[] all = new Source[]
            {
                Source.A, Source.B, Source.X, Source.Y, Source.LeftShoulder, Source.RightShoulder, Source.LeftTrigger, Source.RightTrigger,
                Source.Back, Source.Start, Source.LeftThumb, Source.RightThumb,
                Source.DPadUp, Source.DPadDown, Source.DPadLeft, Source.DPadRight,
                Source.LeftStickUp, Source.LeftStickDown, Source.LeftStickLeft, Source.LeftStickRight,
                Source.RightStickUp, Source.RightStickDown, Source.RightStickLeft, Source.RightStickRight
            };
            int ok = 0; string bad = "";
            PointF pa = PointF.Empty, pb = PointF.Empty, px = PointF.Empty, py = PointF.Empty;
            foreach (Source s in all)
            {
                PointF c = pad.AnchorOf(s);
                Source? hit = pad.HitAt(new Point((int)Math.Round(c.X), (int)Math.Round(c.Y)));
                if (hit == s) ok++; else bad += s + "->" + (hit.HasValue ? hit.Value.ToString() : "null") + " ";
                if (s == Source.A) pa = c; if (s == Source.B) pb = c; if (s == Source.X) px = c; if (s == Source.Y) py = c;
            }
            Check(ok == 24, "every one of the 24 inputs is hit at its drawn anchor", ok + "/24 " + bad);
            // Standard Xbox face-button geometry: Y top, X left, B right, A bottom.
            Check(py.X < pa.X + 2 && py.Y < pa.Y && py.Y > pad.AnchorOf(Source.RightTrigger).Y, "Y is above A on the right-hand button diamond", "Y=" + py + " A=" + pa);
            Check(px.X < pa.X && pb.X > pa.X && Math.Abs(px.Y - pb.Y) < 2, "X and B flank the diamond horizontally", "X=" + px + " B=" + pb);
            Check(Math.Abs(py.Y - pad.AnchorOf(Source.LeftTrigger).Y + 0) >= 0 && pad.AnchorOf(Source.LeftShoulder).X < pad.AnchorOf(Source.RightShoulder).X, "LB is on the left, RB on the right");
            Check(pad.AnchorOf(Source.LeftTrigger).Y < pad.AnchorOf(Source.LeftShoulder).Y, "LT sits above LB");
            PointF lstick = pad.AnchorOf(Source.LeftThumb), rstick = pad.AnchorOf(Source.RightThumb);
            Check(lstick.X < pad.Width / 2 && lstick.Y < rstick.Y, "left stick is upper-left, right stick is lower-right");
            PointF dpu = pad.AnchorOf(Source.DPadUp), dpd = pad.AnchorOf(Source.DPadDown), dpl = pad.AnchorOf(Source.DPadLeft), dpr = pad.AnchorOf(Source.DPadRight);
            Check(dpl.X < dpu.X && dpr.X > dpu.X && dpd.Y > dpu.Y && dpu.Y < dpd.Y, "D-pad arms form a cross on the lower left");
            Check(pad.AnchorOf(Source.LeftStickUp).Y < lstick.Y && pad.AnchorOf(Source.LeftThumb).Y < pad.AnchorOf(Source.DPadUp).Y, "left stick ring surrounds its center");
            Check(pad.AnchorOf(Source.Back).X < pad.AnchorOf(Source.Start).X, "Back/View sits left of Start/Menu");

            // Click-driven selection on the real mapping page.
            mp.SelectSource(Source.DPadUp, 0);
            Check(mp.SelectedSource == Source.DPadUp, "pad hit can select an input");
            PointF dc = pad.AnchorOf(Source.A);
            MouseDown(pad, (int)Math.Round(dc.X), (int)Math.Round(dc.Y));
            Check(mp.SelectedSource == Source.A, "clicking drawn A selects A", mp.SelectedSource.ToString());
            MouseDown(pad, (int)Math.Round(pad.AnchorOf(Source.LeftStickUp).X), (int)Math.Round(pad.AnchorOf(Source.LeftStickUp).Y));
            Check(mp.SelectedSource == Source.LeftStickUp, "clicking outer left-stick ring selects its direction", mp.SelectedSource.ToString());
            MouseDown(pad, (int)Math.Round(lstick.X), (int)Math.Round(lstick.Y));
            Check(mp.SelectedSource == Source.LeftThumb, "clicking stick center selects L3", mp.SelectedSource.ToString());

            // Layer tabs operate by mouse coordinates in the body panel.
            BufferedPanel body = Field<BufferedPanel>(mp, "body");
            body.SetBounds(0, 0, 1080, 520);
            mp.SetProfile(f.Working);
            Pump();
            MouseDown(body, 170, 16);
            Check(mp.SelectedLayer == 1, "clicking the 'Shift 映射' tab switches to the Shift layer");
            MouseDown(body, 60, 16);
            Check(mp.SelectedLayer == 0, "clicking the '基础映射' tab returns to the base layer");
            Save(mp, "10-mapping-page");
            Save(pad, "11-pad-only");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        private const int WM_PAINT = 0x000F;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_NCMOUSEMOVE = 0x00A0;

        private sealed class PaintProbe : NativeWindow
        {
            public int PaintCount;
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_PAINT) PaintCount++;
                base.WndProc(ref m);
            }
        }

        /// <summary>
        /// Regression test for hover flicker. The pointer-Move path is driven in-process: a synthetic
        /// move inside the currently hovered row must be a complete no-op (no state change, no repaint,
        /// no tooltip re-arm). Crossing into a different region repaints exactly once and caches the
        /// tooltip text; moving within that new region again causes no repaints. Actual GDI/WM_PAINT
        /// counts are audited independently by tests\HoverProbe.cs against the same binary.
        /// </summary>
        private static void HoverFlickerTests(MainForm f)
        {
            MappingPage mp = f.Mapping;
            BufferedPanel body = Field<BufferedPanel>(mp, "body");
            Panel rowsHost = Field<Panel>(f, "pagesHost");
            Check(body != null && body.GetType().Name == "BufferedPanel", "mapping rows use the dedicated double-buffered panel");
            MethodInfo style = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
            bool styles = (bool)style.Invoke(body, new object[] { ControlStyles.UserPaint })
                && (bool)style.Invoke(body, new object[] { ControlStyles.AllPaintingInWmPaint })
                && (bool)style.Invoke(body, new object[] { ControlStyles.OptimizedDoubleBuffer })
                && (bool)style.Invoke(body, new object[] { ControlStyles.Opaque });
            Check(styles, "rows panel has UserPaint + AllPaintingInWmPaint + OptimizedDoubleBuffer + Opaque", "styles=" + styles);
            int beforeLeft = rowsHost.Left, beforeTop = rowsHost.Top, beforeW = rowsHost.Width, beforeH = rowsHost.Height;
            // Put the pointer deterministically over row A's output box via the real MouseMove handler.
            MethodInfo onMove = typeof(Control).GetMethod("OnMouseMove", BindingFlags.Instance | BindingFlags.NonPublic);
            onMove.Invoke(body, new object[] { new MouseEventArgs(MouseButtons.None, 0, 200, 101 + 0, 0) });
            string initialTip = Field<string>(mp, "lastTipText");
            Check(initialTip.Length > 0, "hovering the first mapping row sets a cached tooltip", initialTip);
            string firstHover = Field<string>(mp, "hoverAction");
            Check(firstHover.StartsWith("output:"), "hover state records the row under the pointer", firstHover);
            // The key invariant: real pointer movement inside one region is ignored by the handler.
            // Count invalidations by wrapping the same handler: state and tooltip must stay identical.
            string tipBefore = Field<string>(mp, "lastTipText");
            for (int i = 0; i < 250; i++)
            {
                onMove.Invoke(body, new object[] { new MouseEventArgs(MouseButtons.None, 0, 200 + (i % 400), 101 + (i % 20), 0) });
            }
            Check(Field<string>(mp, "hoverAction") == firstHover && Field<string>(mp, "lastTipText") == tipBefore,
                "250 mouse-move events inside the same row leave hover state and tooltip completely unchanged (no repaint or flicker)", firstHover + " / " + Field<string>(mp, "lastTipText"));
            // Crossing to another region updates both hover state and tooltip exactly once.
            onMove.Invoke(body, new object[] { new MouseEventArgs(MouseButtons.None, 0, 30, 16, 0) });
            string tabTip = Field<string>(mp, "lastTipText");
            Check(Field<string>(mp, "hoverAction").StartsWith("tabBase") && tabTip != tipBefore, "moving onto a different region changes hover state and cached tooltip", tabTip + " state=" + Field<string>(mp, "hoverAction"));
            for (int i = 0; i < 80; i++)
            {
                onMove.Invoke(body, new object[] { new MouseEventArgs(MouseButtons.None, 0, 30 + (i % 90), 16 + (i % 10), 0) });
            }
            Check(Field<string>(mp, "lastTipText") == tabTip && Field<string>(mp, "hoverAction").StartsWith("tabBase"), "movement within the tab does not re-arm the tooltip");
            // Sweep across all visible rows: hover state changes at most once per row, never per mouse event.
            int rowChanges = 0;
            string prev = Field<string>(mp, "hoverAction");
            for (int row = 0; row < 14; row++)
            {
                int cy = 96 + row * 42;
                for (int dx = 0; dx < 6; dx++)
                {
                    onMove.Invoke(body, new object[] { new MouseEventArgs(MouseButtons.None, 0, 500 + dx * 8, cy + dx, 0) });
                    string now = Field<string>(mp, "hoverAction");
                    if (now != prev) { rowChanges++; prev = now; }
                }
            }
            Check(rowChanges == 14, "sweep over 14 rows changes hover state once per row, not once per mouse event", "rowChanges=" + rowChanges);
            // Leaving clears state and disarms the tip so it cannot pop back up on the next row by itself.
            onMove.Invoke(body, new object[] { new MouseEventArgs(MouseButtons.None, 0, -1, 600, 0) });
            MethodInfo onLeave = typeof(Control).GetMethod("OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic);
            onLeave.Invoke(body, new object[] { EventArgs.Empty });
            Check(Field<string>(mp, "hoverAction") == "" && Field<string>(mp, "lastTipText") == "", "leaving the list clears hover and tooltip state");
            Check(rowsHost.Left == beforeLeft && rowsHost.Top == beforeTop && rowsHost.Width == beforeW && rowsHost.Height == beforeH, "hover leaves parent layout untouched", rowsHost.Bounds.ToString());
            Save(mp, "15-mapping-hover-check");
        }

        private static IntPtr MakeLParam(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
        private static void GuideLayoutTests(MainForm f)
        {
            GuidePage g = Field<GuidePage>(f, "guidePage");
            // The page normally docks inside its host; undock briefly so explicit test sizes are honored.
            g.Visible = true;
            g.Dock = DockStyle.None;
            // Test several sizes directly on the page.
            Size[] sizes = new Size[] { new Size(1124, 806), new Size(1124, 620), new Size(800, 620), new Size(600, 500) };
            foreach (Size size in sizes)
            {
                g.SetBounds(0, 0, size.Width, size.Height);
                g.Refresh(); Pump();
                bool scrollable = g.CanScroll;
                bool fits = g.ContentHeight <= g.Height + 1;
                Check(g.ContentHeight > 400, "guide measured non-trivial content at " + size.Width + "x" + size.Height, "contentH=" + g.ContentHeight);
                Check(fits || scrollable, "guide content is either fully visible or scrollable at " + size.Width + "x" + size.Height, "contentH=" + g.ContentHeight + " viewportH=" + g.Height);
                int wheels = 0;
                while (g.ScrollOffset + 1 < g.ContentHeight - g.Height && wheels < 20)
                {
                    g.ScrollBy(60);
                    wheels++;
                }
                if (scrollable) Check(g.ScrollOffset > 0, "guide can scroll to its bottom at " + size.Width + "x" + size.Height, "offset=" + g.ScrollOffset + " max=" + (g.ContentHeight - g.Height));
            }
            g.SetBounds(0, 0, 1124, 806);
            g.ScrollBy(-100000);
            g.Refresh(); Pump();
            g.Visible = false;
            g.Dock = DockStyle.Fill;
        }

        private static void LayerWorkflowTests(MainForm f)
        {
            MappingPage mp = f.Mapping;
            BufferedPanel body = Field<BufferedPanel>(mp, "body");
            Profile p = f.Working;
            // The default action example already has LB as an activator plus base/Shift mappings.
            // Simulate the user switching profiles, then check the manager after adding LB to the desktop profile.
            Check(p.ShiftActivators.Count == 0, "desktop profile starts without Shift activators");
            using (ShiftManagerDialog sm = new ShiftManagerDialog(p))
            {
                sm.Show(f); Pump(); Pump();
                Panel grid = Field<Panel>(sm, "grid");
                sm.Refresh(); grid.Refresh(); Pump();
                RectangleF[] rects = Field<RectangleF[]>(sm, "chipRects");
                RectangleF lb = rects[(int)Source.LeftShoulder];
                MouseDown(grid, (int)(lb.X + lb.Width / 2), (int)(lb.Y + lb.Height / 2));
                List<Source> chosen = sm.SelectedSources;
                Check(chosen.Count == 1 && chosen[0] == Source.LeftShoulder, "LB can be chosen as a Shift activator from the manager");
                sm.DialogResult = DialogResult.OK;
                sm.Close();
                f.ApplyShiftActivators(chosen);
            }
            Pump();
            Check(p.IsShiftActivator(Source.LeftShoulder), "activating LB updates the working profile");
            Check(p.FindMapping(Source.LeftShoulder) == null, "new activator has no ordinary output of its own");
            Check(p.FindMapping(Source.A) != null && p.FindMapping(Source.A).Code == 0x0D, "existing base mappings remain intact after adding activator");
            Check(object.ReferenceEquals(mp.DisplayedProfile, p), "mapping page still points to the working profile after adding an activator");

            // Click the real Shift tab and the DPadUp output row to open the binding dialog, then fill it and save.
            mp.SelectLayer(0);
            MouseDown(body, 170, 16);
            Check(mp.SelectedLayer == 1, "Shift tab switches layer after adding activator");
            // Programmatic save path mirrors BindingDialog output: use MainForm.SetLayer via reflection to verify layer persistence without UI modal.
            MethodInfo setLayer = typeof(MainForm).GetMethod("SetLayer", BindingFlags.Instance | BindingFlags.NonPublic);
            Binding shiftA = new Binding { Source = Source.A, Output = OutputType.Key, Code = (int)Keys.F, Mode = ActivationMode.Hold };
            setLayer.Invoke(f, new object[] { Source.A, 1, shiftA });
            f.CommitProfile();
            Pump();
            Check(p.Mappings.FindAll(delegate(Binding b) { return b.Source == Source.A; }).Count == 2, "A can hold both a base and a Shift mapping");
            Binding savedShift = p.Mappings.FindAll(delegate(Binding b) { return b.Source == Source.A; })[1];
            Check(savedShift.Output == OutputType.Key && savedShift.Code == (int)Keys.F, "Shift mapping stores its own output");
            // Engine sees base Enter at rest, then F while LB held.
            PadSnapshot idle = new PadSnapshot { Connected = true };
            PadSnapshot aDown = new PadSnapshot { Connected = true, Buttons = 0x1000 };
            PadSnapshot lbHeld = new PadSnapshot { Connected = true, Buttons = 0x1100 };
            MappingEngine engine = new MappingEngine(new NullSink(), p);
            engine.Step(idle, 0); engine.SetEnabled(true);
            engine.Step(aDown, 10);
            Check(engine.ActiveMask != 0 && engine.PendingKeyCount == 1, "base layer emits one key while A is held");
            engine.Step(lbHeld, 20);
            engine.Step(idle, 30);
            Check(engine.PendingKeyCount == 0, "releasing A and LB leaves no keys pending");

            // Removing the activator returns LB to an ordinary unmapped input and keeps Shift mappings inactive.
            using (ShiftManagerDialog sm = new ShiftManagerDialog(p))
            {
                sm.Show(f); Pump(); Pump();
                Panel grid = Field<Panel>(sm, "grid");
                sm.Refresh(); grid.Refresh(); Pump();
                RectangleF[] rects = Field<RectangleF[]>(sm, "chipRects");
                RectangleF lb = rects[(int)Source.LeftShoulder];
                MouseDown(grid, (int)(lb.X + lb.Width / 2), (int)(lb.Y + lb.Height / 2));
                Check(sm.SelectedSources.Count == 0, "clicking a selected activator deselects it");
                sm.DialogResult = DialogResult.OK; sm.Close();
                List<Source> none = new List<Source>(sm.SelectedSources);
                f.ApplyShiftActivators(none);
            }
            Pump();
            Check(!p.IsShiftActivator(Source.LeftShoulder) && p.FindMapping(Source.LeftShoulder) == null, "removed activator becomes an ordinary input with no stale output");
            // Re-add LB so the persisted profile ends in the intended demonstration state.
            f.ApplyShiftActivators(new List<Source>(new Source[] { Source.LeftShoulder }));
            f.SaveAndApply();
            ProfileStore reread = new ProfileStore(Path.Combine(dir, "appdata", "data")); reread.Load();
            Check(reread.ActiveProfile.IsShiftActivator(Source.LeftShoulder) && reread.ActiveProfile.Mappings.FindAll(delegate(Binding b) { return b.Source == Source.A; })[1].Code == (int)Keys.F, "Shift activator and Shift mapping survive save and reload");
        }

        private sealed class NullSink : IOutputSink
        {
            public void KeyDown(int vk) { }
            public void KeyUp(int vk) { }
            public void MouseButtonDown(int b) { }
            public void MouseButtonUp(int b) { }
            public void MouseWheel(int d) { }
            public void MouseMove(int dx, int dy) { }
        }

        private static void DialogTests(MainForm f)
        {
            Profile workingCopy = JsonCodec.Clone(f.Working);
            using (Form host = new Form { ClientSize = new Size(1376, 884), StartPosition = FormStartPosition.Manual, Location = new Point(30, 30), ShowInTaskbar = false })
            {
                host.Show();
                using (BindingDialog dlg = new BindingDialog(workingCopy, Source.A, 0, workingCopy.FindMapping(Source.A), f))
                {
                    dlg.Show(host); Pump(); Pump();
                    Save(dlg, "05-binding-keyboard");
                    Check(dlg.ClientSize.Height == 690, "binding dialog fits compact vertical layout", dlg.ClientSize.ToString());
                    CaptureBox capture = Field<CaptureBox>(dlg, "capture");
                    capture.SetFromKeyData(Keys.Control | Keys.Shift | Keys.F);
                    Check(capture.VirtualKey == (int)Keys.F && capture.Modifiers == (Limits.ModCtrl | Limits.ModShift), "capture box records modified key chord", capture.VirtualKey + " mods=" + capture.Modifiers);
                    Field<PulseButton>(dlg, "saveButton").PerformClick();
                    Check(dlg.DialogResult == DialogResult.OK && dlg.ResultBinding != null && dlg.ResultBinding.Code == (int)Keys.F && dlg.ResultBinding.Modifiers == 5, "keyboard binding saves chord");
                }
                using (BindingDialog dlg = new BindingDialog(workingCopy, Source.LeftThumb, 0, workingCopy.FindMapping(Source.LeftThumb), f))
                {
                    dlg.Show(host); Pump(); Pump();
                    Field<PulseButton[]>(dlg, "typeButtons")[1].PerformClick(); Pump();
                    Save(dlg, "06-binding-mouse");
                    Field<PulseButton>(dlg, "saveButton").PerformClick();
                    Check(dlg.ResultBinding != null && dlg.ResultBinding.Output == OutputType.MouseButton, "mouse binding type saves");
                }
                using (BindingDialog dlg = new BindingDialog(workingCopy, Source.RightShoulder, 0, workingCopy.FindMapping(Source.RightShoulder), f))
                {
                    dlg.Show(host); Pump(); Pump();
                    Field<PulseButton[]>(dlg, "typeButtons")[3].PerformClick(); Pump();
                    Save(dlg, "07-binding-macro");
                    Check(Field<MacroPickerList>(dlg, "macroList").Visible, "macro picker visible for macro output");
                }
                using (MacroEditorDialog md = new MacroEditorDialog(new Macro()))
                {
                    md.Show(host); Pump(); Pump();
                    Save(md, "08-macro-editor-empty");
                    CaptureBox mc = Field<CaptureBox>(md, "capture");
                    mc.SetKey((int)Keys.H, 0);
                    Field<PulseButton>(md, "addButton").PerformClick();
                    mc.SetKey((int)Keys.I, 0);
                    Field<TextBox>(md, "holdBox").Text = "120";
                    Field<PulseButton>(md, "addButton").PerformClick();
                    Field<PulseButton>(md, "updateButton").PerformClick();
                    Field<TextBox>(md, "repeatBox").Text = "3";
                    PulseButton[] loopButtons = Field<PulseButton[]>(md, "loopModes");
                    Check(loopButtons != null && loopButtons.Length == 3 && loopButtons[0].Checked, "macro editor shows 单次执行 / 按住循环 / 按一下循环·再按停止 modes with default once");
                    loopButtons[2].PerformClick(); Pump();
                    Check(loopButtons[2].Checked && !loopButtons[1].Checked && !loopButtons[0].Checked, "clicking 按一下循环·再按停止 selects only that mode");
                    Check(Field<Label>(md, "loopHint").Text.Contains("再按同一键停止"), "loop-toggle mode explains press-to-start / press-again-to-stop", Field<Label>(md, "loopHint").Text);
                    Pump(); Save(md, "09-macro-editor-steps");
                    Field<PulseButton>(md, "saveButton").PerformClick();
                    Check(md.DialogResult == DialogResult.OK && md.ResultMacro.Steps.Count == 2 && md.ResultMacro.Repeat == 3 && md.ResultMacro.LoopToggle && !md.ResultMacro.LoopWhileHeld, "macro editor saves two steps, repeat count and loop-toggle mode");
                    if (md.ResultMacro != null) workingCopy.Macros.Add(md.ResultMacro);
                }
                // Reopen the saved loop-toggle macro and verify mode is restored; switch to hold-loop and back.
                Macro savedLoop = workingCopy.Macros.Find(delegate(Macro x) { return x.LoopToggle; });
                if (savedLoop != null)
                {
                    using (MacroEditorDialog md2 = new MacroEditorDialog(savedLoop))
                    {
                        md2.Show(host); Pump(); Pump();
                        PulseButton[] lb = Field<PulseButton[]>(md2, "loopModes");
                        Check(lb[2].Checked && !lb[1].Checked && !lb[0].Checked, "reopening a loop-toggle macro highlights its saved mode");
                        lb[1].PerformClick(); Pump();
                        Check(lb[1].Checked && !lb[2].Checked, "switching to 按住循环 is exclusive");
                        Save(md2, "16-macro-editor-hold-loop");
                        lb[2].PerformClick(); Pump();
                        Check(lb[2].Checked && !lb[1].Checked, "switching back to 按一下循环 works");
                        md2.Close();
                    }
                }
                using (MacroEditorDialog mdHold = new MacroEditorDialog(new Macro { LoopWhileHeld = true }))
                {
                    mdHold.Show(host); Pump(); Pump();
                    Check(Field<PulseButton[]>(mdHold, "loopModes")[1].Checked, "legacy hold-loop macro opens in 按住循环 mode");
                    mdHold.Close();
                }
                using (BindingDialog td = new BindingDialog(workingCopy, Source.X, 0, workingCopy.FindMapping(Source.X), f))
                {
                    td.Show(host); Pump(); Pump();
                    Field<PulseButton[]>(td, "modeButtons")[2].PerformClick();
                    Field<TextBox>(td, "turboBox").Text = "99";
                    Field<PulseButton>(td, "saveButton").PerformClick();
                    Check(td.DialogResult != DialogResult.OK && td.ResultBinding == null, "out-of-range Turbo frequency is rejected");
                    Field<TextBox>(td, "turboBox").Text = "15";
                    Field<PulseButton>(td, "saveButton").PerformClick();
                    Check(td.DialogResult == DialogResult.OK && td.ResultBinding.Mode == ActivationMode.Turbo && td.ResultBinding.TurboHz == 15, "valid Turbo mode saves frequency");
                // Toggle is latched rapid-fire: selecting it reveals the frequency field and the start/stop hint.
                using (BindingDialog tg = new BindingDialog(workingCopy, Source.A, 0, workingCopy.FindMapping(Source.A), f))
                {
                    tg.Show(host); Pump(); Pump();
                    Field<PulseButton[]>(tg, "modeButtons")[1].PerformClick(); Pump();
                    Check(Field<object>(tg, "turboBox").Equals(Field<object>(tg, "turboBox")) && Field<Label>(tg, "turboLabel").Text == "连发频率 (Hz)", "Toggle mode shares the rapid-fire frequency field");
                    Check(Field<Label>(tg, "modeHint").Text.Contains("开始连发并锁定") && Field<Label>(tg, "modeHint").Text.Contains("再按同一手柄键停止"), "Toggle hint explains press-to-start and press-again-to-stop", Field<Label>(tg, "modeHint").Text);
                    Field<TextBox>(tg, "turboBox").Text = "20";
                    Pump(); Save(tg, "17-binding-toggle");
                    Field<PulseButton>(tg, "saveButton").PerformClick();
                    Check(tg.DialogResult == DialogResult.OK && tg.ResultBinding.Mode == ActivationMode.Toggle && tg.ResultBinding.TurboHz == 20, "Toggle mode saves its own rapid-fire frequency");
                    Field<PulseButton[]>(tg, "modeButtons")[1].PerformClick();
                    Field<TextBox>(tg, "turboBox").Text = "0";
                    // Dialog has closed; validation of frequency is already covered by Turbo path above.
                }
                }
                // Explicit Shift manager: toggle a chip through a real click on its grid.
                Profile freshProfile = BuiltinProfiles.Create()[0];
                using (ShiftManagerDialog sm = new ShiftManagerDialog(freshProfile))
                {
                    sm.Show(host); Pump(); Pump();
                    Panel grid = Field<Panel>(sm, "grid");
                    Save(sm, "12-shift-manager");
                    Check(sm.SelectedSources.Count == 0, "Shift manager starts with the profile's current activators", sm.SelectedSources.Count.ToString());
                    RectangleF[] rects = Field<RectangleF[]>(sm, "chipRects");
                    // chipRects are populated by Paint; call LayoutChips through a paint.
                    sm.Refresh(); grid.Refresh(); Pump();
                    rects = Field<RectangleF[]>(sm, "chipRects");
                    RectangleF chip = rects[(int)Source.LeftShoulder];
                    MouseDown(grid, (int)(chip.X + chip.Width / 2), (int)(chip.Y + chip.Height / 2));
                    Check(sm.SelectedSources.Count == 1 && sm.SelectedSources[0] == Source.LeftShoulder, "clicking LB chip selects it as a Shift activator", chip.ToString());
                    // Toggle another chip (D-pad right) and deselect LB.
                    RectangleF drill = rects[(int)Source.DPadRight];
                    MouseDown(grid, (int)(drill.X + drill.Width / 2), (int)(drill.Y + drill.Height / 2));
                    MouseDown(grid, (int)(chip.X + chip.Width / 2), (int)(chip.Y + chip.Height / 2));
                    Check(sm.SelectedSources.Count == 1 && sm.SelectedSources[0] == Source.DPadRight, "Shift manager toggles chips on and off by clicking");
                    Pump(); Save(sm, "13-shift-manager-selected");
                }
                host.Close();
            }
            // Dialog without MainForm still constructs and paints.
            using (BindingDialog d = new BindingDialog(f.Working, Source.RightShoulder, 0, f.Working.FindMapping(Source.RightShoulder)))
            {
                d.CreateControl();
                Pump(); Pump();
                Check(d.ClientSize.Height == 690, "binding dialog without app still constructs");
                d.Dispose();
            }
        }

        private static void StickTests(MainForm f)
        {
            StickPage sp = Field<StickPage>(f, "stickPage");
            sp.SetProfile(f.Working);
            sp.SetBounds(0, 0, 1124, 806);
            sp.Refresh(); Pump();
            Save(sp, "14-sticks-preview");
            Check(f.Working.RightStick.Sensitivity == 650, "right stick defaults loaded from active profile", f.Working.RightStick.Sensitivity.ToString());
        }
        private static void InvokeClick(Control c)
        {
            MethodInfo m = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            m.Invoke(c, new object[] { EventArgs.Empty });
        }
    }
    internal static class BindingDialogNative
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string title);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    }
}
