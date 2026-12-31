using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace PulsePad
{
    public sealed class EditOutcome
    {
        public bool Accepted;
        public bool Remove;
        public Binding Binding;
    }

    public sealed class PulseCheck : Control
    {
        private bool hover;
        public bool Checked { get; set; }
        public event EventHandler CheckedChanged;
        public PulseCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Theme.Ui(9f);
            Height = 24;
            Cursor = Cursors.Hand;
            TabStop = true;
            BackColor = Theme.Surface;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Toggle(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Toggle(); e.Handled = true; } base.OnKeyDown(e); }
        private void Toggle() { Checked = !Checked; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            Theme.HighQuality(g);
            float cy = Height / 2f;
            Theme.DrawCheck(g, 11, cy, Checked, hover);
            if (Focused) using (Pen p = new Pen(Theme.Alpha(Theme.Accent, 150), 1f)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (!string.IsNullOrEmpty(Text))
                Theme.Text(g, Text, Font, Enabled ? Theme.TextColor : Theme.Faint, new RectangleF(26, 0, Width - 28, Height), Theme.Align(ContentAlignment.MiddleLeft));
        }
    }

    public sealed class CaptureBox : Control
    {
        private int vk;
        private int mods;
        public CaptureBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface2;
            Font = Theme.Ui(11f, FontStyle.Bold);
            Height = 46;
        }
        public int VirtualKey { get { return vk; } }
        public int Modifiers { get { return mods; } }
        public bool HasKey { get { return vk != 0; } }
        public event EventHandler Changed;
        public void SetKey(int key, int modifiers)
        {
            vk = key;
            mods = modifiers & 15;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }
        public void SetFromKeyData(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.ShiftKey || k == Keys.ControlKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin || k == Keys.LShiftKey || k == Keys.RShiftKey || k == Keys.LControlKey || k == Keys.RControlKey || k == Keys.LMenu || k == Keys.RMenu) return;
            int m = 0;
            if ((keyData & Keys.Control) != 0) m |= Limits.ModCtrl;
            if ((keyData & Keys.Alt) != 0) m |= Limits.ModAlt;
            if ((keyData & Keys.Shift) != 0) m |= Limits.ModShift;
            SetKey((int)k, m);
        }
        protected override bool IsInputKey(Keys keyData) { return true; }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            Theme.HighQuality(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, Theme.Surface2, r, 8);
            Theme.DrawRound(g, Focused ? Theme.Accent : HasKey ? Theme.Hex("#355265") : Theme.Stroke, r, 8, Focused ? 1.7f : 1f);
            if (Focused)
            {
                // Animated-looking listening dot
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, 15, Height / 2f - 4, 8, 8);
                Theme.Text(g, HasKey ? KeyNames.Format(vk, mods) + "    （继续按键可更改）" : "正在监听键盘，请按下目标按键…", Font, HasKey ? Theme.TextColor : Theme.Muted, new RectangleF(32, 0, Width - 44, Height), Theme.Align(ContentAlignment.MiddleLeft));
            }
            else if (HasKey)
            {
                Theme.Text(g, KeyNames.Format(vk, mods), Font, Theme.TextColor, new RectangleF(16, 0, Width - 32, Height), Theme.Align(ContentAlignment.MiddleLeft));
                Theme.Text(g, "点击重新录入", Theme.Ui(8f), Theme.Faint, new RectangleF(Width - 126, 0, 110, Height), Theme.Align(ContentAlignment.MiddleRight));
            }
            else
            {
                Theme.Text(g, "点击此处，然后按下键盘上的按键…", Font, Theme.Muted, new RectangleF(16, 0, Width - 32, Height), Theme.Align(ContentAlignment.MiddleLeft));
            }
        }
    }

    public sealed class MacroPickerList : Control
    {
        private sealed class Item
        {
            public string Id, Name;
            public int Steps;
        }
        private readonly List<Item> items = new List<Item>();
        private int selected = -1;
        private int offset;
        private int hoverIndex = -1;
        public event EventHandler SelectionChanged;
        public string SelectedId { get { return selected >= 0 && selected < items.Count ? items[selected].Id : null; } }
        public MacroPickerList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface2;
            Font = Theme.Ui(9f);
            Cursor = Cursors.Hand;
            TabStop = false;
        }
        public void SetMacros(List<Macro> macros, string selectedId)
        {
            items.Clear();
            selected = -1;
            if (macros != null)
            {
                foreach (Macro m in macros)
                {
                    items.Add(new Item { Id = m.Id, Name = m.Name, Steps = m.Steps != null ? m.Steps.Count : 0 });
                }
            }
            for (int i = 0; i < items.Count; i++) if (items[i].Id == selectedId) { selected = i; break; }
            EnsureVisible();
            Invalidate();
        }
        public void SelectId(string id)
        {
            for (int i = 0; i < items.Count; i++) if (items[i].Id == id) { selected = i; EnsureVisible(); Invalidate(); break; }
        }
        private int VisibleRows { get { return Math.Max(1, Height / 34); } }
        private void EnsureVisible()
        {
            if (selected < 0) return;
            if (selected < offset) offset = selected;
            if (selected >= offset + VisibleRows) offset = selected - VisibleRows + 1;
            offset = Math.Max(0, Math.Min(Math.Max(0, items.Count - VisibleRows), offset));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = offset + e.Y / 34;
            int h = idx >= 0 && idx < items.Count ? idx : -1;
            if (h != hoverIndex) { hoverIndex = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int max = Math.Max(0, items.Count - VisibleRows);
            offset = Math.Max(0, Math.Min(max, offset - Math.Sign(e.Delta) * 2));
            Invalidate();
            base.OnMouseWheel(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = offset + e.Y / 34;
                if (idx >= 0 && idx < items.Count)
                {
                    selected = idx;
                    Invalidate();
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                }
            }
            base.OnMouseDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.HighQuality(g);
            Theme.FillRound(g, Theme.Surface2, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8);
            Theme.DrawRound(g, Theme.Stroke, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8);
            if (items.Count == 0)
            {
                Theme.Text(g, "当前配置还没有宏。点击下方「新建宏…」创建第一个动作序列。", Font, Theme.Muted, new RectangleF(16, 0, Width - 32, Height), Theme.Align(ContentAlignment.MiddleCenter));
                return;
            }
            Region old = g.Clip;
            g.SetClip(new RectangleF(2, 2, Width - 4, Height - 4));
            for (int row = 0; row <= VisibleRows; row++)
            {
                int idx = offset + row;
                if (idx >= items.Count) break;
                RectangleF rr = new RectangleF(4, 3 + row * 34, Width - 8, 30);
                if (idx == selected) Theme.FillRound(g, Theme.AccentDark, rr, 6);
                else if (idx == hoverIndex) Theme.FillRound(g, Theme.Surface3, rr, 6);
                Theme.DrawCheck(g, rr.X + 18, rr.Y + 15, idx == selected, idx == hoverIndex);
                Theme.Text(g, items[idx].Name, idx == selected ? Theme.Ui(9.25f, FontStyle.Bold) : Font, idx == selected ? Theme.Accent : Theme.TextColor, new RectangleF(rr.X + 36, rr.Y, rr.Width - 140, rr.Height), Theme.Align(ContentAlignment.MiddleLeft));
                Theme.Text(g, items[idx].Steps + " 步", Theme.Ui(8f), Theme.Muted, new RectangleF(rr.Right - 96, rr.Y, 80, rr.Height), Theme.Align(ContentAlignment.MiddleRight));
            }
            g.Clip = old;
            if (items.Count > VisibleRows)
            {
                float frac = Height / (float)(items.Count * 34);
                float thumbH = Math.Max(22, (Height - 8) * frac);
                float thumbY = 4 + (Height - 8 - thumbH) * offset / (float)Math.Max(1, items.Count - VisibleRows);
                Theme.FillRound(g, Theme.Accent, new RectangleF(Width - 7, thumbY, 3, thumbH), 1.5f);
            }
        }
    }

    public sealed class BindingDialog : Form
    {
        private readonly MainForm app;
        private readonly Profile profile;
        private readonly Source source;
        private readonly int layer;
        private readonly Binding original;
        private OutputType output;
        private readonly PulseButton[] typeButtons = new PulseButton[4];
        private readonly OutputType[] typeOrder = { OutputType.Key, OutputType.MouseButton, OutputType.WheelUp, OutputType.Macro };
        private readonly CaptureBox capture;
        private readonly PulseButton[] keyChips = new PulseButton[46];
        private readonly PulseButton[] mouseButtons = new PulseButton[5];
        private readonly PulseButton wheelUp, wheelDown, newMacroButton, editMacroButton;
        private readonly MacroPickerList macroList;
        private readonly Panel content;
        private readonly PulseButton[] modeButtons = new PulseButton[3];
        private readonly ActivationMode[] modeOrder = { ActivationMode.Hold, ActivationMode.Toggle, ActivationMode.Turbo };
        private readonly TextBox turboBox;
        private readonly Label turboLabel, modeHint, statusLabel;
        private readonly PulseButton saveButton, clearButton, cancelButton;
        private readonly ToolTip tip = new ToolTip();
        private int mouseCode;
        private int wheelDir = 1;
        private string macroId;
        private ActivationMode mode;
        private static readonly int[] CommonKeys = BuildCommonKeys();

        private static int[] BuildCommonKeys()
        {
            List<int> k = new List<int>();
            k.AddRange(new int[] { 0x20, 0x0D, 0x1B, 0x09, 0x08, 0x2E, 0x26, 0x28, 0x25, 0x27 });
            for (int c = 'A'; c <= 'Z'; c++) k.Add(c);
            for (int c = '1'; c <= '4'; c++) k.Add(c);
            return k.ToArray();
        }

        public Binding ResultBinding { get; private set; }

        public BindingDialog(Profile profile, Source source, int layer, Binding existing, MainForm app = null)
        {
            this.app = app;
            this.profile = profile;
            this.source = source;
            this.layer = layer;
            original = existing != null ? existing.Clone() : new Binding { Source = source };
            output = original.Output;
            mouseCode = original.Output == OutputType.MouseButton ? original.Code : 0;
            wheelDir = original.Output == OutputType.WheelDown ? -1 : 1;
            macroId = original.MacroId;
            mode = original.Mode;
            if (original.Output == OutputType.WheelUp) wheelDir = 1;
            if (original.Output == OutputType.WheelDown) wheelDir = -1;

            Text = "编辑映射 — " + SourceCatalog.Name(source);
            Font = Theme.Ui(9f);
            BackColor = Theme.Window;
            ForeColor = Theme.TextColor;
            ClientSize = new Size(620, 690);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = false;

            Label title = new Label { Text = "编辑映射", Font = Theme.Ui(15f, FontStyle.Bold), ForeColor = Theme.TextColor, BackColor = Theme.Window, AutoSize = true, Location = new Point(22, 18) };
            Label sub = new Label { Text = (layer == 1 ? "Shift 映射" : "基础映射") + "  /  " + SourceCatalog.Name(source), Font = Theme.Ui(9f), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = true, Location = new Point(24, 52) };
            Controls.Add(title); Controls.Add(sub);

            Label outLabel = new Label { Text = "映射输出类型", Font = Theme.Ui(9f, FontStyle.Bold), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = true, Location = new Point(23, 90) };
            Controls.Add(outLabel);
            string[] typeNames = { "键盘按键", "鼠标按键", "滚轮", "宏" };
            for (int i = 0; i < 4; i++)
            {
                PulseButton b = new PulseButton { Text = typeNames[i], ButtonKind = "segment", Compact = true, Size = new Size(139, 36), Location = new Point(22 + i * 144, 116), Radius = 8 };
                int captured = i;
                b.Click += delegate { SetOutputType(typeOrder[captured]); };
                typeButtons[i] = b;
                Controls.Add(b);
            }

            content = new Panel { Location = new Point(22, 164), Size = new Size(576, 288), BackColor = Theme.Surface };
            content.Paint += delegate(object s, PaintEventArgs e) { Theme.HighQuality(e.Graphics); Theme.DrawRound(e.Graphics, Theme.Stroke, new RectangleF(0.5f, 0.5f, content.Width - 1.5f, content.Height - 1.5f), 11); };
            Controls.Add(content);

            Label keyLabel = new Label { Text = "快捷键录入", Font = Theme.Ui(8.5f), ForeColor = Theme.Muted, BackColor = Theme.Surface, AutoSize = true, Location = new Point(18, 14) };
            content.Controls.Add(keyLabel);
            capture = new CaptureBox { Location = new Point(18, 38), Size = new Size(540, 48), Visible = false };
            if (original.Output == OutputType.Key) capture.SetKey(original.Code, original.Modifiers);
            content.Controls.Add(capture);
            Label commonLabel = new Label { Text = "常用按键（点击即可选择）", Font = Theme.Ui(8.5f), ForeColor = Theme.Muted, BackColor = Theme.Surface, AutoSize = true, Location = new Point(18, 100) };
            content.Controls.Add(commonLabel);
            for (int i = 0; i < CommonKeys.Length; i++)
            {
                int vk = CommonKeys[i];
                PulseButton chip = new PulseButton { Text = KeyNames.Name(vk), Font = Theme.Ui(8.25f, FontStyle.Bold), ButtonKind = "soft", Size = new Size(50, 29), Location = new Point(18 + (i % 10) * 54, 128 + (i / 10) * 31), Radius = 6 };
                chip.Click += delegate { capture.SetKey(vk, 0); capture.Focus(); };
                keyChips[i] = chip;
                content.Controls.Add(chip);
            }
            // Mouse buttons
            for (int i = 0; i < 5; i++)
            {
                int mc = i;
                PulseButton mb = new PulseButton { Text = KeyNames.MouseName(i), ButtonKind = "soft", Size = new Size(162, 44), Location = new Point(20 + (i % 3) * 178, 46 + (i / 3) * 56), Visible = false };
                mb.Click += delegate { mouseCode = mc; UpdateTypeSelection(); };
                mouseButtons[i] = mb;
                content.Controls.Add(mb);
            }
            wheelUp = new PulseButton { Text = "滚轮向上  ↑", ButtonKind = "soft", Size = new Size(252, 52), Location = new Point(22, 48), Visible = false };
            wheelDown = new PulseButton { Text = "滚轮向下  ↓", ButtonKind = "soft", Size = new Size(252, 52), Location = new Point(302, 48), Visible = false };
            wheelUp.Click += delegate { wheelDir = 1; UpdateTypeSelection(); };
            wheelDown.Click += delegate { wheelDir = -1; UpdateTypeSelection(); };
            content.Controls.Add(wheelUp); content.Controls.Add(wheelDown);
            macroList = new MacroPickerList { Location = new Point(18, 40), Size = new Size(540, 172), Visible = false };
            macroList.SelectionChanged += delegate { macroId = macroList.SelectedId; };
            content.Controls.Add(macroList);
            newMacroButton = new PulseButton { Text = "＋ 新建宏…", ButtonKind = "soft", Size = new Size(126, 34), Location = new Point(18, 224), Visible = false };
            editMacroButton = new PulseButton { Text = "编辑所选宏…", ButtonKind = "soft", Size = new Size(126, 34), Location = new Point(152, 224), Visible = false };
            newMacroButton.Click += delegate { CreateMacro(); };
            editMacroButton.Click += delegate { EditMacro(); };
            content.Controls.Add(newMacroButton); content.Controls.Add(editMacroButton);

            Label modeTitle = new Label { Text = "触发方式", Font = Theme.Ui(9f, FontStyle.Bold), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = true, Location = new Point(23, 470) };
            Controls.Add(modeTitle);
            string[] modeNames = { "按住 (Hold)", "连发锁定 (Toggle)", "按住连发 (Turbo)" };
            for (int i = 0; i < 3; i++)
            {
                PulseButton mb = new PulseButton { Text = modeNames[i], ButtonKind = "segment", Compact = true, Size = new Size(150, 36), Location = new Point(22 + i * 155, 496), Radius = 8 };
                int captured = i;
                mb.Click += delegate { mode = modeOrder[captured]; UpdateModeSelection(); };
                modeButtons[i] = mb;
                Controls.Add(mb);
            }
            turboLabel = new Label { Text = "连发频率 (Hz)", Font = Theme.Ui(8.75f), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = true, Location = new Point(406, 505), Visible = false };
            Controls.Add(turboLabel);
            turboBox = new TextBox { Text = original.TurboHz.ToString(), Font = Theme.Ui(9.5f, FontStyle.Bold), BackColor = Theme.Surface2, ForeColor = Theme.TextColor, BorderStyle = BorderStyle.FixedSingle, Location = new Point(516, 501), Width = 56, TextAlign = HorizontalAlignment.Center, Visible = false, MaxLength = 2 };
            Controls.Add(turboBox);
            modeHint = new Label { Font = Theme.Ui(8.5f), ForeColor = Theme.Faint, BackColor = Theme.Window, AutoSize = false, Location = new Point(24, 544), Size = new Size(574, 38) };
            Controls.Add(modeHint);
            statusLabel = new Label { Font = Theme.Ui(8.5f), ForeColor = Theme.Red, BackColor = Theme.Window, AutoSize = false, Location = new Point(24, 594), Size = new Size(570, 22), Text = "" };
            Controls.Add(statusLabel);

            clearButton = new PulseButton { Text = "清除映射", ButtonKind = "danger", Size = new Size(112, 40), Location = new Point(22, 630) };
            cancelButton = new PulseButton { Text = "取消", Size = new Size(88, 40), Location = new Point(400, 630) };
            saveButton = new PulseButton { Text = "保存映射", ButtonKind = "primary", Size = new Size(100, 40), Location = new Point(498, 630) };
            clearButton.Visible = existing != null && existing.Output != OutputType.None;
            clearButton.Click += delegate { ResultBinding = null; DialogResult = DialogResult.Abort; };
            cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; };
            saveButton.Click += delegate { Save(); };
            clearButton.DialogResult = DialogResult.Abort; cancelButton.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { clearButton, cancelButton, saveButton });
            CancelButton = cancelButton;
            tip.SetToolTip(turboBox, "每秒连发次数，范围 1–50 Hz。");

            if (output == OutputType.None) output = OutputType.Key;
            if (output == OutputType.Macro)
            {
                macroList.SetMacros(profile.Macros, macroId);
                if (string.IsNullOrEmpty(macroId)) macroId = macroList.SelectedId;
            }
            UpdateTypeSelection();
            UpdateModeSelection();
            Shown += delegate { if (output == OutputType.Key) capture.Focus(); };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capture != null && capture.Visible && capture.Focused)
            {
                capture.SetFromKeyData(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SetOutputType(OutputType t)
        {
            output = t;
            statusLabel.Text = "";
            if (t == OutputType.Key && !capture.HasKey) { /* wait for user */ }
            if (t == OutputType.Macro)
            {
                macroList.SetMacros(profile.Macros, macroId);
                if (string.IsNullOrEmpty(macroId)) macroId = macroList.SelectedId;
            }
            UpdateTypeSelection();
            if (t == OutputType.Key && Visible) capture.Focus();
        }

        private void UpdateTypeSelection()
        {
            for (int i = 0; i < 4; i++) typeButtons[i].Checked = typeOrder[i] == output || (output == OutputType.WheelDown && typeOrder[i] == OutputType.WheelUp);
            bool key = output == OutputType.Key, mouse = output == OutputType.MouseButton, wheel = output == OutputType.WheelUp || output == OutputType.WheelDown, macro = output == OutputType.Macro;
            capture.Visible = key;
            foreach (PulseButton c in keyChips) if (c != null) c.Visible = key;
            for (int i = 0; i < mouseButtons.Length; i++)
            {
                PulseButton m = mouseButtons[i];
                if (m == null) continue;
                m.Visible = mouse; m.Checked = mouse && i == mouseCode;
            }
            wheelUp.Visible = wheel; wheelDown.Visible = wheel;
            wheelUp.Checked = wheel && wheelDir == 1; wheelDown.Checked = wheel && wheelDir == -1;
            macroList.Visible = macro; newMacroButton.Visible = macro; editMacroButton.Visible = macro;
            foreach (PulseButton b in typeButtons) if (b != null) b.Invalidate();
            foreach (PulseButton b in mouseButtons) if (b != null) b.Invalidate();
            if (wheelUp != null) wheelUp.Invalidate();
            if (wheelDown != null) wheelDown.Invalidate();
            content.Invalidate();
            if (key && Visible) capture.Focus();
        }

        private void UpdateModeSelection()
        {
            for (int i = 0; i < 3; i++) { modeButtons[i].Checked = modeOrder[i] == mode; modeButtons[i].Invalidate(); }
            bool turbo = mode == ActivationMode.Turbo;
            turboLabel.Visible = turbo; turboBox.Visible = turbo;
            if (mode == ActivationMode.Toggle) modeHint.Text = "按一下开始连发并锁定，松开手柄后仍持续；再按同一手柄键停止。停止映射或切换配置会复位。";
            else if (mode == ActivationMode.Turbo) modeHint.Text = "按住手柄键期间自动连发，松开立即停止。右侧可设置 1–50 Hz 的连发频率。";
            else modeHint.Text = "按住手柄键时保持按下，松开即释放。这是最常用的映射方式。";
            if (output == OutputType.WheelUp || output == OutputType.WheelDown)
            {
                // Wheel events are discrete notches; mode selection still allowed but only Hold is meaningful.
            }
        }

        private void CreateMacro()
        {
            if (profile.Macros.Count >= Limits.MaxMacros) { statusLabel.Text = "宏数量已达上限（" + Limits.MaxMacros + " 个）。"; return; }
            Macro m = new Macro();
            using (MacroEditorDialog dlg = new MacroEditorDialog(m))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    profile.Macros.Add(dlg.ResultMacro);
                    macroId = dlg.ResultMacro.Id;
                    macroList.SetMacros(profile.Macros, macroId);
                    statusLabel.Text = "";
                    // Persist the newly created macro immediately so cancelling the binding still keeps it.
                    try { app.CommitProfile(); } catch { }
                }
            }
        }

        private void EditMacro()
        {
            Macro m = profile.FindMacro(macroId);
            if (m == null) { statusLabel.Text = "请先选择一个宏。"; return; }
            using (MacroEditorDialog dlg = new MacroEditorDialog(m))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    int idx = profile.Macros.IndexOf(m);
                    if (idx >= 0) profile.Macros[idx] = dlg.ResultMacro;
                    macroId = dlg.ResultMacro.Id;
                    macroList.SetMacros(profile.Macros, macroId);
                    try { app.CommitProfile(); } catch { }
                }
            }
        }

        private void Save()
        {
            Binding b = new Binding { Source = source, Mode = mode, TurboHz = original.TurboHz, Code = 0, Modifiers = 0, MacroId = "" };
            if (output == OutputType.Key)
            {
                if (!capture.HasKey) { statusLabel.Text = "请先录入或选择一个键盘按键。"; capture.Focus(); return; }
                b.Output = OutputType.Key; b.Code = capture.VirtualKey; b.Modifiers = capture.Modifiers;
            }
            else if (output == OutputType.MouseButton)
            {
                b.Output = OutputType.MouseButton; b.Code = mouseCode;
            }
            else if (output == OutputType.WheelUp || output == OutputType.WheelDown)
            {
                b.Output = wheelDir == 1 ? OutputType.WheelUp : OutputType.WheelDown;
                b.Mode = ActivationMode.Hold; // Wheel emits discrete notches on press.
            }
            else if (output == OutputType.Macro)
            {
                Macro m = profile.FindMacro(macroId);
                if (m == null) { statusLabel.Text = "请先选择或新建一个宏。"; return; }
                if (m.Steps == null || m.Steps.Count == 0) { statusLabel.Text = "所选宏没有步骤，请先编辑宏并添加步骤。"; return; }
                b.Output = OutputType.Macro; b.MacroId = macroId; b.Mode = ActivationMode.Hold;
            }
            if (mode == ActivationMode.Turbo)
            {
                int hz;
                if (!int.TryParse(turboBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hz) || hz < 1 || hz > 50)
                {
                    statusLabel.Text = "连发频率必须是 1 到 50 之间的整数。"; turboBox.Focus(); turboBox.SelectAll(); return;
                }
                b.TurboHz = hz;
            }
            else
            {
                int keep;
                b.TurboHz = int.TryParse(turboBox.Text.Trim(), out keep) && keep >= 1 && keep <= 50 ? keep : 10;
            }
            ResultBinding = b;
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>
    /// Explicit manager for Shift activators. Users pick which inputs enter the Shift layer;
    /// the dialog explains that activators themselves produce no output.
    /// </summary>
    public sealed class ShiftManagerDialog : Form
    {
        private readonly Profile profile;
        private readonly bool[] chosen = new bool[Limits.SourceCount];
        private readonly ToolTip tip = new ToolTip();
        private readonly PulseButton saveButton, cancelButton;
        private readonly Label countLabel;
        private readonly Panel grid;
        private readonly string[] groups = { "ABXY", "肩键与扳机", "菜单与摇杆按压", "方向键", "左摇杆方向", "右摇杆方向" };
        private readonly RectangleF[] chipRects = new RectangleF[Limits.SourceCount];
        private int hoverIndex = -1;
        private int pressedIndex = -1;
        private readonly List<RectangleF> clearRects = new List<RectangleF>();

        public List<Source> SelectedSources
        {
            get
            {
                List<Source> list = new List<Source>();
                foreach (Source s in SourceCatalog.Ordered) if (chosen[(int)s]) list.Add(s);
                return list;
            }
        }

        public ShiftManagerDialog(Profile profile)
        {
            this.profile = profile;
            foreach (Source s in profile.ShiftActivators) chosen[(int)s] = true;
            Text = "Shift 激活键";
            Font = Theme.Ui(9f);
            BackColor = Theme.Window;
            ForeColor = Theme.TextColor;
            ClientSize = new Size(668, 602);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;

            Label title = new Label { Text = "Shift 激活键", Font = Theme.Ui(15f, FontStyle.Bold), ForeColor = Theme.TextColor, BackColor = Theme.Window, AutoSize = true, Location = new Point(22, 16) };
            Controls.Add(title);
            Label intro = new Label
            {
                Text = "选择哪些输入用来切换到 Shift 映射。按住这些输入时，其他输入使用「Shift 映射」中的输出；\n松开后恢复「基础映射」。激活键本身不产生键盘或鼠标输出。",
                Font = Theme.Ui(8.75f), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = false, Location = new Point(24, 52), Size = new Size(620, 44)
            };
            Controls.Add(intro);

            // A visual preview of the panel with clickable chips, laid out by group.
            grid = new Panel { Location = new Point(22, 104), Size = new Size(624, 392), BackColor = Theme.Surface };
            grid.Paint += PaintGrid;
            grid.MouseMove += GridMouseMove;
            grid.MouseLeave += delegate { hoverIndex = -1; grid.Cursor = Cursors.Default; grid.Invalidate(); };
            grid.MouseDown += GridMouseDown;
            Controls.Add(grid);
            tip.InitialDelay = 250; tip.AutoPopDelay = 8000;
            tip.SetToolTip(grid, "点击输入切换是否作为 Shift 激活键。紫色标记表示已选为激活键。");

            countLabel = new Label { Font = Theme.Ui(8.5f), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = false, Location = new Point(24, 507), Size = new Size(620, 22), Text = "" };
            Controls.Add(countLabel);
            Label warning = new Label { Font = Theme.Ui(8.25f), ForeColor = Theme.Faint, BackColor = Theme.Window, AutoSize = false, Location = new Point(24, 530), Size = new Size(620, 22), Text = "提示：新设为激活键的输入会移除它原有的普通输出；取消激活键后可在基础映射中重新分配。" };
            Controls.Add(warning);

            cancelButton = new PulseButton { Text = "取消", Size = new Size(88, 40), Location = new Point(456, 556) };
            saveButton = new PulseButton { Text = "保存设置", ButtonKind = "primary", Size = new Size(100, 40), Location = new Point(552, 556) };
            cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; };
            saveButton.Click += delegate { DialogResult = DialogResult.OK; };
            Controls.Add(cancelButton); Controls.Add(saveButton);
            CancelButton = cancelButton;
            AcceptButton = saveButton;
            UpdateCount();
        }

        private void UpdateCount()
        {
            int n = 0;
            foreach (bool b in chosen) if (b) n++;
            countLabel.Text = n == 0 ? "尚未选择激活键。选择至少一个输入后，Shift 映射才会生效。" : "已选择 " + n + " 个 Shift 激活键：" + string.Join("、", SelectedSources.ConvertAll(delegate(Source s) { return SourceCatalog.Name(s); }).ToArray());
            countLabel.ForeColor = n == 0 ? Theme.Faint : Theme.Violet;
        }

        private void LayoutChips()
        {
            // Three columns, grouped rows. Positions are fixed relative to the panel.
            int y = 16;
            float[] colX = { 16, 220, 424 };
            // Row 1: ABXY (4 chips in 2x2)
            AddChip(Source.Y, colX[0] + 56, y + 2, 68, 28);
            AddChip(Source.X, colX[0] + 4, y + 36, 68, 28);
            AddChip(Source.B, colX[0] + 108, y + 36, 68, 28);
            AddChip(Source.A, colX[0] + 56, y + 70, 68, 28);
            // Row 1: shoulders/triggers (4 in 2x2)
            AddChip(Source.LeftTrigger, colX[1] + 4, y + 2, 84, 28);
            AddChip(Source.RightTrigger, colX[1] + 94, y + 2, 84, 28);
            AddChip(Source.LeftShoulder, colX[1] + 4, y + 36, 84, 28);
            AddChip(Source.RightShoulder, colX[1] + 94, y + 36, 84, 28);
            // Row 1: menu and stick clicks (4 in 2x2)
            AddChip(Source.Back, colX[2] + 4, y + 2, 84, 28);
            AddChip(Source.Start, colX[2] + 94, y + 2, 84, 28);
            AddChip(Source.LeftThumb, colX[2] + 4, y + 36, 84, 28);
            AddChip(Source.RightThumb, colX[2] + 94, y + 36, 84, 28);
            y += 122;
            // D-pad: 3x3 cross in column 0
            AddChip(Source.DPadUp, colX[0] + 58, y + 2, 60, 28);
            AddChip(Source.DPadLeft, colX[0] + 4, y + 36, 60, 28);
            AddChip(Source.DPadDown, colX[0] + 58, y + 70, 60, 28);
            AddChip(Source.DPadRight, colX[0] + 112, y + 36, 60, 28);
            // Left stick directions in column 1
            AddChip(Source.LeftStickUp, colX[1] + 58, y + 2, 60, 28);
            AddChip(Source.LeftStickLeft, colX[1] + 4, y + 36, 60, 28);
            AddChip(Source.LeftStickDown, colX[1] + 58, y + 70, 60, 28);
            AddChip(Source.LeftStickRight, colX[1] + 112, y + 36, 60, 28);
            // Right stick directions in column 2
            AddChip(Source.RightStickUp, colX[2] + 58, y + 2, 60, 28);
            AddChip(Source.RightStickLeft, colX[2] + 4, y + 36, 60, 28);
            AddChip(Source.RightStickDown, colX[2] + 58, y + 70, 60, 28);
            AddChip(Source.RightStickRight, colX[2] + 112, y + 36, 60, 28);
        }

        private void AddChip(Source s, float x, float y, float w, float h)
        {
            chipRects[(int)s] = new RectangleF(x, y, w, h);
        }

        private void GridMouseMove(object sender, MouseEventArgs e)
        {
            int h = -1;
            for (int i = 0; i < Limits.SourceCount; i++) if (chipRects[i].Width > 0 && chipRects[i].Contains(e.Location)) { h = i; break; }
            if (h != hoverIndex) { hoverIndex = h; ((Control)sender).Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; ((Control)sender).Invalidate(); }
        }

        private void GridMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < Limits.SourceCount; i++)
            {
                if (chipRects[i].Width > 0 && chipRects[i].Contains(e.Location))
                {
                    chosen[i] = !chosen[i];
                    UpdateCount();
                    ((Control)sender).Invalidate();
                    return;
                }
            }
        }

        private void PaintGrid(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            Theme.HighQuality(g);
            LayoutChips();
            RectangleF border = new RectangleF(0.5f, 0.5f, 623, 391);
            Theme.DrawRound(g, Theme.Stroke, border, 11);
            Font head = Theme.Ui(8.25f, FontStyle.Bold), small = Theme.Ui(8f);
            Theme.Text(g, "面部按键", head, Theme.Faint, 32, 6);
            Theme.Text(g, "肩键 / 扳机", head, Theme.Faint, 236, 6);
            Theme.Text(g, "菜单 / 摇杆按压", head, Theme.Faint, 440, 6);
            Theme.Text(g, "方向键", head, Theme.Faint, 32, 132);
            Theme.Text(g, "左摇杆方向", head, Theme.Faint, 236, 132);
            Theme.Text(g, "右摇杆方向", head, Theme.Faint, 440, 132);
            for (int i = 0; i < Limits.SourceCount; i++)
            {
                RectangleF r = chipRects[i];
                if (r.Width <= 0) continue;
                Source s = (Source)i;
                bool on = chosen[i], hover = hoverIndex == i;
                Color fill = on ? Theme.VioletDark : hover ? Theme.Surface3 : Theme.Surface2;
                Color line = on ? Theme.Violet : hover ? Theme.Hex("#4B6378") : Theme.Stroke;
                Color ink = on ? Theme.Violet : Theme.TextColor;
                Theme.FillRound(g, fill, r, 7);
                Theme.DrawRound(g, line, r, 7, on ? 1.5f : 1f);
                if (on)
                {
                    using (SolidBrush b = new SolidBrush(Theme.Violet)) g.FillEllipse(b, r.X + 8, r.Y + r.Height / 2f - 2.5f, 5, 5);
                }
                StringFormat f = Theme.Align(ContentAlignment.MiddleCenter);
                string label = SourceCatalog.ShortName(s);
                if (label.Length > 6) label = label.Replace("D-Pad ", "").Replace(" 摇杆 ", "摇杆");
                Theme.Text(g, label, on ? Theme.Ui(8.25f, FontStyle.Bold) : small, ink, r, f);
                f.Dispose();
            }
            using (Pen p = new Pen(Theme.StrokeSoft, 1f)) g.DrawLine(p, 16, 286, 608, 286);
            Theme.Text(g, "选中项以紫色显示；再次点击可取消。扳机与摇杆方向达到阈值时进入 Shift 映射。", small, Theme.Muted, new RectangleF(16, 294, 592, 24), Theme.Align(ContentAlignment.MiddleLeft));
            Theme.Text(g, "每个配置独立保存激活键；至少选择一个，才能使用 Shift 映射。", small, Theme.Faint, new RectangleF(16, 322, 592, 24), Theme.Align(ContentAlignment.MiddleLeft));
        }
    }

    public sealed class MacroEditorDialog : Form
    {
        private readonly Macro original;
        private readonly List<MacroStep> steps = new List<MacroStep>();
        private int selected = -1;
        private int listOffset;
        private int hoverIndex = -1;
        private readonly Panel listPanel, editorPanel;
        private readonly TextBox nameBox, repeatBox, holdBox, delayBox;
        private readonly PulseCheck loopCheck;
        private readonly PulseButton upButton, downButton, delButton, keyTypeButton, mouseTypeButton, updateButton, addButton, saveButton, cancelButton;
        private readonly CaptureBox capture;
        private readonly PulseButton[] mouseButtons = new PulseButton[5];
        private readonly Label statusLabel;
        private readonly ToolTip tip = new ToolTip();
        private OutputType editType = OutputType.Key;
        private int editMouse = 0;
        private const int RowH = 36;
        public Macro ResultMacro { get; private set; }

        public MacroEditorDialog(Macro source)
        {
            original = source != null ? source.Clone() : new Macro();
            foreach (MacroStep s in original.Steps) steps.Add(new MacroStep { Output = s.Output, Code = s.Code, Modifiers = s.Modifiers, HoldMs = s.HoldMs, DelayMs = s.DelayMs });
            Text = "宏编辑器 — " + original.Name;
            Font = Theme.Ui(9f);
            BackColor = Theme.Window; ForeColor = Theme.TextColor;
            ClientSize = new Size(700, 744);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;

            Label title = new Label { Text = "宏编辑器", Font = Theme.Ui(15f, FontStyle.Bold), ForeColor = Theme.TextColor, BackColor = Theme.Window, AutoSize = true, Location = new Point(22, 18) };
            Label sub = new Label { Text = "把多个键盘 / 鼠标动作编排成一个可绑定到手柄按键的序列。", Font = Theme.Ui(8.75f), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = true, Location = new Point(24, 50) };
            Controls.Add(title); Controls.Add(sub);
            Controls.Add(MakeLabel("宏名称", 24, 88));
            nameBox = MakeBox(92, 84, 260, original.Name, 48);
            Controls.Add(nameBox);
            Controls.Add(MakeLabel("重复次数", 376, 88));
            repeatBox = MakeBox(458, 84, 54, original.Repeat.ToString(), 2);
            repeatBox.TextAlign = HorizontalAlignment.Center;
            Controls.Add(repeatBox);
            loopCheck = new PulseCheck { Visible = false };
            Label modeLabel = MakeLabel("循环方式", 24, 126);
            Controls.Add(modeLabel);
            // One-shot / hold-to-loop / toggle-to-loop modes are mutually exclusive.
            loopModes = new PulseButton[3];
            string[] loopNames = { "单次执行", "按住循环", "按一下循环 · 再按停止" };
            int[] loopWidths = { 112, 112, 190 };
            int lx = 92;
            for (int i = 0; i < loopNames.Length; i++)
            {
                PulseButton lb = new PulseButton { Text = loopNames[i], ButtonKind = "segment", Compact = true, Size = new Size(loopWidths[i], 32), Location = new Point(lx, 121), Radius = 7 };
                int modeIndex = i;
                lb.Click += delegate { SetLoopMode(modeIndex); };
                loopModes[i] = lb;
                Controls.Add(lb);
                lx += loopWidths[i] + 8;
            }
            loopHint = new Label { Font = Theme.Ui(8.25f), ForeColor = Theme.Faint, BackColor = Theme.Window, AutoSize = false, Location = new Point(24, 156), Size = new Size(652, 20) };
            Controls.Add(loopHint);
            Label seqLabel = MakeLabel("动作序列（从上到下执行）", 24, 179);
            Controls.Add(seqLabel);
            if (original.LoopToggle) loopMode = 2; else if (original.LoopWhileHeld) loopMode = 1; else loopMode = 0;

            listPanel = new Panel { Location = new Point(22, 208), Size = new Size(532, 258), BackColor = Theme.Surface };
            listPanel.Paint += PaintList;
            listPanel.MouseDown += ListMouseDown;
            listPanel.MouseMove += ListMouseMove;
            listPanel.MouseLeave += delegate { if (hoverIndex != -1) { hoverIndex = -1; listPanel.Invalidate(); } };
            listPanel.MouseWheel += delegate(object s, MouseEventArgs e) { ScrollList(-Math.Sign(e.Delta) * 2); };
            listPanel.Resize += delegate { listPanel.Invalidate(); };
            Controls.Add(listPanel);
            upButton = new PulseButton { Text = "↑  上移", ButtonKind = "soft", Size = new Size(112, 36), Location = new Point(566, 208) };
            downButton = new PulseButton { Text = "↓  下移", ButtonKind = "soft", Size = new Size(112, 36), Location = new Point(566, 250) };
            delButton = new PulseButton { Text = "删除所选", ButtonKind = "danger", Size = new Size(112, 36), Location = new Point(566, 292) };
            upButton.Click += delegate { MoveSelected(-1); };
            downButton.Click += delegate { MoveSelected(1); };
            delButton.Click += delegate { DeleteSelected(); };
            Controls.AddRange(new Control[] { upButton, downButton, delButton });

            editorPanel = new Panel { Location = new Point(22, 480), Size = new Size(656, 190), BackColor = Theme.Surface };
            editorPanel.Paint += delegate(object s, PaintEventArgs e) { Theme.HighQuality(e.Graphics); Theme.DrawRound(e.Graphics, Theme.Stroke, new RectangleF(0.5f, 0.5f, editorPanel.Width - 1.5f, editorPanel.Height - 1.5f), 11); };
            Controls.Add(editorPanel);
            Label editTitle = MakeLabel("步骤内容", 16, 12); editTitle.BackColor = Theme.Surface; editTitle.ForeColor = Theme.Muted;
            editorPanel.Controls.Add(editTitle);
            keyTypeButton = new PulseButton { Text = "键盘按键", ButtonKind = "segment", Compact = true, Size = new Size(98, 32), Location = new Point(96, 7), Radius = 7 };
            mouseTypeButton = new PulseButton { Text = "鼠标按键", ButtonKind = "segment", Compact = true, Size = new Size(98, 32), Location = new Point(200, 7), Radius = 7 };
            keyTypeButton.Click += delegate { SetEditType(OutputType.Key); };
            mouseTypeButton.Click += delegate { SetEditType(OutputType.MouseButton); };
            editorPanel.Controls.Add(keyTypeButton); editorPanel.Controls.Add(mouseTypeButton);
            Label keyLab = MakeLabel("按键", 18, 65); keyLab.BackColor = Theme.Surface; keyLab.ForeColor = Theme.Muted;
            editorPanel.Controls.Add(keyLab);
            capture = new CaptureBox { Location = new Point(68, 48), Size = new Size(300, 44) };
            capture.SetKey(0x20, 0);
            editorPanel.Controls.Add(capture);
            for (int i = 0; i < 5; i++)
            {
                int mc = i;
                PulseButton mb = new PulseButton { Text = KeyNames.MouseName(i).Replace("鼠标", ""), Font = Theme.Ui(8.5f, FontStyle.Bold), ButtonKind = "soft", Size = new Size(64, 36), Location = new Point(68 + i * 70, 53), Radius = 6, Visible = false };
                mb.Click += delegate { editMouse = mc; UpdateEditTypeButtons(); };
                mouseButtons[i] = mb;
                editorPanel.Controls.Add(mb);
            }
            Label holdLab = MakeLabel("按住 (ms)", 18, 114); holdLab.BackColor = Theme.Surface; holdLab.ForeColor = Theme.Muted;
            Label delayLab = MakeLabel("间隔 (ms)", 196, 114); delayLab.BackColor = Theme.Surface; delayLab.ForeColor = Theme.Muted;
            editorPanel.Controls.Add(holdLab); editorPanel.Controls.Add(delayLab);
            holdBox = MakeBox(100, 108, 76, "50", 5); holdBox.BackColor = Theme.Surface2;
            delayBox = MakeBox(278, 108, 76, "60", 5); delayBox.BackColor = Theme.Surface2;
            editorPanel.Controls.Add(holdBox); editorPanel.Controls.Add(delayBox);
            Label rangeHint = MakeLabel("按住 ≥ 5 ms · 间隔 ≥ 0 ms", 382, 114); rangeHint.BackColor = Theme.Surface; rangeHint.ForeColor = Theme.Faint; rangeHint.Font = Theme.Ui(8.25f);
            editorPanel.Controls.Add(rangeHint);
            updateButton = new PulseButton { Text = "更新所选步骤", ButtonKind = "soft", Compact = true, Size = new Size(138, 34), Location = new Point(16, 147), Radius = 7 };
            addButton = new PulseButton { Text = "＋ 添加为新步骤", ButtonKind = "primary", Compact = true, Size = new Size(142, 34), Location = new Point(164, 147), Radius = 7 };
            statusLabel = new Label { Font = Theme.Ui(8.25f), ForeColor = Theme.Accent, BackColor = Theme.Surface, AutoSize = false, Location = new Point(322, 147), Size = new Size(320, 34), TextAlign = ContentAlignment.MiddleLeft };
            editorPanel.Controls.AddRange(new Control[] { updateButton, addButton, statusLabel });
            updateButton.Click += delegate { UpdateSelected(); };
            addButton.Click += delegate { AddNew(); };

            cancelButton = new PulseButton { Text = "取消", Size = new Size(88, 40), Location = new Point(482, 688) };
            saveButton = new PulseButton { Text = "保存宏", ButtonKind = "primary", Size = new Size(100, 40), Location = new Point(580, 688) };
            cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; };
            saveButton.Click += delegate { Save(); };
            Controls.Add(cancelButton); Controls.Add(saveButton);
            Label foot = new Label { Text = "提示：循环方式决定按键如何开始与停止执行；按住时间和间隔时间在下方每个步骤中设置。", Font = Theme.Ui(8.25f), ForeColor = Theme.Faint, BackColor = Theme.Window, AutoSize = false, Location = new Point(24, 688), Size = new Size(448, 40), TextAlign = ContentAlignment.MiddleLeft };
            Controls.Add(foot);
            CancelButton = cancelButton;
            tip.InitialDelay = 350;
            tip.AutoPopDelay = 9000;
            tip.SetToolTip(holdBox, "步骤触发后保持按下的时长，单位毫秒。");
            tip.SetToolTip(delayBox, "松开本步骤后到下一步骤开始前的等待时间，单位毫秒。");
            tip.SetToolTip(this, "");
            tip.SetToolTip(upButton, "把当前选中的步骤向上移动一位。");
            tip.SetToolTip(downButton, "把当前选中的步骤向下移动一位。");
            Shown += delegate { nameBox.Focus(); nameBox.SelectAll(); };
            if (steps.Count > 0) SelectStep(0);
            UpdateEditTypeButtons();
            UpdateLoopMode();
        }

        private int loopMode;
        private readonly PulseButton[] loopModes;
        private readonly Label loopHint;

        private void SetLoopMode(int modeIndex)
        {
            loopMode = Math.Max(0, Math.Min(2, modeIndex));
            UpdateLoopMode();
        }

        private void UpdateLoopMode()
        {
            for (int i = 0; i < loopModes.Length; i++)
            {
                loopModes[i].Checked = i == loopMode;
                loopModes[i].Invalidate();
            }
            if (loopMode == 2)
            {
                loopHint.Text = "按一下绑定的手柄键开始循环，松开手柄也会继续；再按同一键停止。停止映射、切换配置或拔掉手柄会立即复位。";
                loopHint.ForeColor = Theme.Accent;
            }
            else if (loopMode == 1)
            {
                loopHint.Text = "按住绑定的手柄键期间循环执行步骤；松开手柄立即停止并释放当前步骤的按键。";
                loopHint.ForeColor = Theme.Faint;
            }
            else
            {
                loopHint.Text = "按一次绑定键，按下方设定的重复次数执行完整序列（默认 1 次）；不循环。";
                loopHint.ForeColor = Theme.Faint;
            }
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            return new Label { Text = text, Font = Theme.Ui(8.75f), ForeColor = Theme.Muted, BackColor = Theme.Window, AutoSize = true, Location = new Point(x, y) };
        }

        private static TextBox MakeBox(int x, int y, int width, string text, int maxLength)
        {
            return new TextBox { Text = text, Font = Theme.Ui(9.5f), BackColor = Theme.Surface2, ForeColor = Theme.TextColor, BorderStyle = BorderStyle.FixedSingle, Location = new Point(x, y), Width = width, MaxLength = maxLength };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capture != null && capture.Visible && capture.Focused)
            {
                capture.SetFromKeyData(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private int VisibleRows { get { return Math.Max(1, (listPanel.Height - 8) / RowH); } }

        private void ScrollList(int delta)
        {
            int max = Math.Max(0, steps.Count - VisibleRows);
            listOffset = Math.Max(0, Math.Min(max, listOffset + delta));
            listPanel.Invalidate();
        }

        private void SelectStep(int idx)
        {
            if (idx < 0 || idx >= steps.Count) return;
            selected = idx;
            MacroStep s = steps[idx];
            SetEditType(s.Output == OutputType.MouseButton ? OutputType.MouseButton : OutputType.Key, false);
            if (s.Output == OutputType.MouseButton) { editMouse = s.Code; UpdateEditTypeButtons(); }
            else capture.SetKey(s.Code, s.Modifiers);
            holdBox.Text = s.HoldMs.ToString();
            delayBox.Text = s.DelayMs.ToString();
            if (selected < listOffset) listOffset = selected;
            if (selected >= listOffset + VisibleRows) listOffset = selected - VisibleRows + 1;
            statusLabel.ForeColor = Theme.Accent;
            statusLabel.Text = "已选择第 " + (selected + 1) + " 步";
            listPanel.Invalidate();
        }

        private void SetEditType(OutputType t, bool clearStatus = true)
        {
            editType = t == OutputType.MouseButton ? OutputType.MouseButton : OutputType.Key;
            UpdateEditTypeButtons();
            if (clearStatus) { statusLabel.Text = ""; }
        }

        private void UpdateEditTypeButtons()
        {
            bool key = editType == OutputType.Key;
            keyTypeButton.Checked = key; mouseTypeButton.Checked = !key;
            keyTypeButton.Invalidate(); mouseTypeButton.Invalidate();
            capture.Visible = key;
            for (int i = 0; i < mouseButtons.Length; i++)
            {
                mouseButtons[i].Visible = !key;
                mouseButtons[i].Checked = !key && i == editMouse;
                mouseButtons[i].Invalidate();
            }
        }

        private bool ReadFields(out int hold, out int delay)
        {
            hold = 0; delay = 0;
            if (!int.TryParse(holdBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hold) || hold < 5 || hold > 60000)
            { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "按住时间需为 5–60000 ms"; return false; }
            if (!int.TryParse(delayBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out delay) || delay < 0 || delay > 60000)
            { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "间隔需为 0–60000 ms"; return false; }
            return true;
        }

        private MacroStep BuildStep()
        {
            if (editType == OutputType.Key && !capture.HasKey) { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "请先录入一个键盘按键"; return null; }
            int hold, delay;
            if (!ReadFields(out hold, out delay)) return null;
            MacroStep s = new MacroStep { Output = editType, HoldMs = hold, DelayMs = delay };
            if (editType == OutputType.Key) { s.Code = capture.VirtualKey; s.Modifiers = capture.Modifiers; }
            else { s.Code = editMouse; s.Modifiers = 0; }
            return s;
        }

        private void UpdateSelected()
        {
            if (selected < 0 || selected >= steps.Count) { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "请先在列表中点击选择要更新的步骤"; return; }
            MacroStep s = BuildStep();
            if (s == null) return;
            steps[selected] = s;
            statusLabel.ForeColor = Theme.Accent;
            statusLabel.Text = "已更新第 " + (selected + 1) + " 步";
            listPanel.Invalidate();
        }

        private void AddNew()
        {
            if (steps.Count >= Limits.MaxSteps) { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "步骤数量已达上限（" + Limits.MaxSteps + " 步）"; return; }
            MacroStep s = BuildStep();
            if (s == null) return;
            steps.Add(s);
            selected = steps.Count - 1;
            if (selected >= listOffset + VisibleRows) listOffset = selected - VisibleRows + 1;
            statusLabel.ForeColor = Theme.Accent;
            statusLabel.Text = "已添加第 " + steps.Count + " 步";
            listPanel.Invalidate();
        }

        private void MoveSelected(int dir)
        {
            if (selected < 0 || selected >= steps.Count) return;
            int other = selected + dir;
            if (other < 0 || other >= steps.Count) return;
            MacroStep tmp = steps[selected]; steps[selected] = steps[other]; steps[other] = tmp;
            selected = other;
            if (selected < listOffset) listOffset = selected;
            if (selected >= listOffset + VisibleRows) listOffset = selected - VisibleRows + 1;
            statusLabel.ForeColor = Theme.Accent;
            statusLabel.Text = "已移动到第 " + (selected + 1) + " 步";
            listPanel.Invalidate();
        }

        private void DeleteSelected()
        {
            if (selected < 0 || selected >= steps.Count) return;
            int removed = selected;
            steps.RemoveAt(removed);
            if (steps.Count == 0) { selected = -1; statusLabel.ForeColor = Theme.Muted; statusLabel.Text = "步骤已清空，可继续添加"; }
            else
            {
                selected = Math.Min(removed, steps.Count - 1);
                SelectStep(selected);
                statusLabel.ForeColor = Theme.Accent;
                statusLabel.Text = "已删除第 " + (removed + 1) + " 步";
            }
            int max = Math.Max(0, steps.Count - VisibleRows);
            listOffset = Math.Max(0, Math.Min(max, listOffset));
            listPanel.Invalidate();
        }

        private void ListMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int idx = listOffset + e.Y / RowH;
            if (idx >= 0 && idx < steps.Count) SelectStep(idx);
        }

        private void ListMouseMove(object sender, MouseEventArgs e)
        {
            int idx = listOffset + e.Y / RowH;
            int h = idx >= 0 && idx < steps.Count ? idx : -1;
            listPanel.Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            if (h != hoverIndex) { hoverIndex = h; listPanel.Invalidate(); }
        }

        private void PaintList(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(listPanel.BackColor);
            Theme.HighQuality(g);
            RectangleF border = new RectangleF(0.5f, 0.5f, listPanel.Width - 1.5f, listPanel.Height - 1.5f);
            Theme.FillRound(g, Theme.Surface2, border, 10);
            Theme.DrawRound(g, Theme.Stroke, border, 10);
            if (steps.Count == 0)
            {
                Theme.Text(g, "还没有步骤", Theme.Ui(10.5f, FontStyle.Bold), Theme.Muted, new RectangleF(20, listPanel.Height / 2f - 30, listPanel.Width - 40, 26), Theme.Align(ContentAlignment.MiddleCenter));
                Theme.Text(g, "在下方选择按键或鼠标，设置按住与间隔时间，然后点击「添加为新步骤」。", Theme.Ui(8.5f), Theme.Faint, new RectangleF(20, listPanel.Height / 2f + 2, listPanel.Width - 40, 24), Theme.Align(ContentAlignment.MiddleCenter));
                return;
            }
            Region old = g.Clip;
            g.SetClip(new RectangleF(2, 2, listPanel.Width - 4, listPanel.Height - 4));
            Font normal = Theme.Ui(9f), bold = Theme.Ui(9.25f, FontStyle.Bold), tiny = Theme.Ui(8.25f), mono = Theme.Mono(8.25f, FontStyle.Bold);
            for (int row = 0; row <= VisibleRows; row++)
            {
                int idx = listOffset + row;
                if (idx >= steps.Count) break;
                RectangleF rr = new RectangleF(5, 4 + row * RowH, listPanel.Width - 10, RowH - 2);
                bool sel = idx == selected;
                if (sel) Theme.FillRound(g, Theme.AccentDark, rr, 7);
                else if (idx == hoverIndex) Theme.FillRound(g, Theme.Surface3, rr, 7);
                Theme.Text(g, (idx + 1).ToString("00"), mono, sel ? Theme.Accent : Theme.Faint, new RectangleF(rr.X + 10, rr.Y, 28, rr.Height), Theme.Align(ContentAlignment.MiddleLeft));
                MacroStep s = steps[idx];
                string tag = s.Output == OutputType.MouseButton ? "鼠标" : "按键";
                RectangleF tr = new RectangleF(rr.X + 44, rr.Y + 7, 40, rr.Height - 14);
                Theme.FillRound(g, s.Output == OutputType.MouseButton ? Theme.BlueDark : Theme.Surface3, tr, 4);
                Theme.Text(g, tag, tiny, s.Output == OutputType.MouseButton ? Theme.Blue : Theme.Muted, tr, Theme.Align(ContentAlignment.MiddleCenter));
                string summary = s.Output == OutputType.MouseButton ? KeyNames.MouseName(s.Code) : KeyNames.Format(s.Code, s.Modifiers);
                Theme.Text(g, summary, sel ? bold : mono, sel ? Theme.TextColor : Theme.Hex("#D3E1E9"), new RectangleF(rr.X + 96, rr.Y, 180, rr.Height), Theme.Align(ContentAlignment.MiddleLeft));
                Theme.Text(g, "按住 " + s.HoldMs + " ms   ·   间隔 " + s.DelayMs + " ms", tiny, Theme.Muted, new RectangleF(rr.Right - 204, rr.Y, 196, rr.Height), Theme.Align(ContentAlignment.MiddleRight));
            }
            g.Clip = old;
            if (steps.Count > VisibleRows)
            {
                float frac = VisibleRows / (float)steps.Count;
                float thumbH = Math.Max(20, (listPanel.Height - 8) * frac);
                float thumbY = 4 + (listPanel.Height - 8 - thumbH) * listOffset / (float)Math.Max(1, steps.Count - VisibleRows);
                Theme.FillRound(g, Theme.Accent, new RectangleF(listPanel.Width - 7, thumbY, 3, thumbH), 1.5f);
            }
        }

        private void Save()
        {
            string name = (nameBox.Text ?? "").Trim();
            if (name.Length == 0) { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "宏名称不能为空"; nameBox.Focus(); return; }
            int repeat;
            if (!int.TryParse(repeatBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out repeat) || repeat < 1 || repeat > 50)
            { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "重复次数需为 1–50"; repeatBox.Focus(); return; }
            if (steps.Count == 0) { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "请至少添加一个步骤后再保存"; return; }
            if (steps.Count > Limits.MaxSteps) { statusLabel.ForeColor = Theme.Red; statusLabel.Text = "步骤过多"; return; }
            Macro result = new Macro { Id = original.Id, Name = name.Length > Limits.MaxNameLength ? name.Substring(0, Limits.MaxNameLength) : name, Repeat = repeat, LoopWhileHeld = loopMode == 1, LoopToggle = loopMode == 2 };
            foreach (MacroStep s in steps) result.Steps.Add(new MacroStep { Output = s.Output, Code = s.Code, Modifiers = s.Modifiers, HoldMs = s.HoldMs, DelayMs = s.DelayMs });
            ResultMacro = result;
            DialogResult = DialogResult.OK;
        }
    }
}
