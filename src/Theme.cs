using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PulsePad
{
    /// <summary>Small, dependency-free dark design system for the WinForms interface.</summary>
    public static class Theme
    {
        public static readonly Color Window = Hex("#0B1117");
        public static readonly Color Sidebar = Hex("#0D141C");
        public static readonly Color Surface = Hex("#131D28");
        public static readonly Color Surface2 = Hex("#182531");
        public static readonly Color Surface3 = Hex("#20303E");
        public static readonly Color Stroke = Hex("#263744");
        public static readonly Color StrokeSoft = Hex("#1C2B38");
        public static readonly Color TextColor = Hex("#ECF4F7");
        public static readonly Color Muted = Hex("#92A7B7");
        public static readonly Color Faint = Hex("#61798B");
        public static readonly Color Accent = Hex("#47E3BA");
        public static readonly Color AccentDark = Hex("#0C342D");
        public static readonly Color AccentInk = Hex("#06281F");
        public static readonly Color Blue = Hex("#79B8FF");
        public static readonly Color BlueDark = Hex("#142B40");
        public static readonly Color Violet = Hex("#B9A5FF");
        public static readonly Color VioletDark = Hex("#261F43");
        public static readonly Color Amber = Hex("#FFD17A");
        public static readonly Color AmberDark = Hex("#3A2D19");
        public static readonly Color Red = Hex("#FF8794");
        public static readonly Color RedDark = Hex("#3C2028");
        public static readonly Color Green = Hex("#55E3AE");

        private static readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>();

        public static Font Ui(float size, FontStyle style = FontStyle.Regular)
        {
            string key = "ui|" + size.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            Font f;
            if (!fontCache.TryGetValue(key, out f)) { f = new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point); fontCache[key] = f; }
            return f;
        }

        public static Font Mono(float size, FontStyle style = FontStyle.Regular)
        {
            string key = "mono|" + size.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            Font f;
            if (!fontCache.TryGetValue(key, out f)) { f = new Font("Consolas", size, style, GraphicsUnit.Point); fontCache[key] = f; }
            return f;
        }

        public static Color Hex(string hex)
        {
            return ColorTranslator.FromHtml(hex);
        }

        public static Color Alpha(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c.R, c.G, c.B);
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
        {
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, Color color, RectangleF r, float radius, float width = 1f)
        {
            using (GraphicsPath p = Round(r, radius))
            using (Pen pen = new Pen(color, width))
                g.DrawPath(pen, p);
        }

        public static void Text(Graphics g, string text, Font font, Color color, float x, float y)
        {
            using (SolidBrush b = new SolidBrush(color)) g.DrawString(text, font, b, x, y);
        }

        public static void Text(Graphics g, string text, Font font, Color color, RectangleF rect, StringFormat format)
        {
            using (SolidBrush b = new SolidBrush(color)) g.DrawString(text, font, b, rect, format);
        }

        public static StringFormat Align(ContentAlignment align)
        {
            StringFormat f = new StringFormat();
            switch (align)
            {
                case ContentAlignment.MiddleCenter: f.Alignment = StringAlignment.Center; f.LineAlignment = StringAlignment.Center; break;
                case ContentAlignment.MiddleLeft: f.Alignment = StringAlignment.Near; f.LineAlignment = StringAlignment.Center; break;
                case ContentAlignment.MiddleRight: f.Alignment = StringAlignment.Far; f.LineAlignment = StringAlignment.Center; break;
                case ContentAlignment.TopLeft: f.Alignment = StringAlignment.Near; f.LineAlignment = StringAlignment.Near; break;
                case ContentAlignment.TopRight: f.Alignment = StringAlignment.Far; f.LineAlignment = StringAlignment.Near; break;
                case ContentAlignment.TopCenter: f.Alignment = StringAlignment.Center; f.LineAlignment = StringAlignment.Near; break;
                default: f.Alignment = StringAlignment.Near; f.LineAlignment = StringAlignment.Center; break;
            }
            f.Trimming = StringTrimming.EllipsisCharacter;
            f.FormatFlags = StringFormatFlags.NoWrap;
            return f;
        }

        public static GraphicsPath Pill(RectangleF r)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, r.Height, r.Height, 90, 180);
            p.AddArc(r.Right - r.Height, r.Y, r.Height, r.Height, -90, 180);
            p.CloseFigure();
            return p;
        }

        public static void DrawCheck(Graphics g, float cx, float cy, bool on, bool filled = false)
        {
            RectangleF r = new RectangleF(cx - 8, cy - 8, 16, 16);
            if (on)
            {
                FillRound(g, Accent, r, 4);
                using (Pen p = new Pen(AccentInk, 1.8f)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawLines(p, new PointF[] { new PointF(cx - 4, cy), new PointF(cx - 1, cy + 3), new PointF(cx + 4, cy - 3) }); }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(filled ? Surface3 : Surface)) g.FillEllipse(b, r.X, r.Y, 16, 16);
                using (Pen p = new Pen(Stroke, 1.3f)) g.DrawEllipse(p, r.X + 1, r.Y + 1, 14, 14);
            }
        }

        public static void HighQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }
    }

    public static class Branding
    {
        public static Bitmap Logo(int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                Theme.HighQuality(g);
                RectangleF r = new RectangleF(1, 1, size - 2, size - 2);
                using (LinearGradientBrush b = new LinearGradientBrush(r, Theme.Hex("#50EBC2"), Theme.Hex("#11B4A3"), 50f))
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddEllipse(r);
                    g.FillPath(b, p);
                }
                float s = size / 40f;
                using (Pen p = new Pen(Theme.Hex("#082C34"), 3.2f * s))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, 12 * s, 20 * s, 28 * s, 20 * s);
                    g.DrawLine(p, 20 * s, 12 * s, 20 * s, 28 * s);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 7, 43, 53)))
                {
                    g.FillEllipse(b, 27 * s, 9 * s, 4.2f * s, 4.2f * s);
                    g.FillEllipse(b, 29.5f * s, 15.3f * s, 3.2f * s, 3.2f * s);
                }
            }
            return bmp;
        }
    }

    public class PulseButton : Control, IButtonControl
    {
        private bool hover, down;
        private string icon = "";
        public string ButtonKind { get; set; }
        public string IconGlyph { get { return icon; } set { icon = value ?? ""; Invalidate(); } }
        public bool Checked { get; set; }
        public bool Compact { get; set; }
        public int Radius { get; set; }
        public Color Tone { get; set; }
        private DialogResult dialogResult = DialogResult.None;
        public DialogResult DialogResult
        {
            get { return dialogResult; }
            set { dialogResult = value; }
        }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { OnClick(EventArgs.Empty); }

        public PulseButton()
        {
            ButtonKind = "secondary";
            Radius = 8;
            Tone = Theme.Accent;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = Theme.Ui(9.5f, FontStyle.Bold);
            ForeColor = Theme.TextColor;
            BackColor = Theme.Window;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            Theme.HighQuality(g);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - 1);
            Color fill, border, ink;
            string kind = ButtonKind ?? "secondary";
            if (!Enabled) { fill = Theme.Surface; border = Theme.StrokeSoft; ink = Theme.Faint; }
            else if (kind == "primary") { fill = down ? Theme.Hex("#2EC8A0") : hover ? Theme.Hex("#6BF1CE") : Tone; border = fill; ink = Theme.AccentInk; }
            else if (kind == "danger") { fill = hover ? Theme.RedDark : Theme.Surface; border = hover ? Theme.Red : Theme.Stroke; ink = Theme.Red; }
            else if (kind == "ghost") { fill = hover ? Theme.Surface2 : Color.Transparent; border = Color.Transparent; ink = hover ? Theme.TextColor : Theme.Muted; }
            else if (kind == "soft") { fill = hover ? Theme.Surface3 : Theme.Surface2; border = Theme.StrokeSoft; ink = Theme.TextColor; }
            else if (kind == "segment") { fill = Checked ? Theme.Surface3 : Theme.Surface; border = Checked ? Theme.Hex("#3C5465") : Theme.StrokeSoft; ink = Checked ? Theme.TextColor : Theme.Muted; }
            else { fill = hover ? Theme.Surface3 : Theme.Surface2; border = hover ? Theme.Hex("#3B5365") : Theme.Stroke; ink = Theme.TextColor; }
            if (kind != "ghost") Theme.FillRound(g, fill, r, Radius);
            if (border != Color.Transparent) Theme.DrawRound(g, border, r, Radius);
            if (Focused && ShowFocusCues) Theme.DrawRound(g, Theme.Alpha(Theme.Accent, 170), new RectangleF(2, 2, Width - 5, Height - 5), Math.Max(1, Radius - 1));

            string label = Text;
            float glyphWidth = 0;
            Font glyphFont = null;
            if (!string.IsNullOrEmpty(icon))
            {
                glyphFont = new Font("Segoe MDL2 Assets", Compact ? 9f : 10f, FontStyle.Regular, GraphicsUnit.Point);
                glyphWidth = 20;
                StringFormat gf = Theme.Align(ContentAlignment.MiddleCenter);
                float gx = 9;
                if (string.IsNullOrEmpty(label)) { gx = (Width - glyphWidth) / 2f; }
                Theme.Text(g, icon, glyphFont, ink, new RectangleF(gx, 0, glyphWidth, Height), gf);
                gf.Dispose();
            }
            if (!string.IsNullOrEmpty(label))
            {
                StringFormat sf = Theme.Align(ContentAlignment.MiddleCenter);
                float x = string.IsNullOrEmpty(icon) ? 4 : 9 + glyphWidth;
                Theme.Text(g, label, Font, ink, new RectangleF(x, 0, Width - x - 4, Height), sf);
                sf.Dispose();
            }
            if (glyphFont != null) glyphFont.Dispose();
        }
    }

    public sealed class PulseSwitch : Control
    {
        private bool hover;
        public bool Checked { get; set; }
        public event EventHandler CheckedChanged;
        public PulseSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(40, 24);
            Cursor = Cursors.Hand;
            TabStop = true;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Toggle();
            base.OnMouseUp(e);
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Toggle(); e.Handled = true; } base.OnKeyDown(e); }
        private void Toggle() { Checked = !Checked; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            Theme.HighQuality(g);
            RectangleF track = new RectangleF(1, 3, Width - 3, Height - 6);
            using (GraphicsPath p = Theme.Pill(track))
            using (SolidBrush b = new SolidBrush(Checked ? Theme.Accent : (hover ? Theme.Hex("#364A5B") : Theme.Surface3)))
                g.FillPath(b, p);
            float d = track.Height - 4;
            float x = Checked ? track.Right - d - 2 : track.X + 2;
            using (SolidBrush b = new SolidBrush(Checked ? Theme.AccentInk : Theme.Hex("#B6C7D4"))) g.FillEllipse(b, x, track.Y + 2, d, d);
            if (Focused) Theme.DrawRound(g, Theme.Alpha(Theme.Accent, 150), new RectangleF(0, 1, Width - 1, Height - 1), 11);
        }
    }

    public static class InputDialog
    {
        public static string Prompt(IWin32Window owner, string title, string label, string value, int maxLength)
        {
            using (Form f = new Form())
            {
                f.Text = title;
                f.Font = Theme.Ui(9.5f);
                f.BackColor = Theme.Window;
                f.ForeColor = Theme.TextColor;
                f.ClientSize = new Size(420, 166);
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
                Label l = new Label { Text = label, AutoSize = true, Location = new Point(22, 20), ForeColor = Theme.Muted };
                TextBox box = new TextBox { Text = value ?? "", Location = new Point(22, 48), Width = 374, MaxLength = maxLength, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Surface2, ForeColor = Theme.TextColor, Font = Theme.Ui(10.5f) };
                PulseButton ok = new PulseButton { Text = "确定", ButtonKind = "primary", Location = new Point(214, 108), Size = new Size(86, 34) };
                PulseButton cancel = new PulseButton { Text = "取消", Location = new Point(310, 108), Size = new Size(86, 34) };
                ok.Click += delegate { f.DialogResult = DialogResult.OK; };
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; };
                f.Controls.AddRange(new Control[] { l, box, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                f.Shown += delegate { box.SelectAll(); box.Focus(); };
                string result = value;
                if (f.ShowDialog(owner) == DialogResult.OK)
                {
                    string s = (box.Text ?? "").Trim();
                    if (s.Length == 0) { MessageBox.Show(owner, "名称不能为空。", "PulsePad", MessageBoxButtons.OK, MessageBoxIcon.Information); return null; }
                    result = s.Length > maxLength ? s.Substring(0, maxLength) : s;
                }
                else return null;
                return result;
            }
        }
    }
}
