using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PulsePad
{
    /// <summary>
    /// Interactive Xbox-style controller preview. The artwork is laid out on a fixed 720x300
    /// logical canvas and scaled uniformly into the available card area, so hit zones always
    /// match what is drawn at any window size.
    /// </summary>
    public sealed class PadVisual : Control
    {
        private sealed class Zone
        {
            public RectangleF Bounds;
            public Source[] Sources;
            public string Caption;
            public string Kind;
            public float Cx, Cy, Radius;
        }

        private const float DesignW = 720f, DesignH = 300f;
        private const float ArtPadTop = 72f;
        private readonly List<Zone> zones = new List<Zone>();
        private uint activeMask;
        private uint packet;
        private Source selected = Source.A;
        private bool connected;
        private bool hover;
        private PadSnapshot latest = new PadSnapshot();
        private Profile profile;
        private float scale = 1f, artX, artY;
        private readonly Font labelFont = Theme.Ui(8.25f, FontStyle.Bold);
        private readonly Font buttonFont = Theme.Ui(10.5f, FontStyle.Bold);
        private readonly Font titleFont = Theme.Ui(12.5f, FontStyle.Bold);
        private readonly Font smallFont = Theme.Ui(8.5f);
        private readonly Font hintFont = Theme.Ui(8.25f);
        private readonly ToolTip tip = new ToolTip();

        public event EventHandler<Source> SourceClicked;
        public uint ActiveMask { get { return activeMask; } }
        public Source SelectedSource { get { return selected; } }
        public bool Connected { get { return connected; } }
        public float ArtScale { get { return scale; } }

        public PadVisual(Profile profile)
        {
            this.profile = profile;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            Font = Theme.Ui(9f);
            TabStop = false;
            tip.InitialDelay = 350; tip.AutoPopDelay = 8000;
            tip.SetToolTip(this, "点击手柄按键选择输入。绿色高亮表示手柄当前按下。摇杆中心点击为 L3 / R3，外圈四向为摇杆方向；中央圆点为装饰。");
        }

        public void SetSelected(Source s) { selected = s; Invalidate(); }
        public void SetProfile(Profile p) { profile = p; Invalidate(); }

        public void SetLiveState(PadSnapshot snapshot, bool isConnected)
        {
            if (!isConnected || snapshot == null)
            {
                if (connected || activeMask != 0 || latest.Connected)
                {
                    connected = false; activeMask = 0; packet = 0; latest = new PadSnapshot(); Invalidate();
                }
                return;
            }
            uint newMask = ComputeMask(snapshot, profile);
            if (newMask != activeMask || snapshot.Packet != packet || !connected)
            {
                connected = true; activeMask = newMask; packet = snapshot.Packet; latest = snapshot; Invalidate();
            }
        }

        private static uint ComputeMask(PadSnapshot p, Profile profile)
        {
            uint mask = 0;
            if ((p.Buttons & 0x1000) != 0) mask |= 1u << (int)Source.A;
            if ((p.Buttons & 0x2000) != 0) mask |= 1u << (int)Source.B;
            if ((p.Buttons & 0x4000) != 0) mask |= 1u << (int)Source.X;
            if ((p.Buttons & 0x8000) != 0) mask |= 1u << (int)Source.Y;
            if ((p.Buttons & 0x0100) != 0) mask |= 1u << (int)Source.LeftShoulder;
            if ((p.Buttons & 0x0200) != 0) mask |= 1u << (int)Source.RightShoulder;
            if ((p.Buttons & 0x0020) != 0) mask |= 1u << (int)Source.Back;
            if ((p.Buttons & 0x0010) != 0) mask |= 1u << (int)Source.Start;
            if ((p.Buttons & 0x0040) != 0) mask |= 1u << (int)Source.LeftThumb;
            if ((p.Buttons & 0x0080) != 0) mask |= 1u << (int)Source.RightThumb;
            if ((p.Buttons & 0x0001) != 0) mask |= 1u << (int)Source.DPadUp;
            if ((p.Buttons & 0x0002) != 0) mask |= 1u << (int)Source.DPadDown;
            if ((p.Buttons & 0x0004) != 0) mask |= 1u << (int)Source.DPadLeft;
            if ((p.Buttons & 0x0008) != 0) mask |= 1u << (int)Source.DPadRight;
            int trig = (profile.TriggerPercent * 255 + 50) / 100;
            int dir = (profile.DirectionPercent * 32767 + 50) / 100;
            if (p.LeftTrigger >= trig) mask |= 1u << (int)Source.LeftTrigger;
            if (p.RightTrigger >= trig) mask |= 1u << (int)Source.RightTrigger;
            if (p.LeftY >= dir) mask |= 1u << (int)Source.LeftStickUp;
            if (-p.LeftY >= dir) mask |= 1u << (int)Source.LeftStickDown;
            if (-p.LeftX >= dir) mask |= 1u << (int)Source.LeftStickLeft;
            if (p.LeftX >= dir) mask |= 1u << (int)Source.LeftStickRight;
            if (p.RightY >= dir) mask |= 1u << (int)Source.RightStickUp;
            if (-p.RightY >= dir) mask |= 1u << (int)Source.RightStickDown;
            if (-p.RightX >= dir) mask |= 1u << (int)Source.RightStickLeft;
            if (p.RightX >= dir) mask |= 1u << (int)Source.RightStickRight;
            return mask;
        }

        private RectangleF CardRect { get { return new RectangleF(22, 14, Width - 44, Height - 28); } }
        private RectangleF A(float x, float y, float w, float h) { return new RectangleF(artX + x * scale, artY + y * scale, w * scale, h * scale); }
        private PointF P(float x, float y) { return new PointF(artX + x * scale, artY + y * scale); }
        private float F(float v) { return v * scale; }

        private void UpdateArtTransform()
        {
            RectangleF card = CardRect;
            float availW = Math.Max(50f, card.Width - 36f);
            float availH = Math.Max(50f, card.Height - ArtPadTop - 10f);
            scale = Math.Min(availW / DesignW, availH / DesignH);
            if (scale < 0.1f) scale = 0.1f;
            float drawW = DesignW * scale, drawH = DesignH * scale;
            artX = card.X + (card.Width - drawW) / 2f;
            artY = card.Y + ArtPadTop + (card.Height - ArtPadTop - drawH) / 2f;
            RebuildZones();
        }

        private Zone AddZone(string kind, string caption, float cx, float cy, float radius, params Source[] sources)
        {
            Zone z = new Zone { Kind = kind, Caption = caption, Cx = cx, Cy = cy, Radius = radius, Sources = sources };
            z.Bounds = A(cx - radius, cy - radius, radius * 2, radius * 2);
            zones.Add(z);
            return z;
        }

        private void RebuildZones()
        {
            zones.Clear();
            // ABXY on the upper right (Y top, X left, B right, A bottom).
            AddZone("button", "Y", 526, 106, 18, Source.Y);
            AddZone("button", "X", 488, 143, 18, Source.X);
            AddZone("button", "B", 564, 143, 18, Source.B);
            AddZone("button", "A", 526, 180, 18, Source.A);
            // Shoulder and trigger zones.
            AddZone("trigger", "LT", 188, 29, 44, Source.LeftTrigger).Bounds = A(144, 8, 88, 40);
            AddZone("trigger", "RT", 532, 29, 44, Source.RightTrigger).Bounds = A(488, 8, 88, 40);
            AddZone("bumper", "LB", 190, 58, 50, Source.LeftShoulder).Bounds = A(140, 44, 100, 28);
            AddZone("bumper", "RB", 530, 58, 50, Source.RightShoulder).Bounds = A(480, 44, 100, 28);
            // Small menu buttons either side of the center.
            AddZone("menu", "Back", 318, 143, 14, Source.Back).Bounds = A(302, 132, 32, 22);
            AddZone("menu", "Start", 402, 143, 14, Source.Start).Bounds = A(386, 132, 32, 22);
            // Solid D-pad arms on the lower left.
            Zone up = AddZone("dpad", "", 181, 208, 34, Source.DPadUp); up.Bounds = A(168, 174, 26, 32);
            Zone down = AddZone("dpad", "", 181, 208, 34, Source.DPadDown); down.Bounds = A(168, 210, 26, 32);
            Zone left = AddZone("dpad", "", 181, 208, 34, Source.DPadLeft); left.Bounds = A(147, 195, 32, 26);
            Zone right = AddZone("dpad", "", 181, 208, 34, Source.DPadRight); right.Bounds = A(183, 195, 32, 26);
            // Analog sticks: thumb click in the center, directions on the surrounding ring.
            AddZone("stick", "L", 226, 122, 35, Source.LeftThumb, Source.LeftStickUp, Source.LeftStickDown, Source.LeftStickLeft, Source.LeftStickRight);
            AddZone("stick", "R", 430, 193, 32, Source.RightThumb, Source.RightStickUp, Source.RightStickDown, Source.RightStickLeft, Source.RightStickRight);
        }

        private Zone ZoneAt(PointF p)
        {
            foreach (Zone z in zones)
            {
                RectangleF b = z.Bounds;
                if (z.Kind == "dpad") b.Inflate(1.5f, 1.5f);
                if (b.Contains(p)) return z;
            }
            return null;
        }

        /// <summary>Hit-tests a point in control coordinates. Exposed for automated layout verification.</summary>
        public Source? HitAt(Point p)
        {
            UpdateArtTransform();
            return HitSource(ZoneAt(p), p);
        }

        /// <summary>Returns the visual center of an input in control coordinates.</summary>
        public PointF AnchorOf(Source source)
        {
            UpdateArtTransform();
            foreach (Zone z in zones)
            {
                if (z.Kind == "button" || z.Kind == "trigger" || z.Kind == "bumper" || z.Kind == "menu")
                {
                    if (z.Sources[0] == source) return new PointF(z.Bounds.X + z.Bounds.Width / 2f, z.Bounds.Y + z.Bounds.Height / 2f);
                }
                else if (z.Kind == "dpad")
                {
                    if (z.Sources[0] == source) return new PointF(z.Bounds.X + z.Bounds.Width / 2f, z.Bounds.Y + z.Bounds.Height / 2f);
                }
                else if (z.Kind == "stick" && z.Sources[0] != source)
                {
                    bool belongs = false;
                    foreach (Source candidate in z.Sources) if (candidate == source) belongs = true;
                    if (!belongs) continue;
                    float bx = z.Cx, by = z.Cy;
                    float rr = z.Radius * 0.8f;
                    Source want = Source.None;
                    switch (source)
                    {
                        case Source.LeftStickUp: case Source.RightStickUp: want = z.Sources[1]; break;
                        case Source.LeftStickDown: case Source.RightStickDown: want = z.Sources[2]; break;
                        case Source.LeftStickLeft: case Source.RightStickLeft: want = z.Sources[3]; break;
                        case Source.LeftStickRight: case Source.RightStickRight: want = z.Sources[4]; break;
                    }
                    if (want == Source.None) continue;
                    if (want == z.Sources[1]) by -= rr;
                    else if (want == z.Sources[2]) by += rr;
                    else if (want == z.Sources[3]) bx -= rr;
                    else bx += rr;
                    return P(bx, by);
                }
                else if (z.Kind == "stick" && z.Sources[0] == source)
                {
                    return P(z.Cx, z.Cy);
                }
            }
            return PointF.Empty;
        }

        private Source? HitSource(Zone z, PointF p)
        {
            if (z == null) return null;
            if (z.Kind == "dpad")
            {
                // The very center of the cross is not a separate input; pick the nearest arm.
                float dx = p.X - (z.Bounds.X + z.Bounds.Width / 2f);
                float dy = p.Y - (z.Bounds.Y + z.Bounds.Height / 2f);
                if (Math.Abs(dx) < 4 * scale && Math.Abs(dy) < 4 * scale) return z.Sources[0];
                if (Math.Abs(dx) >= Math.Abs(dy)) return dx < 0 ? Source.DPadLeft : Source.DPadRight;
                return dy < 0 ? Source.DPadUp : Source.DPadDown;
            }
            if (z.Kind != "stick") return z.Sources[0];
            float lx = (p.X - artX) / scale - z.Cx;
            float ly = (p.Y - artY) / scale - z.Cy;
            double dist = Math.Sqrt(lx * lx + ly * ly);
            if (dist <= z.Radius * 0.44) return z.Sources[0]; // L3 / R3
            if (Math.Abs(lx) >= Math.Abs(ly)) return lx < 0 ? z.Sources[3] : z.Sources[4];
            return ly < 0 ? z.Sources[1] : z.Sources[2];
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Zone z = ZoneAt(e.Location);
            bool nowHover = z != null;
            if (nowHover != hover) { hover = nowHover; Invalidate(); }
            Cursor = nowHover ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { if (hover) { hover = false; Invalidate(); } Cursor = Cursors.Default; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Zone z = ZoneAt(e.Location);
                Source? s = HitSource(z, e.Location);
                if (s.HasValue && SourceClicked != null) SourceClicked(this, s.Value);
            }
            base.OnMouseDown(e);
        }

        private bool Active(Source s) { return (activeMask & (1u << (int)s)) != 0; }
        private bool Selected(Source s) { return selected == s; }

        private static Color ButtonTone(Source s)
        {
            switch (s)
            {
                case Source.A: return Theme.Hex("#6FE6A7");
                case Source.B: return Theme.Hex("#FF8794");
                case Source.X: return Theme.Hex("#79B8FF");
                case Source.Y: return Theme.Hex("#FFD17A");
                default: return Theme.Accent;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.HighQuality(g);
            UpdateArtTransform();
            RectangleF card = CardRect;

            using (LinearGradientBrush bg = new LinearGradientBrush(card, Theme.Hex("#14212C"), Theme.Hex("#0F1821"), 90f))
            using (GraphicsPath p = Theme.Round(card, 14))
            {
                g.FillPath(bg, p);
                Region old = g.Clip;
                g.SetClip(p);
                using (GraphicsPath glow = new GraphicsPath())
                {
                    float gx = card.X + card.Width / 2f, gy = card.Y + card.Height * 0.56f;
                    glow.AddEllipse(gx - 300 * scale, gy - 150 * scale, 600 * scale, 300 * scale);
                    using (PathGradientBrush pb = new PathGradientBrush(glow))
                    {
                        pb.CenterColor = Color.FromArgb(26, 71, 227, 186);
                        pb.SurroundColors = new Color[] { Color.FromArgb(0, 71, 227, 186) };
                        g.FillPath(pb, glow);
                    }
                }
                g.Clip = old;
            }
            Theme.DrawRound(g, Theme.StrokeSoft, card, 14);

            // Card heading (kept inside the card so it can never collide with the window header).
            Theme.Text(g, "手柄按键映射", titleFont, Theme.TextColor, card.X + 22, card.Y + 13);
            Theme.Text(g, "点击手柄按键选择输入；摇杆中心为 L3 / R3，外圈为方向。", smallFont, Theme.Muted, card.X + 23, card.Y + 41);
            string hint = hover ? "点击选中输入" : "实时预览";
            SizeF hs = g.MeasureString(hint, hintFont);
            float hx = card.Right - hs.Width - 22;
            Theme.Text(g, hint, hintFont, hover ? Theme.Accent : Theme.Faint, hx, card.Y + 27);
            using (SolidBrush dot = new SolidBrush(connected ? Theme.Green : Theme.Faint))
                g.FillEllipse(dot, hx - 13, card.Y + 33, 5, 5);

            // Triggers sit behind the bumpers and main shell.
            foreach (Zone z in zones)
                if (z.Kind == "trigger") DrawShellButton(g, z, true);

            DrawBody(g);

            foreach (Zone z in zones)
            {
                if (z.Kind == "bumper") DrawShellButton(g, z, false);
                else if (z.Kind == "menu") DrawMenuButton(g, z);
            }

            DrawDPad(g);
            DrawStick(g, "L", 226, 122, 35, 25, true);
            DrawStick(g, "R", 430, 193, 32, 23, false);

            // Decorative center guide button (XInput does not expose the Guide button).
            PointF gp = P(360, 96);
            float gr = F(14);
            using (SolidBrush b = new SolidBrush(Theme.Hex("#172733"))) g.FillEllipse(b, gp.X - gr, gp.Y - gr, gr * 2, gr * 2);
            using (Pen pen = new Pen(Theme.Hex("#3C5668"), Math.Max(1f, F(1.1f)))) g.DrawEllipse(pen, gp.X - gr, gp.Y - gr, gr * 2, gr * 2);
            using (Pen pen = new Pen(Theme.Hex("#6B889A"), Math.Max(1.2f, F(1.5f))))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawLine(pen, gp.X - gr * 0.42f, gp.Y - gr * 0.42f, gp.X + gr * 0.42f, gp.Y + gr * 0.42f);
                g.DrawLine(pen, gp.X + gr * 0.42f, gp.Y - gr * 0.42f, gp.X - gr * 0.42f, gp.Y + gr * 0.42f);
            }

            // Face buttons.
            foreach (Zone z in zones)
            {
                if (z.Kind != "button") continue;
                Source s = z.Sources[0];
                Color tone = ButtonTone(s);
                bool act = Active(s), sel = Selected(s);
                Color fill = act ? tone : sel ? Theme.Alpha(tone, 40) : Theme.Hex("#172733");
                Color border = act ? tone : sel ? tone : Theme.Alpha(tone, 140);
                Color ink = act ? Theme.Hex("#07161D") : tone;
                Theme.FillRound(g, fill, z.Bounds, z.Bounds.Width / 2f);
                Theme.DrawRound(g, border, z.Bounds, z.Bounds.Width / 2f, sel || act ? F(1.8f) : F(1.1f));
                if (sel && !act) Theme.DrawRound(g, Theme.Alpha(tone, 90), RectangleF.Inflate(z.Bounds, F(2.5f), F(2.5f)), (z.Bounds.Width + F(5f)) / 2f, F(1.2f));
                StringFormat f = Theme.Align(ContentAlignment.MiddleCenter);
                Theme.Text(g, z.Caption, buttonFont, ink, z.Bounds, f);
                f.Dispose();
            }
        }

        private void DrawShellButton(Graphics g, Zone z, bool trigger)
        {
            Source s = z.Sources[0];
            bool act = Active(s), sel = Selected(s);
            RectangleF r = z.Bounds;
            Color fill = act ? Theme.Accent : sel ? Theme.AccentDark : Theme.Hex("#1C2C3A");
            Color border = act || sel ? Theme.Accent : Theme.Hex("#344B5D");
            Color ink = act ? Theme.AccentInk : sel ? Theme.Accent : Theme.Hex("#B4C8D6");
            float radius = trigger ? F(11) : F(13);
            if (trigger && connected)
            {
                int val = s == Source.LeftTrigger ? latest.LeftTrigger : latest.RightTrigger;
                if (val > 2)
                {
                    // Analog fill rises from the bottom of the trigger.
                    float h = Math.Max(F(3), r.Height * Math.Min(1f, val / 255f));
                    RectangleF fillRect = new RectangleF(r.X + F(2), r.Bottom - h - F(1.5f), r.Width - F(4), h);
                    Region oldClip = g.Clip;
                    using (GraphicsPath clip = Theme.Round(new RectangleF(r.X + F(1), r.Y + F(1), r.Width - F(2), r.Height - F(2)), radius - F(1)))
                    {
                        g.SetClip(clip, CombineMode.Intersect);
                        Theme.FillRound(g, Theme.Alpha(Theme.Accent, act ? 160 : 70), fillRect, F(5));
                        g.Clip = oldClip;
                    }
                }
            }
            Theme.FillRound(g, fill, r, radius);
            Theme.DrawRound(g, border, r, radius, sel || act ? F(1.8f) : F(1.1f));
            StringFormat f = Theme.Align(ContentAlignment.MiddleCenter);
            Theme.Text(g, z.Caption, labelFont, ink, r, f);
            f.Dispose();
        }

        private void DrawMenuButton(Graphics g, Zone z)
        {
            Source s = z.Sources[0];
            bool act = Active(s), sel = Selected(s);
            RectangleF r = A(z.Cx - 13, z.Cy - 8.5f, 26, 17);
            Theme.FillRound(g, act ? Theme.Accent : sel ? Theme.AccentDark : Theme.Surface2, r, F(5));
            Theme.DrawRound(g, act || sel ? Theme.Accent : Theme.Stroke, r, F(5), sel ? F(1.6f) : F(1f));
            Color ink = act ? Theme.AccentInk : sel ? Theme.Accent : Theme.Muted;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen p = new Pen(ink, Math.Max(1f, F(1.35f))))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                if (z.Caption == "Start")
                {
                    for (int i = -1; i <= 1; i++) g.DrawLine(p, cx - F(5.5f), cy + i * F(3.3f), cx + F(5.5f), cy + i * F(3.3f));
                }
                else
                {
                    // Overlapping rectangles: the Xbox View button glyph.
                    g.DrawRectangle(p, cx - F(6.5f), cy - F(4f), F(7.5f), F(6.5f));
                    g.DrawLines(p, new PointF[] { new PointF(cx - F(1.5f), cy + F(4.2f)), new PointF(cx + F(4.8f), cy + F(4.2f)), new PointF(cx + F(4.8f), cy - F(2.3f)) });
                }
            }
        }

        private void DrawDPad(Graphics g)
        {
            float cx = 181, cy = 208;
            Color baseFill = Theme.Surface3;
            // Four arms form a rounded cross; a center square covers the seams.
            RectangleF horiz = A(cx - 32, cy - 10, 64, 20);
            RectangleF vert = A(cx - 10, cy - 32, 20, 64);
            Theme.FillRound(g, baseFill, horiz, F(6));
            Theme.FillRound(g, baseFill, vert, F(6));
            Source[] order = new Source[] { Source.DPadUp, Source.DPadDown, Source.DPadLeft, Source.DPadRight };
            RectangleF[] arms = new RectangleF[] { A(cx - 10, cy - 32, 20, 22), A(cx - 10, cy + 10, 20, 22), A(cx - 32, cy - 10, 22, 20), A(cx + 10, cy - 10, 22, 20) };
            for (int i = 0; i < order.Length; i++)
            {
                bool act = Active(order[i]), sel = Selected(order[i]);
                if (act || sel) Theme.FillRound(g, act ? Theme.Accent : Theme.AccentDark, arms[i], F(5));
            }
            // Reapply center cap so the cross reads as one solid piece.
            bool anySel = Selected(Source.DPadUp) || Selected(Source.DPadDown) || Selected(Source.DPadLeft) || Selected(Source.DPadRight);
            Color center = anySel ? Theme.AccentDark : baseFill;
            Theme.FillRound(g, center, A(cx - 10, cy - 10, 20, 20), F(4));
            using (Pen p = new Pen(anySel ? Theme.Accent : Theme.Hex("#3B5062"), Math.Max(1f, F(1.1f))))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                // Subtle directional notches instead of text arrows.
                foreach (Source s in order)
                {
                    Color ink = Active(s) ? Theme.AccentInk : anySel && Selected(s) ? Theme.Accent : Theme.Hex("#8EA7B8");
                    DrawNotch(g, s, cx, cy, ink);
                }
            }
        }

        private void DrawNotch(Graphics g, Source s, float cx, float cy, Color ink)
        {
            float d = 3.2f;
            PointF[] pts;
            switch (s)
            {
                case Source.DPadUp: pts = new PointF[] { P(cx - d, cy - 17), P(cx, cy - 21), P(cx + d, cy - 17) }; break;
                case Source.DPadDown: pts = new PointF[] { P(cx - d, cy + 17), P(cx, cy + 21), P(cx + d, cy + 17) }; break;
                case Source.DPadLeft: pts = new PointF[] { P(cx - 17, cy - d), P(cx - 21, cy), P(cx - 17, cy + d) }; break;
                default: pts = new PointF[] { P(cx + 17, cy - d), P(cx + 21, cy), P(cx + 17, cy + d) }; break;
            }
            using (Pen p = new Pen(ink, Math.Max(1f, F(1.4f)))) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round; g.DrawLines(p, pts); }
        }

        private void DrawStick(Graphics g, string caption, float cx, float cy, float baseRadius, float capRadius, bool left)
        {
            Source thumb = left ? Source.LeftThumb : Source.RightThumb;
            Source[] dirs = left
                ? new Source[] { Source.LeftStickUp, Source.LeftStickDown, Source.LeftStickLeft, Source.LeftStickRight }
                : new Source[] { Source.RightStickUp, Source.RightStickDown, Source.RightStickLeft, Source.RightStickRight };
            bool sel = Selected(thumb);
            bool act = Active(thumb);
            for (int i = 0; i < dirs.Length; i++) { sel |= Selected(dirs[i]); act |= Active(dirs[i]); }
            PointF center = P(cx, cy);
            float br = F(baseRadius), cr = F(capRadius);
            RectangleF baseRect = new RectangleF(center.X - br, center.Y - br, br * 2, br * 2);
            using (SolidBrush b = new SolidBrush(Theme.Hex("#0D1720"))) g.FillEllipse(b, baseRect);
            using (Pen p = new Pen(sel ? Theme.Accent : act ? Theme.Alpha(Theme.Accent, 190) : Theme.Hex("#385164"), Math.Max(1.2f, F(sel ? 1.8f : 1.25f))))
                g.DrawEllipse(p, baseRect);
            // Outer knurled ring.
            using (Pen p = new Pen(Theme.Alpha(Theme.Faint, 75), Math.Max(1f, F(1f))))
                g.DrawEllipse(p, center.X - br * 0.86f, center.Y - br * 0.86f, br * 1.72f, br * 1.72f);
            float nx = left ? latest.LeftX / 32767f : latest.RightX / 32767f;
            float ny = left ? latest.LeftY / 32767f : latest.RightY / 32767f;
            float mag = (float)Math.Sqrt(nx * nx + ny * ny);
            if (mag > 1) { nx /= mag; ny /= mag; }
            float off = F(6.5f);
            float kx = center.X + nx * off, ky = center.Y - ny * off;
            RectangleF capRect = new RectangleF(kx - cr, ky - cr, cr * 2, cr * 2);
            Color capTop = act ? Theme.Hex("#6AF0CB") : Theme.Hex("#3D586B");
            Color capBottom = act ? Theme.Accent : Theme.Hex("#223544");
            using (LinearGradientBrush b = new LinearGradientBrush(new PointF(kx, ky - cr), new PointF(kx, ky + cr), capTop, capBottom))
                g.FillEllipse(b, capRect);
            using (Pen p = new Pen(act ? Theme.AccentInk : Theme.Hex("#83A3B7"), Math.Max(1f, F(1.2f)))) g.DrawEllipse(p, capRect);
            StringFormat f = Theme.Align(ContentAlignment.MiddleCenter);
            Theme.Text(g, caption, Theme.Ui(10f, FontStyle.Bold), act ? Theme.AccentInk : Theme.Hex("#DCEAF2"), capRect, f);
            f.Dispose();
        }

        private void DrawBody(Graphics g)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                p.StartFigure();
                p.AddBezier(P(360, 60), P(398, 60), P(432, 54), P(470, 60));
                p.AddBezier(P(470, 60), P(528, 69), P(572, 98), P(600, 138));
                p.AddBezier(P(600, 138), P(622, 170), P(634, 213), P(622, 246));
                p.AddBezier(P(622, 246), P(610, 278), P(575, 292), P(542, 279));
                p.AddBezier(P(542, 279), P(514, 268), P(500, 248), P(488, 232));
                p.AddBezier(P(488, 232), P(472, 218), P(452, 224), P(432, 233));
                p.AddBezier(P(432, 233), P(414, 241), P(396, 246), P(360, 246));
                p.AddBezier(P(360, 246), P(324, 246), P(306, 241), P(288, 233));
                p.AddBezier(P(288, 233), P(268, 224), P(248, 218), P(232, 232));
                p.AddBezier(P(232, 232), P(220, 248), P(206, 268), P(178, 279));
                p.AddBezier(P(178, 279), P(145, 292), P(110, 278), P(98, 246));
                p.AddBezier(P(98, 246), P(86, 213), P(98, 170), P(120, 138));
                p.AddBezier(P(120, 138), P(148, 98), P(192, 69), P(250, 60));
                p.AddBezier(P(250, 60), P(288, 54), P(322, 60), P(360, 60));
                p.CloseFigure();
                using (LinearGradientBrush b = new LinearGradientBrush(P(0, 52), P(0, 294), Theme.Hex("#2B4252"), Theme.Hex("#172733")))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Hex("#466377"), Math.Max(1.1f, F(1.25f)))) g.DrawPath(pen, p);
            }
            // Soft top highlight across the shoulders.
            using (Pen pen = new Pen(Color.FromArgb(85, Theme.Hex("#8DB0C4")), Math.Max(1f, F(1.1f))))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                using (GraphicsPath hi = new GraphicsPath())
                {
                    hi.AddBezier(P(278, 63), P(312, 57), P(342, 60), P(362, 60));
                    g.DrawPath(pen, hi);
                }
            }
        }
    }

    public sealed class MappingPage : UserControl
    {
        private sealed class Row
        {
            public RectangleF Bounds;
            public Source Source;
        }

        private sealed class Hit
        {
            public string Action;
            public Source Source;
        }

        private const int HeaderHeight = 86;
        private const int RowHeight = 42;

        private readonly MainForm app;
        private readonly List<Row> rows = new List<Row>();
        private readonly PadVisual pad;
        private readonly BufferedPanel body;
        private readonly VScrollBar scroller;
        private readonly ToolTip tip = new ToolTip();
        private readonly string[] tipTexts = new string[6];
        private string lastTipText = "";
        private bool tipArmed;
        private readonly Font titleFont = Theme.Ui(12.5f, FontStyle.Bold);
        private readonly Font tabFont = Theme.Ui(9.25f, FontStyle.Bold);
        private readonly Font smallFont = Theme.Ui(8.5f);
        private readonly Font hintFont = Theme.Ui(8.5f);
        private readonly Font rowFont = Theme.Ui(9f);
        private readonly Font rowBold = Theme.Ui(9f, FontStyle.Bold);
        private readonly Font monoFont = Theme.Mono(8.5f, FontStyle.Bold);
        private readonly Font chipFont = Theme.Ui(8f, FontStyle.Bold);
        private readonly Font actionFont = Theme.Ui(8.5f, FontStyle.Bold);
        private Profile profile;
        private Source selected = Source.A;
        private int selectedLayer;
        private int scrollOffset;
        private string hoverAction = "";

        public PadVisual Pad { get { return pad; } }
        public Profile DisplayedProfile { get { return profile; } }
        public int SelectedLayer { get { return selectedLayer; } }
        public Source SelectedSource { get { return selected; } }
        public event EventHandler<Source> SelectedChanged;

        public MappingPage(MainForm app)
        {
            this.app = app;
            profile = app.Store.ActiveProfile;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            Font = Theme.Ui(9f);
            pad = new PadVisual(profile);
            pad.SourceClicked += delegate(object s, Source src) { SelectSource(src, selectedLayer); };
            pad.SetSelected(selected);
            Controls.Add(pad);
            body = new BufferedPanel { BackColor = Theme.Window };
            tipTexts[0] = "点击选择此输入";
            tipTexts[1] = "基础映射：平时生效的输出";
            tipTexts[2] = "Shift 映射：按住任一 Shift 激活键时生效的输出";
            tipTexts[3] = "选择哪些输入作为 Shift 激活键";
            tipTexts[4] = "清除该输入在当前层的输出";
            tipTexts[5] = "点击修改该输入的输出";
            body.Paint += PaintBody;
            body.MouseWheel += delegate(object s, MouseEventArgs e) { ScrollBy(-Math.Sign(e.Delta) * RowHeight); };
            body.MouseMove += BodyMouseMove;
            body.MouseLeave += delegate
            {
                lastTipText = "";
                tipArmed = false;
                tip.Active = false;
                if (hoverAction.Length > 0) { hoverAction = ""; body.Cursor = Cursors.Default; body.Invalidate(); }
            };
            body.MouseDown += BodyMouseDown;
            body.Resize += delegate { RecalcRows(); UpdateScrollbar(); body.Invalidate(); };
            Controls.Add(body);
            scroller = new VScrollBar { Width = 14, Visible = false, TabStop = false };
            scroller.ValueChanged += delegate { if (scrollOffset != scroller.Value) { scrollOffset = scroller.Value; RecalcRows(); body.Invalidate(); } };
            Controls.Add(scroller);
            scroller.BringToFront();
            // One short, cached tooltip per row. Calling SetToolTip on every MouseMove with changing
            // strings re-armed the native ToolTip window during hover, causing constant redraws.
            tip.InitialDelay = 650; tip.AutoPopDelay = 5000; tip.ReshowDelay = 400;
            body.MouseMove += BodyTipMove;
            body.Resize += delegate { lastTipText = ""; };
            SetProfile(profile);
        }

        public void SetProfile(Profile p)
        {
            profile = p;
            selected = Source.A;
            selectedLayer = 0;
            scrollOffset = 0;
            pad.SetProfile(p);
            pad.SetSelected(selected);
            RecalcRows();
            UpdateScrollbar();
            body.Invalidate();
            pad.Invalidate();
        }

        public void RefreshView()
        {
            body.Invalidate();
            pad.Invalidate();
        }

        public void SelectSource(Source src, int layer = 0)
        {
            selected = src;
            selectedLayer = layer == 1 ? 1 : 0;
            pad.SetSelected(src);
            EnsureRowVisible(SourceCatalog.OrderedIndex(src));
            body.Invalidate();
            if (SelectedChanged != null) SelectedChanged(this, src);
        }

        public void SelectLayer(int layer)
        {
            int next = layer == 1 ? 1 : 0;
            if (next == selectedLayer) return;
            selectedLayer = next;
            body.Invalidate();
            pad.Invalidate();
        }

        private void EnsureRowVisible(int idx)
        {
            int top = HeaderHeight + idx * RowHeight;
            if (top < scrollOffset + HeaderHeight) SetScroll(top - HeaderHeight);
            else if (top + RowHeight > scrollOffset + body.Height) SetScroll(top + RowHeight - body.Height + 4);
        }

        private int ContentHeight { get { return HeaderHeight + 24 * RowHeight + 14; } }

        private void SetScroll(int value)
        {
            int max = Math.Max(0, ContentHeight - body.Height);
            int next = Math.Max(0, Math.Min(max, value));
            scrollOffset = next;
            if (scroller.Visible && scroller.Value != next) scroller.Value = next;
            RecalcRows();
            body.Invalidate();
        }

        private void ScrollBy(int delta) { SetScroll(scrollOffset + delta); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            int target = Math.Min(410, Math.Max(372, (int)(Width * 0.52f)));
            int maxByHeight = Height - 214;
            int padH = Math.Min(target, Math.Max(330, maxByHeight));
            if (padH < 320) padH = 320;
            pad.SetBounds(22, 12, Math.Max(200, Width - 44), padH);
            int top = pad.Bottom + 12;
            int availH = Math.Max(80, Height - top - 14);
            body.SetBounds(22, top, Math.Max(120, Width - 44), availH);
            scroller.SetBounds(Width - 16, top, 14, availH);
            UpdateScrollbar();
            RecalcRows();
            body.Invalidate();
        }

        private void UpdateScrollbar()
        {
            int content = ContentHeight;
            bool need = content > body.Height + 1;
            scroller.Visible = need;
            if (need)
            {
                int max = Math.Max(0, content - body.Height);
                if (scrollOffset > max) scrollOffset = max;
                if (scrollOffset < 0) scrollOffset = 0;
                scroller.Minimum = 0;
                scroller.LargeChange = Math.Max(1, body.Height);
                scroller.SmallChange = RowHeight;
                scroller.Maximum = content - 1;
                if (scroller.Value != scrollOffset) scroller.Value = scrollOffset;
            }
            else scrollOffset = 0;
        }

        private void RecalcRows()
        {
            rows.Clear();
            for (int i = 0; i < SourceCatalog.Ordered.Length; i++)
            {
                rows.Add(new Row { Source = SourceCatalog.Ordered[i], Bounds = new RectangleF(0, HeaderHeight + i * RowHeight - scrollOffset, body.Width, RowHeight) });
            }
        }

        // ---------- Hit geometry ----------

        private RectangleF BaseTabRect { get { return new RectangleF(0, 2, 156, 36); } }
        private RectangleF ShiftTabRect { get { return new RectangleF(164, 2, 156, 36); } }
        private RectangleF ManageRect { get { return new RectangleF(Math.Max(330, body.Width - 156), 3, 154, 34); } }
        private RectangleF ClearButtonRect(RectangleF row) { return new RectangleF(row.Right - 36, row.Y + 8, 28, 24); }
        private RectangleF OutputRect(RectangleF row) { return new RectangleF(row.X + 136, row.Y + 4, Math.Max(80, row.Width - 136 - 48), 30); }

        private Hit HitTest(Point p)
        {
            if (BaseTabRect.Contains(p)) return new Hit { Action = "tabBase" };
            if (ShiftTabRect.Contains(p)) return new Hit { Action = "tabShift" };
            if (ManageRect.Contains(p)) return new Hit { Action = "manage" };
            foreach (Row row in rows)
            {
                if (!row.Bounds.Contains(p) || row.Bounds.Y < HeaderHeight - 1) continue;
                bool isActivator = profile.IsShiftActivator(row.Source);
                bool hasOutput = FindLayer(row.Source, selectedLayer) != null && FindLayer(row.Source, selectedLayer).Output != OutputType.None;
                if (ClearButtonRect(row.Bounds).Contains(p) && (hasOutput || (isActivator && selectedLayer == 0)))
                    return new Hit { Action = "clear", Source = row.Source };
                if (OutputRect(row.Bounds).Contains(p)) return new Hit { Action = "output", Source = row.Source };
                return new Hit { Action = "select", Source = row.Source };
            }
            return null;
        }

        private void BodyMouseMove(object sender, MouseEventArgs e)
        {
            Hit h = HitTest(e.Location);
            string action = h == null ? "" : h.Action + ":" + (int)h.Source;
            if (action != hoverAction) { hoverAction = action; body.Invalidate(); }
            body.Cursor = h == null ? Cursors.Default : Cursors.Hand;
        }

        private void BodyTipMove(object sender, MouseEventArgs e)
        {
            Hit h = HitTest(e.Location);
            string text = h == null ? "" : tipTexts[TooltipSlot(h)];
            if (text == lastTipText) return;
            lastTipText = text;
            tip.Active = false;
            tipArmed = text.Length > 0;
            if (!tipArmed) { tip.SetToolTip(body, ""); return; }
            // Only re-arm on an actual hover-region change; within a region no native ToolTip work happens.
            tip.SetToolTip(body, text);
            tip.Active = tipArmed;
        }

        private int TooltipSlot(Hit h)
        {
            if (h.Action == "select") return 0;
            if (h.Action == "output") return profile.IsShiftActivator(h.Source) ? 3 : 5;
            if (h.Action == "clear") return profile.IsShiftActivator(h.Source) && selectedLayer == 0 ? 3 : 4;
            if (h.Action == "tabBase") return 1;
            if (h.Action == "tabShift") return 2;
            return 3;
        }

        private void BodyMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Hit h = HitTest(e.Location);
            if (h == null) return;
            if (h.Action == "tabBase") { SelectLayer(0); return; }
            if (h.Action == "tabShift") { SelectLayer(1); return; }
            if (h.Action == "manage") { app.EditShiftActivators(); return; }
            if (h.Action == "select") { SelectSource(h.Source, selectedLayer); return; }
            if (h.Action == "clear") { ClearMapping(h.Source); return; }
            if (h.Action == "output")
            {
                SelectSource(h.Source, selectedLayer);
                if (profile.IsShiftActivator(h.Source)) app.EditShiftActivators();
                else app.EditBinding(h.Source, selectedLayer);
            }
        }

        private Binding FindLayer(Source source, int layer)
        {
            int seen = 0;
            foreach (Binding b in profile.Mappings)
            {
                if (b.Source != source) continue;
                if (seen++ == layer) return b;
            }
            return null;
        }

        private void ClearMapping(Source source)
        {
            if (profile.IsShiftActivator(source))
            {
                if (selectedLayer == 0) app.RemoveShiftActivator(source);
                return;
            }
            if (selectedLayer == 1)
            {
                Binding shift = FindLayer(source, 1);
                if (shift != null) profile.Mappings.Remove(shift);
            }
            else
            {
                Binding baseB = FindLayer(source, 0);
                Binding shiftB = FindLayer(source, 1);
                if (baseB != null && shiftB != null)
                {
                    // Clearing only the base output must not promote the Shift output into the base layer.
                    baseB.Output = OutputType.None; baseB.Code = 0; baseB.Modifiers = 0; baseB.MacroId = ""; baseB.Mode = ActivationMode.Hold;
                }
                else if (baseB != null) profile.Mappings.Remove(baseB);
            }
            app.CommitProfile();
            body.Invalidate();
            pad.Invalidate();
        }

        private string BindingSummary(Binding b)
        {
            if (b == null || b.Output == OutputType.None) return "";
            if (b.Output == OutputType.Macro)
            {
                Macro m = profile.FindMacro(b.MacroId);
                return "宏 · " + (m != null ? m.Name : "（缺失）");
            }
            return FormatOutput(b.Output, b.Code, b.Modifiers);
        }

        public static string FormatOutput(OutputType type, int code, int mods)
        {
            switch (type)
            {
                case OutputType.Key: return KeyNames.Format(code, mods);
                case OutputType.MouseButton: return KeyNames.MouseName(code);
                case OutputType.WheelUp: return "滚轮 ↑";
                case OutputType.WheelDown: return "滚轮 ↓";
                case OutputType.Macro: return "宏";
                default: return "未映射";
            }
        }

        private int CountMapped(int layer)
        {
            int count = 0;
            foreach (Source s in SourceCatalog.Ordered)
            {
                if (profile.IsShiftActivator(s)) continue;
                Binding b = FindLayer(s, layer);
                if (b != null && b.Output != OutputType.None) count++;
            }
            return count;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
        }

        // ---------- Painting ----------

        private void PaintBody(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Window);
            Theme.HighQuality(g);
            if (profile == null || body.Width < 100) return;
            int W = body.Width;

            // Rows are clipped below the toolbar so scrolled content can never overlap it.
            Region oldClip = g.Clip;
            g.SetClip(new RectangleF(0, HeaderHeight - 1, W, Math.Max(0, body.Height - HeaderHeight + 1)));
            foreach (Row row in rows)
            {
                RectangleF r = row.Bounds;
                if (r.Bottom < HeaderHeight || r.Y > body.Height) continue;
                DrawRow(g, row, W);
            }
            g.Clip = oldClip;

            DrawToolbar(g, W);
        }

        private void DrawToolbar(Graphics g, int W)
        {
            DrawTab(g, BaseTabRect, "基础映射  " + CountMapped(0), selectedLayer == 0, false);
            DrawTab(g, ShiftTabRect, "Shift 映射  " + CountMapped(1), selectedLayer == 1, true);

            int activators = profile.ShiftActivators != null ? profile.ShiftActivators.Count : 0;
            RectangleF mr = ManageRect;
                bool hoverManage = hoverAction == "manage";
            Theme.FillRound(g, hoverManage ? Theme.VioletDark : Theme.Surface2, mr, 8);
            Theme.DrawRound(g, hoverManage ? Theme.Violet : Theme.Hex("#3B4E68"), mr, 8);
            string manageText = activators > 0 ? "管理激活键 (" + activators + ")…" : "＋ 添加激活键…";
            StringFormat mf = Theme.Align(ContentAlignment.MiddleCenter);
            Theme.Text(g, manageText, actionFont, hoverManage ? Theme.Violet : Theme.Hex("#C8C2F2"), mr, mf);
            mf.Dispose();

            string hint;
            Color hintColor;
            if (selectedLayer == 0)
            {
                hint = "基础映射 · 平时生效。点击输出框修改映射，× 清除本层输出。";
                hintColor = Theme.Muted;
            }
            else if (activators == 0)
            {
                hint = "Shift 映射 · 尚未设置激活键。点击右上角「添加激活键…」，按住该输入时使用本层映射。";
                hintColor = Theme.Violet;
            }
            else
            {
                hint = "Shift 映射 · 按住任意 Shift 激活键时生效；激活键本身不输出，松开恢复基础映射。";
                hintColor = Theme.Hex("#B9B0EA");
            }
            Theme.Text(g, hint, hintFont, hintColor, new RectangleF(2, 49, W - 4, 22), Theme.Align(ContentAlignment.MiddleLeft));
            using (Pen p = new Pen(Theme.StrokeSoft, 1f)) g.DrawLine(p, 0, 80, W - 2, 80);
        }

        private void DrawTab(Graphics g, RectangleF r, string label, bool selected, bool shift)
        {
            Color tone = shift ? Theme.Violet : Theme.Accent;
            Color fill = selected ? (shift ? Theme.VioletDark : Theme.AccentDark) : Theme.Surface2;
            Color border = selected ? tone : Theme.StrokeSoft;
            Color ink = selected ? tone : Theme.Muted;
            Theme.FillRound(g, fill, r, 9);
            Theme.DrawRound(g, border, r, 9, selected ? 1.6f : 1f);
            StringFormat f = Theme.Align(ContentAlignment.MiddleCenter);
            Theme.Text(g, label, tabFont, ink, r, f);
            f.Dispose();
        }

        private void DrawRow(Graphics g, Row row, int W)
        {
            // Hover styling is intentionally static while the pointer stays over a region; only a
            // change between regions repaints, so a resting pointer produces no repaint traffic.
            RectangleF r = row.Bounds;
            bool isSel = row.Source == selected;
            bool isActivator = profile.IsShiftActivator(row.Source);
            Color layerTone = selectedLayer == 1 ? Theme.Violet : Theme.Accent;
            Color rowFill = isSel ? (selectedLayer == 1 ? Theme.Hex("#211F3A") : Theme.Hex("#172833")) : Theme.Hex("#111B25");
            RectangleF rowRect = new RectangleF(0, r.Y + 1, W - 2, RowHeight - 4);
            Theme.FillRound(g, rowFill, rowRect, 8);
            if (isSel) Theme.DrawRound(g, selectedLayer == 1 ? Theme.Hex("#524987") : Theme.Hex("#2E5960"), rowRect, 8);
            if (isSel) Theme.FillRound(g, layerTone, new RectangleF(rowRect.X + 0.5f, rowRect.Y + 10, 3, 18), 1.5f);

            Theme.Text(g, SourceCatalog.Name(row.Source), isSel ? rowBold : rowFont, isSel ? Theme.TextColor : Theme.Hex("#C2D2DC"), new RectangleF(20, r.Y, 110, RowHeight), Theme.Align(ContentAlignment.MiddleLeft));

            RectangleF outRect = OutputRect(r);
            Binding shown = FindLayer(row.Source, selectedLayer);
            bool mapped = shown != null && shown.Output != OutputType.None;

            if (isActivator)
            {
                Theme.FillRound(g, Theme.VioletDark, outRect, 6);
                Theme.DrawRound(g, Theme.Alpha(Theme.Violet, 140), outRect, 6);
                string text = selectedLayer == 0 ? "Shift 激活键 · 点击管理" : "Shift 激活键（按住时生效）";
                Theme.Text(g, text, smallFont, Theme.Violet, new RectangleF(outRect.X + 12, outRect.Y, outRect.Width - 24, outRect.Height), Theme.Align(ContentAlignment.MiddleLeft));
            }
            else
            {
                Color fill = mapped ? (isSel ? Theme.Surface3 : Theme.Surface2) : (isSel ? Theme.Surface2 : Theme.Hex("#101923"));
                Color border = mapped ? (isSel ? (selectedLayer == 1 ? Theme.Hex("#6D61B8") : Theme.Hex("#3A5363")) : (selectedLayer == 1 ? Theme.Hex("#4D477A") : Theme.StrokeSoft)) : Theme.StrokeSoft;
                Theme.FillRound(g, fill, outRect, 6);
                Theme.DrawRound(g, border, outRect, 6);
                if (mapped)
                {
                    string summary = BindingSummary(shown);
                    Font summaryFont = shown.Output == OutputType.Key ? monoFont : rowFont;
                    float rightReserve = 28;
                    string tag = "";
                    if (shown.Mode != ActivationMode.Hold)
                    {
                        tag = (shown.Mode == ActivationMode.Toggle ? "连发锁定 " : "连发 ") + shown.TurboHz + "Hz";
                        SizeF ts = g.MeasureString(tag, chipFont);
                        float tw = ts.Width + 14;
                        RectangleF tr = new RectangleF(outRect.Right - tw - 24, outRect.Y + 5, tw, outRect.Height - 10);
                        Theme.FillRound(g, shown.Mode == ActivationMode.Toggle ? Theme.AmberDark : Theme.BlueDark, tr, 4);
                        Theme.Text(g, tag, chipFont, shown.Mode == ActivationMode.Toggle ? Theme.Amber : Theme.Blue, tr, Theme.Align(ContentAlignment.MiddleCenter));
                        rightReserve += tw + 6;
                    }
                    Theme.Text(g, summary, summaryFont, Theme.TextColor, new RectangleF(outRect.X + 12, outRect.Y, Math.Max(20, outRect.Width - 12 - rightReserve - 8), outRect.Height), Theme.Align(ContentAlignment.MiddleLeft));
                }
                else
                {
                    string prompt = selectedLayer == 1 ? "＋ 点击分配 Shift 映射" : "＋ 点击分配输出";
                    Theme.Text(g, prompt, smallFont, Theme.Faint, new RectangleF(outRect.X + 12, outRect.Y, outRect.Width - 24, outRect.Height), Theme.Align(ContentAlignment.MiddleLeft));
                }
                using (Pen p = new Pen(Theme.Faint, 1.3f))
                    g.DrawLines(p, new PointF[] { new PointF(outRect.Right - 15, outRect.Y + 11), new PointF(outRect.Right - 11, outRect.Y + 15), new PointF(outRect.Right - 15, outRect.Y + 19) });
            }

            RectangleF cr = ClearButtonRect(r);
            bool showClear = (isActivator && selectedLayer == 0) || (!isActivator && mapped);
            if (showClear)
            {
                bool hoverClear = hoverAction == "clear:" + (int)row.Source;
                if (hoverClear) Theme.FillRound(g, Theme.Alpha(Theme.Red, 28), cr, 6);
                using (Pen p = new Pen(hoverClear ? Theme.Red : isSel ? Theme.Muted : Theme.Faint, 1.4f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawLine(p, cr.X + 9, cr.Y + 8, cr.X + 17, cr.Y + 16);
                    g.DrawLine(p, cr.X + 17, cr.Y + 8, cr.X + 9, cr.Y + 16);
                }
            }
        }
    }
}
