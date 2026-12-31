using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PulsePad
{
    public sealed class MainForm : Form
    {
        /// <summary>Designed minimum window size; Windows may clamp the live value on small desktops.</summary>
        public const int DesignMinWidth = 1160;
        public const int DesignMinHeight = 900;
        public const int DesignWidth = 1376;
        public const int DesignHeight = 884;

        private sealed class SideHit
        {
            public RectangleF Bounds;
            public string Kind;
            public string Id;
        }

        private readonly ProfileStore store;
        private MappingService service;
        private Profile working;
        private readonly string appDir;
        private readonly bool smokeMode;
        private readonly bool memoryOnly;
        private bool committedOnce;
        private readonly System.Windows.Forms.Timer uiTimer = new System.Windows.Forms.Timer { Interval = 33 };
        private readonly System.Windows.Forms.Timer refreshTimer = new System.Windows.Forms.Timer { Interval = 600 };
        private readonly ToolTip tip = new ToolTip();

        private readonly Panel sidebar;
        private readonly Panel pageHost;
        private readonly Panel pagesHost;
        private readonly MappingPage mappingPage;
        private readonly StickPage stickPage;
        private readonly GuidePage guidePage;
        private readonly PulseButton navMap, navStick, navGuide, headerToggle, headerSave, testButton, stopButton, addProfileButton;
        private PulseSwitch launchSwitch;
        private readonly Label titleLabel, subtitleLabel, headerStatus, footerStatus, memoryLabel, engineState;
        private readonly List<SideHit> sideHits = new List<SideHit>();
        private readonly Font sideFont = Theme.Ui(9.75f, FontStyle.Bold);
        private readonly Font profileFont = Theme.Ui(9.25f);
        private readonly Font sideTitleFont = Theme.Ui(8.25f, FontStyle.Bold);
        private readonly Font sideSmallFont = Theme.Ui(8.25f);
        private readonly Font sideTinyFont = Theme.Mono(8f);
        private readonly Font headerTitleFont = Theme.Ui(11f, FontStyle.Bold);
        private readonly Font headerSmallFont = Theme.Ui(8.5f);
        private readonly Font headerBigFont = Theme.Ui(12f, FontStyle.Bold);
        private string sideHoverId;
        private bool telemetryConnected;
        private long lastMemSample;
        private string testState = "";
        private readonly Stopwatch testWatch = new Stopwatch();
        private readonly bool launchOnStartInitial;
        private bool closing;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualQueryEx(IntPtr process, IntPtr address, out MEMORY_BASIC_INFORMATION info, IntPtr length);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("psapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetProcessMemoryInfo(IntPtr process, out PROCESS_MEMORY_COUNTERS_EX counters, uint size);

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORY_BASIC_INFORMATION
        {
            public IntPtr BaseAddress;
            public IntPtr AllocationBase;
            public uint AllocationProtect;
            public IntPtr RegionSize;
            public uint State;
            public uint Protect;
            public uint Type;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_MEMORY_COUNTERS_EX
        {
            public uint cb;
            public IntPtr PageFaultCount;
            public IntPtr PeakWorkingSetSize;
            public IntPtr WorkingSetSize;
            public IntPtr QuotaPeakPagedPoolUsage;
            public IntPtr QuotaPagedPoolUsage;
            public IntPtr QuotaPeakNonPagedPoolUsage;
            public IntPtr QuotaNonPagedPoolUsage;
            public IntPtr PagefileUsage;
            public IntPtr PeakPagefileUsage;
            public IntPtr PrivateUsage;
        }

        private static string MemoryText()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                {
                    PROCESS_MEMORY_COUNTERS_EX c;
                    c = new PROCESS_MEMORY_COUNTERS_EX();
                    c.cb = (uint)Marshal.SizeOf(typeof(PROCESS_MEMORY_COUNTERS_EX));
                    if (GetProcessMemoryInfo(p.Handle, out c, c.cb))
                    {
                        double ws = c.WorkingSetSize.ToInt64() / 1048576.0;
                        double priv = c.PrivateUsage.ToInt64() / 1048576.0;
                        return ws.ToString("0.0") + " MB 工作集  ·  " + priv.ToString("0.0") + " MB 私有";
                    }
                    return (p.WorkingSet64 / 1048576.0).ToString("0.0") + " MB 工作集";
                }
            }
            catch { return "内存读取不可用"; }
        }

        public ProfileStore Store { get { return store; } }
        public MappingService Service { get { return service; } }
        public Profile Working { get { return working; } }
        public MappingPage Mapping { get { return mappingPage; } }

        public MainForm(string appDir, bool smokeMode, bool memoryOnly, bool autoScript = true)
        {
            this.appDir = appDir;
            this.smokeMode = smokeMode;
            this.memoryOnly = memoryOnly;
            store = new ProfileStore(Path.Combine(appDir, "data"));
            store.Load();
            working = JsonCodec.Clone(store.ActiveProfile);
            launchOnStartInitial = IsLaunchOnStart();

            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            Text = "PulsePad · 手柄映射工作台";
            Font = Theme.Ui(9f);
            BackColor = Theme.Window;
            ForeColor = Theme.TextColor;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(DesignWidth, DesignHeight);
            MinimumSize = new Size(DesignMinWidth, DesignMinHeight);
            DoubleBuffered = true;
            Icon = LoadAppIcon();
            AllowDrop = true;

            // The shell is positioned explicitly in LayoutShell instead of relying on docking order.
            // Docking a Fill panel after a Left panel can let the Fill panel slide underneath the sidebar,
            // which clipped page content and caused painted text to collide with the sidebar.
            sidebar = new Panel { Location = new Point(0, 0), Size = new Size(252, 832), BackColor = Theme.Sidebar };
            sidebar.Paint += PaintSidebar;
            sidebar.MouseMove += SidebarMouseMove;
            sidebar.MouseLeave += delegate { sideHoverId = null; sidebar.Cursor = Cursors.Default; sidebar.Invalidate(); };
            sidebar.MouseDown += SidebarMouseDown;
            sidebar.MouseWheel += delegate(object s, MouseEventArgs e) { if (e.Y >= 330 && e.Y < 700) ScrollProfileOffset(-Math.Sign(e.Delta)); };
            sidebar.Resize += delegate { sidebar.Invalidate(); };
            pageHost = new Panel { Location = new Point(252, 0), Size = new Size(1124, 832), BackColor = Theme.Window };
            pagesHost = new Panel { Location = new Point(0, 78), Size = new Size(1124, 754), BackColor = Theme.Window };

            mappingPage = new MappingPage(this) { Dock = DockStyle.Fill };
            stickPage = new StickPage(this) { Dock = DockStyle.Fill, Visible = false };
            guidePage = new GuidePage(this) { Dock = DockStyle.Fill, Visible = false };
            pagesHost.Controls.Add(mappingPage);
            pagesHost.Controls.Add(stickPage);
            pagesHost.Controls.Add(guidePage);
            pageHost.Controls.Add(pagesHost);
            mappingPage.SelectedChanged += delegate { mappingPage.RefreshView(); };
            // All pages must edit the working clone, not the untouched object initially read from disk.
            // Without this the list kept rendering the pre-edit profile while saves wrote the clone.
            mappingPage.SetProfile(working);
            stickPage.SetProfile(working);
            guidePage.SetProfile(working);

            // Header controls: floating over the page host, kept in a transparent strip.
            headerToggle = new PulseButton { Text = "启动映射", IconGlyph = "\uE768", ButtonKind = "primary", Size = new Size(144, 42), Font = Theme.Ui(10f, FontStyle.Bold), Radius = 10 };
            headerSave = new PulseButton { Text = "保存更改", IconGlyph = "\uE74E", ButtonKind = "secondary", Size = new Size(130, 42), Radius = 10 };
            testButton = new PulseButton { Text = "测试输出", ButtonKind = "soft", Size = new Size(96, 34), Radius = 8, Font = Theme.Ui(8.75f, FontStyle.Bold) };
            stopButton = new PulseButton { Text = "停止测试", ButtonKind = "soft", Size = new Size(96, 34), Radius = 8, Font = Theme.Ui(8.75f, FontStyle.Bold), Visible = false };
            headerToggle.Click += delegate { ToggleMapping(); };
            headerSave.Click += delegate { SaveAndApply(); };
            testButton.Click += delegate { StartTest(); };
            stopButton.Click += delegate { StopTest(); };

            // Sidebar children
            navMap = new PulseButton { Text = "映射工作台", IconGlyph = "\uE80F", ButtonKind = "ghost", Size = new Size(216, 42), Location = new Point(16, 113), Radius = 8 };
            navStick = new PulseButton { Text = "摇杆与鼠标", IconGlyph = "\uE962", ButtonKind = "ghost", Size = new Size(216, 42), Location = new Point(16, 161), Radius = 8 };
            navGuide = new PulseButton { Text = "使用指南", IconGlyph = "\uE82D", ButtonKind = "ghost", Size = new Size(216, 42), Location = new Point(16, 209), Radius = 8 };
            navMap.Click += delegate { ShowPage(0); };
            navStick.Click += delegate { ShowPage(1); };
            navGuide.Click += delegate { ShowPage(2); };
            sidebar.Controls.AddRange(new Control[] { navMap, navStick, navGuide });

            addProfileButton = new PulseButton { Text = "新建配置", IconGlyph = "\uE710", ButtonKind = "soft", Size = new Size(110, 31), Location = new Point(132, 293), Radius = 7, Font = Theme.Ui(8.25f, FontStyle.Bold) };
            addProfileButton.Click += delegate { AddProfile(); };
            sidebar.Controls.Add(addProfileButton);

            launchSwitch = new PulseSwitch { Location = new Point(22, 84), Checked = launchOnStartInitial, BackColor = Theme.Sidebar };
            launchSwitch.CheckedChanged += delegate { SetLaunchOnStart(launchSwitch.Checked); };
            sidebar.Controls.Add(launchSwitch);
            launchSwitch.BringToFront();

            titleLabel = new Label { AutoSize = true, BackColor = Theme.Window, ForeColor = Theme.TextColor, Location = new Point(24, 12), Font = Theme.Ui(15f, FontStyle.Bold), Text = "映射工作台" };
            subtitleLabel = new Label { AutoSize = true, BackColor = Theme.Window, ForeColor = Theme.Muted, Location = new Point(25, 45), Font = Theme.Ui(8.75f), Text = "按住即触发，释放即复位。" };
            engineState = new Label { AutoSize = true, BackColor = Theme.Window, ForeColor = Theme.Faint, Location = new Point(190, 35), Font = Theme.Ui(8.5f), Text = "映射已停止" };
            headerStatus = new Label { AutoSize = true, BackColor = Theme.Window, ForeColor = Theme.Faint, Location = new Point(760, 35), Font = Theme.Ui(8.5f), Text = "等待手柄" };
            pageHost.Controls.AddRange(new Control[] { titleLabel, subtitleLabel, engineState, headerStatus, headerToggle, headerSave, testButton, stopButton });
            headerToggle.BringToFront(); headerSave.BringToFront(); testButton.BringToFront(); stopButton.BringToFront(); titleLabel.BringToFront(); subtitleLabel.BringToFront(); engineState.BringToFront(); headerStatus.BringToFront();

            // Footer controls
            footerStatus = new Label { Location = new Point(0, 832), Size = new Size(1376, 28), BackColor = Theme.Sidebar, ForeColor = Theme.Faint, Font = Theme.Ui(8f), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(18, 0, 0, 0), Text = "  就绪 · 配置仅保存在本机" };
            memoryLabel = new Label { Location = new Point(0, 860), Size = new Size(1376, 24), BackColor = Theme.Sidebar, ForeColor = Theme.Faint, Font = Theme.Mono(7.75f), TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 0, 16, 0), Text = "内存读取中…" };
            Controls.AddRange(new Control[] { pageHost, sidebar, footerStatus, memoryLabel });
            sidebar.BringToFront(); footerStatus.BringToFront(); memoryLabel.BringToFront();
            LayoutShell();

            uiTimer.Tick += delegate { UiTick(); };
            refreshTimer.Tick += delegate { RefreshFromStoreIfClean(); };
            if (smokeMode)
            {
                if (!autoScript)
                {
                    // The test harness hosts a live form and drives its controls directly.
                    Shown += delegate { OnShownInit(); };
                    return;
                }
                // Smoke runs use a normal interactive window with a timer-driven scripted capture,
                // so modal dialogs and paint events behave exactly as in a regular launch.
                Shown += delegate
                {
                    // Hosted smoke runs are driven by UiSmoke.exe; --smoke standalone only renders the pages
                    // and exits, so it can never block on a modal dialog.
                    System.Windows.Forms.Timer scriptTimer = new System.Windows.Forms.Timer { Interval = 280 };
                    int step = 0;
                    scriptTimer.Tick += delegate
                    {
                        try
                        {
                            if (step == 0)
                            {
                                Directory.CreateDirectory(appDir);
                                using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(appDir, "smoke-map.png"), System.Drawing.Imaging.ImageFormat.Png); }
                                ShowPage(1);
                            }
                            else if (step == 1)
                            {
                                using (Bitmap b = new Bitmap(ClientSize.Width, ClientSize.Height)) { DrawToBitmap(b, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height)); b.Save(Path.Combine(appDir, "smoke-sticks.png"), System.Drawing.Imaging.ImageFormat.Png); }
                                ShowPage(2);
                            }
                            else if (step == 2)
                            {
                                using (Bitmap b = new Bitmap(ClientSize.Width, ClientSize.Height)) { DrawToBitmap(b, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height)); b.Save(Path.Combine(appDir, "smoke-guide.png"), System.Drawing.Imaging.ImageFormat.Png); }
                                ShowPage(0);
                            }
                            else { scriptTimer.Stop(); scriptTimer.Dispose(); QuitApplication(); }
                            step++;
                        }
                        catch (Exception ex) { File.WriteAllText(Path.Combine(appDir, "smoke-error.txt"), ex.ToString()); scriptTimer.Stop(); QuitApplication(); }
                    };
                    scriptTimer.Start();
                };
                return;
            }
            Shown += delegate
            {
                OnShownInit();
            };
            FormClosing += OnClosing;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.S) { SaveAndApply(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.F5) { ToggleMapping(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            tip.AutoPopDelay = 7000; tip.InitialDelay = 350;
            tip.SetToolTip(headerToggle, "启动或停止映射（Ctrl+F5）。停止时会释放所有模拟按键。");
            tip.SetToolTip(headerSave, "保存当前配置并立即应用到运行中的引擎（Ctrl+S）。");
            tip.SetToolTip(testButton, "发送一个短暂的组合测试键（F13）验证输出通道是否可用，不影响你的配置。");
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "pulsepad.ico");
                if (File.Exists(path)) return new Icon(path);
            }
            catch { }
            return null;
        }

        private void OnShownInit()
        {
            if (smokeMode || memoryOnly)
            {
                // Headless functional/measurement runs do not send any keyboard or mouse output.
                service = new MappingService(store);
                LayoutHeader();
                uiTimer.Start();
                refreshTimer.Start();
                return;
            }
            service = new MappingService(store);
            service.Start();
            service.ApplyProfile(working);
            // Opening the app never emits input. Arming is always an explicit user action on the
            // mapping header (or Ctrl+F5), so merely launching or autostarting stays silent.
            LayoutHeader();
            uiTimer.Start();
            refreshTimer.Start();
            if (!string.IsNullOrEmpty(store.LoadWarning))
                SetStatus(store.LoadWarning, Theme.Amber);
            if (!launchOnStartInitial && !store.Data.Settings.EnableOnStart)
            {
                // Nothing is simulated until the user explicitly starts mapping.
            }
        }

        private const int HeaderHeight = 78;
        private const int FooterHeight = 56;

        /// <summary>Explicit pixel layout for every top-level region. No docking ambiguity.</summary>
        private void LayoutShell()
        {
            if (sidebar == null || pageHost == null || pagesHost == null) return;
            int cw = Math.Max(800, ClientSize.Width);
            int ch = Math.Max(600, ClientSize.Height);
            sidebar.SetBounds(0, 0, 252, ch);
            pageHost.SetBounds(252, 0, cw - 252, ch);
            pagesHost.SetBounds(0, HeaderHeight, pageHost.Width, Math.Max(100, pageHost.Height - HeaderHeight));
            footerStatus.SetBounds(0, ch, cw, 28);
            memoryLabel.SetBounds(0, ch + 28, cw, 24);
            LayoutHeader();
        }

        private void LayoutHeader()
        {
            if (pageHost == null || pagesHost == null) return;
            int left = pageHost.Width;
            if (left < 400) return;
            headerToggle.Location = new Point(left - 20 - 144, 18);
            headerSave.Location = new Point(headerToggle.Left - 10 - 130, 18);
            titleLabel.Location = new Point(24, 12);
            subtitleLabel.Location = new Point(25, 45);
            // Status labels flow left-to-right and never overlap the title block or the buttons.
            int titleEnd = Math.Max(titleLabel.Right, subtitleLabel.Right) + 22;
            int stateX = Math.Max(titleEnd, 178);
            int buttonsStart = headerSave.Left - 12;
            engineState.Location = new Point(stateX, 35);
            int statusX = engineState.Right + 22;
            headerStatus.Location = new Point(statusX, 35);
            bool showStatus = headerStatus.Right <= buttonsStart;
            headerStatus.Visible = showStatus;
            // If the title text is long (other languages), keep the state clear of the buttons.
            if (engineState.Right > buttonsStart)
            {
                engineState.Location = new Point(Math.Max(178, buttonsStart - engineState.Width), 35);
                headerStatus.Visible = false;
            }
            // Stick page's test button sits in the header actions row, left of "save".
            testButton.Location = new Point(headerSave.Left - 106, 22);
            stopButton.Location = testButton.Location;
            testButton.Visible = activePage == 1 && !testWatch.IsRunning;
            stopButton.Visible = activePage == 1 && testWatch.IsRunning;
            int actionsStart = headerSave.Left - 12;
            if (activePage == 1) actionsStart = testButton.Left - 14;
            if (headerStatus.Right > actionsStart) headerStatus.Visible = false;
            testButton.BringToFront(); stopButton.BringToFront();
            headerToggle.BringToFront(); headerSave.BringToFront(); titleLabel.BringToFront(); subtitleLabel.BringToFront(); engineState.BringToFront();
            if (showStatus) headerStatus.BringToFront();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (IsHandleCreated && pageHost != null) LayoutShell();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutShell();
        }

        private void UiTick()
        {
            if (closing) return;
            bool isConnected = service != null && service.Status != null && service.Status.Connected;
            PadSnapshot latest = service != null ? service.Latest : new PadSnapshot();
            mappingPage.Pad.SetLiveState(latest, isConnected);
            stickPage.SetLive(latest, isConnected);
            string error = service != null ? service.LastError : null;
            if (!string.IsNullOrEmpty(error) && footerStatus.ForeColor != Theme.Red)
            {
                SetStatus(error, Theme.Red);
            }
            if (testWatch.IsRunning && testWatch.ElapsedMilliseconds > 1100)
            {
                StopTest();
            }
            else if (testKeyDown && testWatch.ElapsedMilliseconds >= 180)
            {
                NativeMethods.Input[] arr = new NativeMethods.Input[1];
                arr[0].Type = 1; arr[0].U.Keyboard.VirtualKey = 0x7C; arr[0].U.Keyboard.Flags = 2;
                NativeMethods.SendInput(1, arr, Marshal.SizeOf(typeof(NativeMethods.Input)));
                testKeyDown = false;
                SetStatus("测试键 F13 已发送并释放。可在浏览器控制台或能显示功能键的输入工具中观察。", Theme.Blue);
            }
            if (activePage == 1)
            {
                bool wantTest = !testWatch.IsRunning;
                if (testButton.Visible != wantTest) testButton.Visible = wantTest;
                if (stopButton.Visible != !wantTest) stopButton.Visible = !wantTest;
            }
            long now = Environment.TickCount;
            if (lastMemSample == 0 || now - lastMemSample > 2000 || now < lastMemSample)
            {
                lastMemSample = now;
                memoryLabel.Text = MemoryText();
            }
            if (isConnected != telemetryConnected)
            {
                telemetryConnected = isConnected;
                headerStatus.Text = isConnected ? "●  手柄已连接  ·  槽位 " + (service.Status.Slot + 1) : "○  等待手柄";
                headerStatus.ForeColor = isConnected ? Theme.Green : Theme.Faint;
                sidebar.Invalidate();
            }
        }

        private void RefreshFromStoreIfClean()
        {
            if (closing || !committedOnce) return;
            try
            {
                if (!File.Exists(store.FilePath)) return;
                DateTime lastWrite = File.GetLastWriteTimeUtc(store.FilePath);
                if (lastWrite == lastSeenWrite) return;
                lastSeenWrite = lastWrite;
                string json = File.ReadAllText(store.FilePath, Encoding.UTF8);
                AppStore disk = JsonCodec.Deserialize<AppStore>(json);
                if (disk == null || disk.Profiles == null) return;
                ProfileValidator.Normalize(disk);
                bool same = JsonCodec.Serialize(disk) == JsonCodec.Serialize(store.Data);
                if (same) return;
                store.Load();
                LoadActiveIntoEditor();
                sidebar.Invalidate();
                SetStatus("检测到配置文件已更新，已重新载入。", Theme.Accent);
            }
            catch { /* The file may be mid-write; try again on the next tick. */ }
        }
        private DateTime lastSeenWrite;

        private void LoadActiveIntoEditor()
        {
            working = JsonCodec.Clone(store.ActiveProfile);
            mappingPage.SetProfile(working);
            stickPage.SetProfile(working);
            guidePage.SetProfile(working);
            titleLabel.Text = "映射工作台";
            sidebar.Invalidate();
            if (service != null) service.ApplyProfile(working);
        }

        private void ShowPage(int index)
        {
            if (index != 1) StopTest();
            activePage = index;
            mappingPage.Visible = index == 0;
            stickPage.Visible = index == 1;
            guidePage.Visible = index == 2;
            navMap.Checked = index == 0; navStick.Checked = index == 1; navGuide.Checked = index == 2;
            navMap.ButtonKind = index == 0 ? "soft" : "ghost";
            navStick.ButtonKind = index == 1 ? "soft" : "ghost";
            navGuide.ButtonKind = index == 2 ? "soft" : "ghost";
            navMap.ForeColor = index == 0 ? Theme.Accent : Theme.Muted;
            navStick.ForeColor = index == 1 ? Theme.Accent : Theme.Muted;
            navGuide.ForeColor = index == 2 ? Theme.Accent : Theme.Muted;
            navMap.Invalidate(); navStick.Invalidate(); navGuide.Invalidate();
            if (index == 0)
            {
                titleLabel.Text = "映射工作台";
                subtitleLabel.Text = "按住即触发，释放即复位。";
                subtitleLabel.Location = new Point(25, 45);
            }
            else if (index == 1)
            {
                titleLabel.Text = "摇杆与鼠标";
                subtitleLabel.Text = "为右摇杆或左摇杆启用鼠标指针控制。";
                subtitleLabel.Location = new Point(25, 45);
            }
            else
            {
                titleLabel.Text = "使用指南";
                subtitleLabel.Text = "从连接到验证，了解 PulsePad 的工作原理。";
                subtitleLabel.Location = new Point(25, 45);
            }
            testButton.Visible = false; stopButton.Visible = false;
            LayoutHeader();
            if (index == 0) mappingPage.RefreshView();
            if (index == 1) stickPage.RefreshView();
            if (index == 2) guidePage.RefreshView();
        }
        private int activePage = 0;

        public void CommitProfile()
        {
            try
            {
                ProfileValidator.NormalizeProfile(working);
                store.Data.Profiles[store.Data.Profiles.FindIndex(delegate(Profile p) { return p.Id == working.Id; })] = working;
                store.Save();
                committedOnce = true;
                lastSeenWrite = File.GetLastWriteTimeUtc(store.FilePath);
                if (service != null) service.ApplyProfile(working);
                mappingPage.RefreshView();
                stickPage.RefreshView();
                SetStatus("已保存  ·  " + DateTime.Now.ToString("HH:mm:ss"), Theme.Accent);
                sidebar.Invalidate();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法保存配置：\n" + ex.Message, "PulsePad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void SaveAndApply()
        {
            ProfileValidator.NormalizeProfile(working);
            CommitProfile();
        }

        public void ToggleMapping()
        {
            if (service == null) return;
            if (smokeMode || memoryOnly) return;
            SetMappingEnabled(!service.IsEnabled);
        }

        private void SetMappingEnabled(bool on)
        {
            if (on)
            {
                ProfileValidator.NormalizeProfile(working);
                store.Data.Profiles[store.Data.Profiles.FindIndex(delegate(Profile p) { return p.Id == working.Id; })] = working;
                service.ApplyProfile(working);
            }
            service.SetEnabled(on);
            headerToggle.Text = on ? "停止映射" : "启动映射";
            headerToggle.IconGlyph = on ? "\uE71A" : "\uE768";
            headerToggle.ButtonKind = on ? "secondary" : "primary";
            headerToggle.Invalidate();
            // Startup stays disarmed by design; the persisted EnableOnStart field is reserved for a
            // future opt-in and is intentionally not acted on here.
            engineState.Text = on ? "●  映射运行中" : "○  映射已停止";
            engineState.ForeColor = on ? Theme.Accent : Theme.Faint;
            SetStatus(on ? "映射已启动 · 手柄输入正在转换。按 Ctrl+F5 可随时停止并释放所有输出。" : "映射已停止 · 所有模拟按键和鼠标按钮已释放。", on ? Theme.Accent : Theme.Muted);
        }

        public void SetStatus(string text, Color color)
        {
            if (footerStatus == null) return;
            footerStatus.Text = "  " + text;
            footerStatus.ForeColor = color;
        }

        private void StartTest()
        {
            if (smokeMode || memoryOnly) return;
            try
            {
                testWatch.Restart();
                testButton.Visible = false;
                stopButton.Visible = true;
                SetStatus("正在发送测试键 F13（约 1 秒）…", Theme.Blue);
                NativeMethods.Input[] arr = new NativeMethods.Input[1];
                arr[0].Type = 1; arr[0].U.Keyboard.VirtualKey = 0x7C; // VK_F13
                arr[0].U.Keyboard.Flags = 0;
                if (NativeMethods.SendInput(1, arr, Marshal.SizeOf(typeof(NativeMethods.Input))) != 1)
                {
                    testWatch.Stop();
                    SetStatus("测试键发送失败，系统输入被阻止。", Theme.Red);
                    return;
                }
                testKeyDown = true;
            }
            catch (Exception ex)
            {
                testWatch.Stop();
                SetStatus("测试失败：" + ex.Message, Theme.Red);
            }
        }
        private bool testKeyDown;
        private void StopTest()
        {
            testWatch.Stop();
            if (testButton != null) { testButton.Visible = activePage == 1; stopButton.Visible = false; }
            if (testKeyDown)
            {
                NativeMethods.Input[] arr = new NativeMethods.Input[1];
                arr[0].Type = 1; arr[0].U.Keyboard.VirtualKey = 0x7C; arr[0].U.Keyboard.Flags = 2;
                NativeMethods.SendInput(1, arr, Marshal.SizeOf(typeof(NativeMethods.Input)));
                testKeyDown = false;
            }
        }

        private void AddProfile()
        {
            string name = InputDialog.Prompt(this, "新建配置", "配置名称（最多 48 个字符）", "我的配置", Limits.MaxNameLength);
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                store.AddProfile(name);
                committedOnce = true;
                lastSeenWrite = File.GetLastWriteTimeUtc(store.FilePath);
                LoadActiveIntoEditor();
                SetStatus("已新建空白配置「" + working.Name + "」。点击输入行分配输出。", Theme.Accent);
            }
            catch (Exception ex) { SetStatus(ex.Message, Theme.Red); }
        }

        private void DuplicateActive()
        {
            try
            {
                store.Data.Profiles[store.Data.Profiles.FindIndex(delegate(Profile p) { return p.Id == working.Id; })] = working;
                store.DuplicateActive();
                committedOnce = true;
                lastSeenWrite = File.GetLastWriteTimeUtc(store.FilePath);
                LoadActiveIntoEditor();
                SetStatus("已复制配置「" + working.Name + "」，其中的宏也已独立复制。", Theme.Accent);
            }
            catch (Exception ex) { SetStatus(ex.Message, Theme.Red); }
        }

        private void RenameActive()
        {
            string name = InputDialog.Prompt(this, "重命名配置", "新的配置名称（最多 48 个字符）", working.Name, Limits.MaxNameLength);
            if (string.IsNullOrEmpty(name)) return;
            working.Name = name;
            CommitProfile();
            titleLabel.Text = "映射工作台";
        }

        private void DeleteActive()
        {
            if (store.Data.Profiles.Count <= 1)
            {
                SetStatus("至少保留一个配置。可以清空其映射来替代删除。", Theme.Amber);
                return;
            }
            DialogResult r = MessageBox.Show(this, "确定删除配置「" + working.Name + "」吗？\n\n该操作会移除它的映射和宏，无法撤销。", "删除配置", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            // Commit pending edits to the store first, then delete atomically in memory.
            ProfileValidator.NormalizeProfile(working);
            int idx = store.Data.Profiles.FindIndex(delegate(Profile p) { return p.Id == working.Id; });
            if (idx >= 0) store.Data.Profiles[idx] = working;
            if (service != null) service.ReleaseOutputs();
            string deletedId = working.Id;
            try { store.DeleteProfile(deletedId); } catch (Exception ex) { SetStatus("删除失败：" + ex.Message, Theme.Red); return; }
            committedOnce = true;
            lastSeenWrite = File.GetLastWriteTimeUtc(store.FilePath);
            LoadActiveIntoEditor();
            SetStatus("配置已删除。当前配置：" + working.Name, Theme.Muted);
        }

        private void ExportActive()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出 PulsePad 配置";
                dlg.Filter = "PulsePad 配置 (*.pulsepad.json)|*.pulsepad.json|JSON 文件 (*.json)|*.json";
                dlg.FileName = SafeFileName(working.Name) + ".pulsepad.json";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ProfileValidator.NormalizeProfile(working);
                    File.WriteAllText(dlg.FileName, JsonCodec.Serialize(working), new UTF8Encoding(false));
                    SetStatus("已导出配置到 " + Path.GetFileName(dlg.FileName), Theme.Accent);
                }
                catch (Exception ex) { MessageBox.Show(this, "导出失败：\n" + ex.Message, "PulsePad", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        private static string SafeFileName(string name)
        {
            string s = name ?? "profile";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }

        private void ImportProfileFrom(string path)
        {
            try
            {
                if (service != null) service.ReleaseOutputs();
                store.ImportProfile(path);
                committedOnce = true;
                lastSeenWrite = File.GetLastWriteTimeUtc(store.FilePath);
                LoadActiveIntoEditor();
                SetStatus("已导入配置「" + working.Name + "」。请检查映射后再启动。", Theme.Accent);
            }
            catch (Exception ex) { MessageBox.Show(this, "导入失败：\n" + ex.Message, "PulsePad", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private void ImportActive()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "导入 PulsePad 配置";
                dlg.Filter = "PulsePad 配置 (*.pulsepad.json;*.json)|*.pulsepad.json;*.json|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) == DialogResult.OK) ImportProfileFrom(dlg.FileName);
            }
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length == 1 && files[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { e.Effect = DragDropEffects.Copy; return; }
            }
            e.Effect = DragDropEffects.None;
        }
        protected override void OnDragDrop(DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length == 1) ImportProfileFrom(files[0]);
        }

        private void SelectProfile(Profile p)
        {
            if (p == null || p == working) return;
            if (service != null) service.ReleaseOutputs();
            store.Data.Profiles[store.Data.Profiles.FindIndex(delegate(Profile x) { return x.Id == working.Id; })] = working;
            store.Data.Settings.ActiveProfileId = p.Id;
            try { store.Save(); committedOnce = true; lastSeenWrite = File.GetLastWriteTimeUtc(store.FilePath); } catch { }
            working = JsonCodec.Clone(p);
            mappingPage.SetProfile(working);
            stickPage.SetProfile(working);
            guidePage.SetProfile(working);
            if (service != null) service.ApplyProfile(working);
            SetStatus("已切换配置「" + working.Name + "」" + (service != null && service.IsEnabled ? " · 映射保持运行" : ""), Theme.Muted);
            sidebar.Invalidate();
        }

        public void EditBinding(Source source, int layer)
        {
            // Shift activators are configured only through the dedicated, explicit manager.
            if (working.IsShiftActivator(source)) { EditShiftActivators(); return; }
            Binding existing = FindLayer(source, layer);
            using (BindingDialog dlg = new BindingDialog(working, source, layer, existing, this))
            {
                DialogResult result = dlg.ShowDialog(this);
                if (result == DialogResult.Abort)
                {
                    RemoveLayer(source, layer);
                    CommitProfile();
                }
                else if (result == DialogResult.OK && dlg.ResultBinding != null)
                {
                    SetLayer(source, layer, dlg.ResultBinding);
                    CommitProfile();
                }
                else
                {
                    // Macro list may have changed while the dialog was open (create/edit macro).
                    mappingPage.RefreshView();
                }
            }
        }

        /// <summary>Opens the Shift activator manager. Activation keys output nothing themselves.</summary>
        public void EditShiftActivators()
        {
            using (ShiftManagerDialog dlg = new ShiftManagerDialog(working))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ApplyShiftActivators(dlg.SelectedSources);
                }
            }
        }

        /// <summary>Replaces the Shift activator set on the working profile and saves it.</summary>
        public void ApplyShiftActivators(List<Source> chosen)
        {
            if (chosen == null) return;
            List<Source> next = new List<Source>();
            foreach (Source s in chosen) if ((int)s >= 0 && (int)s < Limits.SourceCount && !next.Contains(s)) next.Add(s);
            bool changed = next.Count != working.ShiftActivators.Count;
            if (!changed)
            {
                foreach (Source s in next) if (!working.ShiftActivators.Contains(s)) { changed = true; break; }
            }
            if (!changed) return;
            // An activator emits no output; drop its ordinary mappings when it becomes one.
            foreach (Source s in next)
            {
                if (!working.ShiftActivators.Contains(s))
                    working.Mappings.RemoveAll(delegate(Binding x) { return x.Source == s; });
            }
            // Inputs removed from the role return to ordinary inputs. The first available mapping
            // becomes the base mapping (or the input is simply unmapped).
            List<Source> removed = working.ShiftActivators.FindAll(delegate(Source s) { return !next.Contains(s); });
            working.ShiftActivators = next;
            foreach (Source s in removed) NormalizeRemovedActivator(s);
            CommitProfile();
            SetStatus("Shift 激活键已更新（" + next.Count + " 个）。", Theme.Muted);
        }

        private void NormalizeRemovedActivator(Source source)
        {
            List<Binding> same = working.Mappings.FindAll(delegate(Binding x) { return x.Source == source; });
            if (same.Count > 1)
            {
                Binding oldShift = same[1];
                working.Mappings.Remove(same[0]);
                working.Mappings.Remove(oldShift);
                if (oldShift.Output != OutputType.None) working.Mappings.Add(oldShift);
            }
            else if (same.Count == 1 && same[0].Output == OutputType.None)
            {
                working.Mappings.Remove(same[0]);
            }
        }

        public void RemoveShiftActivator(Source source)
        {
            if (!working.ShiftActivators.Contains(source)) return;
            working.ShiftActivators.Remove(source);
            NormalizeRemovedActivator(source);
            CommitProfile();
            SetStatus("已取消 " + SourceCatalog.Name(source) + " 的 Shift 激活键身份。", Theme.Muted);
        }

        private Binding FindLayer(Source source, int layer)
        {
            int seen = 0;
            foreach (Binding b in working.Mappings)
            {
                if (b.Source != source) continue;
                if (seen++ == layer) return b;
            }
            return null;
        }

        private void SetLayer(Source source, int layer, Binding value)
        {
            Binding baseB = FindLayer(source, 0);
            Binding shiftB = FindLayer(source, 1);
            Binding replacement = value.Clone();
            replacement.Source = source;
            if (layer == 0)
            {
                if (baseB != null) { int idx = working.Mappings.IndexOf(baseB); working.Mappings[idx] = replacement; }
                else working.Mappings.Add(replacement);
            }
            else
            {
                if (baseB == null) { working.Mappings.Add(new Binding { Source = source }); }
                if (shiftB != null) { int idx = working.Mappings.IndexOf(shiftB); working.Mappings[idx] = replacement; }
                else working.Mappings.Add(replacement);
            }
        }

        private void RemoveLayer(Source source, int layer)
        {
            Binding baseB = FindLayer(source, 0);
            Binding shiftB = FindLayer(source, 1);
            if (layer == 0)
            {
                if (baseB != null && shiftB != null)
                {
                    // Clearing only the base layer must not promote the Shift output to the base layer.
                    baseB.Output = OutputType.None; baseB.Code = 0; baseB.Modifiers = 0; baseB.MacroId = ""; baseB.Mode = ActivationMode.Hold;
                }
                else if (baseB != null)
                {
                    working.Mappings.Remove(baseB);
                }
                if (shiftB != null && shiftB.Output == OutputType.None && (baseB == null || baseB.Output == OutputType.None))
                {
                    working.Mappings.Remove(baseB);
                    working.Mappings.Remove(shiftB);
                }
            }
            else if (shiftB != null)
            {
                working.Mappings.Remove(shiftB);
            }
        }

        private void SetLaunchOnStart(bool on)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) throw new InvalidOperationException("无法打开当前用户的启动项注册表键。");
                    if (on) key.SetValue("PulsePad", "\"" + Application.ExecutablePath + "\" --minimized");
                    else key.DeleteValue("PulsePad", false);
                }
                SetStatus(on ? "已启用开机启动（最小化到任务栏，不会自动开始模拟）。" : "已关闭开机启动。", Theme.Muted);
            }
            catch (Exception ex)
            {
                launchSwitch.Checked = IsLaunchOnStart();
                launchSwitch.Invalidate();
                SetStatus("无法修改开机启动项：" + ex.Message, Theme.Red);
            }
        }

        private static bool IsLaunchOnStart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (key == null) return false;
                    object v = key.GetValue("PulsePad");
                    return v != null;
                }
            }
            catch { return false; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            closing = true;
            uiTimer.Stop(); refreshTimer.Stop();
            try { StopTest(); } catch { }
            DisposeRuntime();
        }

        private void DisposeRuntime()
        {
            MappingService s = service;
            service = null;
            if (s != null)
            {
                try { s.Dispose(); } catch { }
            }
        }

        public void QuitApplication()
        {
            if (closing && !IsDisposed)
            {
                // A second timer tick (or test code) may call QuitApplication again after Close was
                // requested but before the form finished closing. Calling Close again inside the
                // pending close can re-enter the modal loop; actively ExitThread guarantees exit.
                Close();
                Application.ExitThread();
                return;
            }
            closing = true;
            uiTimer.Stop(); refreshTimer.Stop();
            try { StopTest(); } catch { }
            DisposeRuntime();
            Close();
            // Modal ShowDialog loops keep running until ExitThread is requested, even after Close().
            Application.ExitThread();
        }

        // ---------- Sidebar painting and hit testing ----------

        private List<Profile> Profiles { get { return store.Data.Profiles; } }

        private int ProfileRowHeight { get { return sidebar.Height < 735 ? 44 : 49; } }
        private int MaxVisibleProfiles { get { return sidebar.Height < 735 ? 5 : 7; } }

        private void RebuildSideHits()
        {
            sideHits.Clear();
            int maxVisible = MaxVisibleProfiles;
            int maxOffset = Math.Max(0, Profiles.Count - maxVisible);
            if (profileOffset > maxOffset) profileOffset = maxOffset;
            if (profileOffset < 0) profileOffset = 0;
            int y = 337;
            int visibleCount = Math.Min(Math.Max(0, Profiles.Count - profileOffset), maxVisible);
            for (int i = 0; i < visibleCount; i++)
            {
                sideHits.Add(new SideHit { Bounds = new RectangleF(16, y + i * ProfileRowHeight, 220, ProfileRowHeight - 6), Kind = "profile", Id = Profiles[profileOffset + i].Id });
            }
        }

        private SideHit SideHitAt(Point p)
        {
            RebuildSideHits();
            foreach (SideHit h in sideHits) if (h.Bounds.Contains(p)) return h;
            return null;
        }

        private void SidebarMouseMove(object sender, MouseEventArgs e)
        {
            SideHit h = SideHitAt(e.Location);
            string id = h != null ? h.Id : null;
            sidebar.Cursor = h != null ? Cursors.Hand : Cursors.Default;
            if (id != sideHoverId) { sideHoverId = id; sidebar.Invalidate(); }
        }

        private void SidebarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                SideHit h = SideHitAt(e.Location);
                if (h != null) ShowProfileMenu(Profiles.Find(delegate(Profile p) { return p.Id == h.Id; }), e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            // Header/sidebar utilities have fixed hit zones.
            Rectangle launchRect = new Rectangle(20, 84, 92, 24);
            if (launchRect.Contains(e.Location)) { launchSwitch.Checked = !launchSwitch.Checked; launchSwitch.Invalidate(); SetLaunchOnStart(launchSwitch.Checked); return; }
            Rectangle addRect = new Rectangle(16, 284, 228, 42);
            if (addRect.Contains(e.Location) && !addProfileButton.Bounds.Contains(e.Location)) { AddProfile(); return; }
            if (e.Y >= 330 && e.Y < 337 + MaxVisibleProfiles * ProfileRowHeight)
            {
                SideHit h = SideHitAt(e.Location);
                if (h != null && e.X >= 196)
                {
                    Profile hovered = Profiles.Find(delegate(Profile p) { return p.Id == h.Id; });
                    if (hovered != null) ShowProfileMenu(hovered, new Point(120, e.Y));
                }
                else if (h != null) SelectProfile(Profiles.Find(delegate(Profile p) { return p.Id == h.Id; }));
                else if (e.X >= 216 && Profiles.Count > MaxVisibleProfiles) ScrollProfileOffset(e.Y < 520 ? -1 : 1);
                return;
            }
        }
        private int profileOffset;

        private void ScrollProfileOffset(int delta)
        {
            int max = Math.Max(0, Profiles.Count - MaxVisibleProfiles);
            profileOffset = Math.Max(0, Math.Min(max, profileOffset + delta));
            sidebar.Invalidate();
        }

        private void ShowProfileMenu(Profile p, Point location)
        {
            if (p == null) return;
            ContextMenuStrip menu = new ContextMenuStrip { Font = Theme.Ui(9f), ShowImageMargin = false, BackColor = Theme.Surface2, ForeColor = Theme.TextColor };
            if (p != working) menu.Items.Add("切换到此配置", null, delegate { SelectProfile(p); });
            menu.Items.Add("重命名…", null, delegate { SelectProfile(p); RenameActive(); });
            menu.Items.Add("创建副本", null, delegate { SelectProfile(p); DuplicateActive(); });
            menu.Items.Add("导出…", null, delegate { SelectProfile(p); ExportActive(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("删除配置…", null, delegate { SelectProfile(p); DeleteActive(); });
            menu.Show(sidebar, location);
        }

        private void PaintSidebar(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Sidebar);
            Theme.HighQuality(g);
            int W = sidebar.Width;
            // Logo
            using (Bitmap logo = Branding.Logo(36)) g.DrawImage(logo, 19, 24, 36, 36);
            Theme.Text(g, "PulsePad", Theme.Ui(16f, FontStyle.Bold), Theme.TextColor, 65, 22);
            Theme.Text(g, "手柄映射工作台", sideSmallFont, Theme.Faint, 67, 48);
            using (Pen p = new Pen(Theme.StrokeSoft, 1f)) g.DrawLine(p, 16, 79, W - 16, 79);

            // Auto-start switch drawn into the sidebar strip, above nav.
            Rectangle launchRect = new Rectangle(20, 84, 92, 24);
            Theme.Text(g, "开机启动", sideSmallFont, Theme.Muted, 68, 88);
            // Actual interactive switch is overlaid below.
            using (Pen p = new Pen(Theme.StrokeSoft, 1f)) g.DrawLine(p, 16, 276, W - 16, 276);

            Theme.Text(g, "我的配置", sideTitleFont, Theme.Faint, 24, 300);
            RebuildSideHits();
            int maxVisible = MaxVisibleProfiles;
            int rowH = ProfileRowHeight;
            if (profileOffset > Profiles.Count - maxVisible) profileOffset = Math.Max(0, Profiles.Count - maxVisible);
            for (int n = 0; n < Math.Min(maxVisible, Profiles.Count - profileOffset); n++)
            {
                Profile p = Profiles[profileOffset + n];
                SideHit h = sideHits[n];
                bool isActive = p.Id == working.Id;
                bool hover = h.Id == sideHoverId;
                RectangleF r = h.Bounds;
                if (isActive) { Theme.FillRound(g, Theme.AccentDark, r, 8); Theme.DrawRound(g, Theme.Alpha(Theme.Accent, 65), r, 8); }
                else if (hover) Theme.FillRound(g, Theme.Surface2, r, 8);
                if (isActive) Theme.FillRound(g, Theme.Accent, new RectangleF(r.X + 1, r.Y + 12, 3, 19), 1.5f);
                using (SolidBrush b = new SolidBrush(isActive ? Theme.Accent : Theme.Faint))
                    g.FillEllipse(b, r.X + 16, r.Y + 17, 6, 6);
                int count = p.Mappings != null ? CountMapped(p) : 0;
                RectangleF nameR = new RectangleF(r.X + 30, r.Y + 2, r.Width - 64, 25);
                StringFormat sf = Theme.Align(ContentAlignment.MiddleLeft);
                Theme.Text(g, p.Name, isActive ? sideFont : profileFont, isActive ? Theme.TextColor : Theme.Hex("#C3D2DC"), nameR, sf);
                sf.Dispose();
                Theme.Text(g, count + " 项映射", sideSmallFont, isActive ? Theme.Hex("#7EDFC9") : Theme.Faint, r.X + 31, r.Y + 24);
                // small ellipsis button on active or hover row
                if (isActive || hover)
                {
                    using (SolidBrush b = new SolidBrush(isActive ? Theme.Accent : Theme.Muted))
                    {
                        for (int d = 0; d < 3; d++) g.FillEllipse(b, r.Right - 27 + d * 5, r.Y + 19, 2.5f, 2.5f);
                    }
                }
            }
            if (Profiles.Count > maxVisible)
            {
                Theme.Text(g, "滚轮或点击右侧边栏翻页  " + (profileOffset + 1) + "–" + Math.Min(Profiles.Count, profileOffset + maxVisible) + " / " + Profiles.Count, Theme.Ui(7.5f), Theme.Faint, 22, 337 + maxVisible * rowH + 4);
            }

            // Connection card anchored to the bottom, above the footer.
            int cardY = sidebar.Height - 117;
            if (Profiles.Count > maxVisible) cardY -= 8;
            RectangleF card = new RectangleF(16, cardY, W - 32, 101);
            Theme.FillRound(g, Theme.Surface, card, 11);
            Theme.DrawRound(g, Theme.StrokeSoft, card, 11);
            bool on = telemetryConnected;
            string activeName = "";
            try { activeName = service != null && service.IsEnabled ? "正在映射" : "待机"; } catch { activeName = "待机"; }
            using (SolidBrush b = new SolidBrush(on ? Theme.Alpha(Theme.Green, 25) : Theme.Surface2)) g.FillEllipse(b, card.X + 14, card.Y + 17, 26, 26);
            using (Pen pen = new Pen(on ? Theme.Green : Theme.Faint, 1.6f))
            {
                float cx = card.X + 27, cy = card.Y + 30;
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - 6, cy + 4, cx - 6, cy);
                g.DrawLine(pen, cx - 2, cy + 4, cx - 2, cy - 3);
                g.DrawLine(pen, cx + 2, cy + 4, cx + 2, cy - 1);
                g.DrawLine(pen, cx + 6, cy + 4, cx + 6, cy - 5);
            }
            Theme.Text(g, on ? "XInput 手柄" : "等待手柄连接", Theme.Ui(9.25f, FontStyle.Bold), on ? Theme.TextColor : Theme.Hex("#C4D3DD"), card.X + 49, card.Y + 14);
            string sub = on ? "槽位 " + (service.Status.Slot + 1) + "  ·  " + BatteryText(service.Status.BatteryPercent) : "使用 USB 或无线接收器连接";
            Theme.Text(g, sub, Theme.Ui(8f), on ? Theme.Green : Theme.Faint, card.X + 49, card.Y + 35);
            using (Pen p = new Pen(Theme.StrokeSoft, 1f)) g.DrawLine(p, card.X + 13, card.Y + 57, card.Right - 13, card.Y + 57);
            Theme.Text(g, "输入后端", Theme.Ui(8f), Theme.Faint, card.X + 14, card.Y + 68);
            Theme.Text(g, on ? service.BackendName.Replace(".dll", "") : "XInput 1.4 / 1.3", Theme.Ui(8f), Theme.Muted, card.X + 76, card.Y + 68);
            Theme.Text(g, activeName, Theme.Ui(8f), service != null && service.IsEnabled ? Theme.Accent : Theme.Faint, new RectangleF(card.X + 13, card.Y + 69, card.Width - 26, 22), Theme.Align(ContentAlignment.MiddleRight));
            using (Pen p = new Pen(Theme.Alpha(Theme.Stroke, 200), 1f)) g.DrawLine(p, W - 1, 0, W - 1, sidebar.Height);
        }

        private static int CountMapped(Profile p)
        {
            int count = 0;
            if (p.Mappings == null) return 0;
            foreach (Binding b in p.Mappings) if (b.Output != OutputType.None) count++;
            return count;
        }

        private static string BatteryText(int percent)
        {
            if (percent < 0) return "已连接";
            if (percent >= 95) return "电量充足";
            return "电量约 " + percent + "%";
        }

    }

    public sealed class StickPage : UserControl
    {
        private Profile profile;
        private readonly MainForm app;
        private StickMouse left, right;
        private PadSnapshot live = new PadSnapshot();
        private bool connected;
        private readonly Font titleFont = Theme.Ui(13f, FontStyle.Bold);
        private readonly Font smallFont = Theme.Ui(8.5f);
        private readonly Font tinyFont = Theme.Ui(8.25f);
        private readonly Font monoFont = Theme.Mono(8.5f, FontStyle.Bold);
        private readonly Font boldSmall = Theme.Ui(8.75f, FontStyle.Bold);
        private readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 33 };
        private readonly List<RectangleF> hitRects = new List<RectangleF>();
        private readonly List<string> hitActions = new List<string>();
        private int draggingSlider = -1;
        private readonly ToolTip tip = new ToolTip();
        private float cursorX, cursorY;
        private bool cursorInit;

        public StickPage(MainForm app)
        {
            this.app = app;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            Font = Theme.Ui(9f);
            tip.InitialDelay = 350;
            anim.Tick += delegate { Animate(); };
            anim.Start();
            SetProfile(app.Working);
        }

        public void SetProfile(Profile p)
        {
            profile = p;
            left = p.LeftStick;
            right = p.RightStick;
            Invalidate();
        }
        public void RefreshView() { Invalidate(); }
        public void SetLive(PadSnapshot snap, bool isConnected)
        {
            live = snap ?? new PadSnapshot();
            connected = isConnected;
        }
        private void Animate()
        {
            if (!Visible || profile == null || !IsHandleCreated) return;
            Invalidate();
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) Invalidate(); }

        private float Sx { get { return Width / 1090f; } }
        private int CardHeight { get { return Height < 740 ? 284 : 306; } }
        private int CardGap { get { return Height < 740 ? 12 : 16; } }
        private int CardTop { get { return 100; } }
        private RectangleF CardRect(int index) { return new RectangleF(22, CardTop + index * (CardHeight + CardGap), Width - 44, CardHeight); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.HighQuality(g);
            if (profile == null || Width < 200) return;
            int W = Width;
            RectangleF banner = new RectangleF(22, 10, W - 44, 74);
            Theme.FillRound(g, Theme.Surface, banner, 12);
            Theme.DrawRound(g, Theme.StrokeSoft, banner, 12);
            Theme.Text(g, "把摇杆变成鼠标", titleFont, Theme.TextColor, 40, 18);
            Theme.Text(g, "右摇杆通常用于瞄准或控制光标。鼠标指针使用系统 SendInput 相对移动，不会锁定或抢夺前台焦点。", smallFont, Theme.Muted, 41, 51);

            hitRects.Clear(); hitActions.Clear();
            DrawStickCard(g, CardRect(0), left, "左摇杆", "LEFT STICK", 0, false);
            DrawStickCard(g, CardRect(1), right, "右摇杆", "RIGHT STICK", 1, true);
            int footY = (int)Math.Min(Height - 24, CardRect(1).Bottom + 7);
            if (footY > CardRect(1).Bottom + 2)
                Theme.Text(g, "改动会立即生效并自动保存。敏感度 100–4000 px/s  ·  死区 5–50%  ·  曲线 100–300%", tinyFont, Theme.Faint, 26, footY);
        }

        private void DrawStickCard(Graphics g, RectangleF card, StickMouse cfg, string title, string kicker, int index, bool isRight)
        {
            Theme.FillRound(g, Theme.Surface, card, 14);
            Theme.DrawRound(g, Theme.StrokeSoft, card, 14);
            float x = card.X + 22, y = card.Y;
            float scaleY = card.Height / 306f;
            float yv = y + 103 + (card.Height - 306) / 2f; // Slider block is vertically centered in the card.
            float width = card.Width;
            Theme.Text(g, title, Theme.Ui(11f, FontStyle.Bold), Theme.TextColor, x, y + 15);
            Theme.Text(g, kicker, Theme.Mono(7.5f), Theme.Faint, x + 4, y + 41);
            // Header switch at right
            RectangleF sw = new RectangleF(card.Right - 66, y + 21, 44, 26);
            using (GraphicsPath p = Theme.Pill(sw))
            using (SolidBrush b = new SolidBrush(cfg.Enabled ? Theme.Accent : Theme.Surface3)) g.FillPath(b, p);
            float d = sw.Height - 6;
            using (SolidBrush b = new SolidBrush(cfg.Enabled ? Theme.AccentInk : Theme.Hex("#B1C2CE"))) g.FillEllipse(b, cfg.Enabled ? sw.Right - d - 3 : sw.X + 3, sw.Y + 3, d, d);
            Theme.Text(g, cfg.Enabled ? "已启用" : "已停用", boldSmall, cfg.Enabled ? Theme.Accent : Theme.Muted, new RectangleF(card.Right - 142, y + 18, 72, 30), Theme.Align(ContentAlignment.MiddleRight));
            hitRects.Add(new RectangleF(card.Right - 146, y + 12, 132, 44)); hitActions.Add("toggle" + index);
            using (Pen p = new Pen(Theme.StrokeSoft, 1f)) g.DrawLine(p, card.X + 20, y + 69, card.Right - 20, y + 69);

            // Live joystick scope
            float scopeD = Math.Min(176, card.Height - 104);
            RectangleF scope = new RectangleF(x + 2, y + 76 + (card.Height - 84 - scopeD) / 2f, scopeD, scopeD);
            Theme.FillRound(g, Theme.Hex("#0E1720"), scope, scopeD / 2f);
            Theme.DrawRound(g, Theme.Stroke, scope, scopeD / 2f, 1.3f);
            float cx = scope.X + scopeD / 2, cy = scope.Y + scopeD / 2, rad = scopeD / 2 - 8;
            using (Pen p = new Pen(Theme.StrokeSoft, 1f))
            {
                g.DrawEllipse(p, cx - rad * 0.5f, cy - rad * 0.5f, rad, rad);
                g.DrawLine(p, cx - rad, cy, cx + rad, cy);
                g.DrawLine(p, cx, cy - rad, cx, cy + rad);
            }
            float dz = cfg.DeadzonePercent / 100f;
            using (Pen p = new Pen(Theme.Alpha(Theme.Amber, 110), 1f)) { p.DashStyle = DashStyle.Dash; g.DrawEllipse(p, cx - rad * dz, cy - rad * dz, rad * dz * 2, rad * dz * 2); }
            float nx = isRight ? live.RightX / 32767f : live.LeftX / 32767f;
            float ny = isRight ? live.RightY / 32767f : live.LeftY / 32767f;
            float mag = (float)Math.Sqrt(nx * nx + ny * ny);
            if (mag > 1) { nx /= mag; ny /= mag; mag = 1; }
            using (Pen p = new Pen(Theme.Alpha(Theme.Accent, cfg.Enabled ? 185 : 80), 2f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                if (mag > 0.01f) g.DrawLine(p, cx, cy, cx + nx * rad * mag, cy - ny * rad * mag);
            }
            float kr = 16;
            using (SolidBrush b = new SolidBrush(cfg.Enabled ? Theme.Accent : Theme.Hex("#587181"))) g.FillEllipse(b, cx + nx * rad * mag - kr, cy - ny * rad * mag - kr, kr * 2, kr * 2);
            using (Pen p = new Pen(Theme.Alpha(Theme.AccentInk, 200), 1.5f)) g.DrawEllipse(p, cx + nx * rad * mag - kr + 3, cy - ny * rad * mag - kr + 3, kr * 2 - 6, kr * 2 - 6);
            StringFormat cf = Theme.Align(ContentAlignment.MiddleCenter);
            Theme.Text(g, cfg.Enabled ? "实时输入" : "已停用", tinyFont, cfg.Enabled ? Theme.Green : Theme.Faint, new RectangleF(scope.X, scope.Bottom + 7, scope.Width, 20), cf);
            cf.Dispose();

            // Sliders on the right of the scope
            float sx = x + scopeD + 32;
            float simW = Width < 1000 ? 176 : 200;
            float sliderWidth = Math.Max(180, card.Right - 26 - sx - simW - 22);
            DrawSlider(g, sx, yv + 0, sliderWidth, "鼠标速度（敏感度）", cfg.Sensitivity, 100, 4000, 100, " px/s", "slider0", "满偏时每秒移动的像素数。");
            DrawSlider(g, sx, yv + 56, sliderWidth, "摇杆死区", cfg.DeadzonePercent, 5, 50, 1, "%", "slider1", "低于该幅度的摇杆偏移会被忽略，用于过滤漂移。");
            DrawSlider(g, sx, yv + 112, sliderWidth, "响应曲线", cfg.CurvePercent, 100, 300, 5, "%", "slider2", "100% 为线性；数值越高，低幅度输入下的指针越慢、越精细。");
            // Invert toggle
            RectangleF inv = new RectangleF(sx + 3, yv + 173, 154, 28);
            Theme.DrawCheck(g, inv.X + 8, inv.Y + 14, cfg.InvertY, true);
            Theme.Text(g, "反转 Y 轴", smallFont, Theme.TextColor, inv.X + 25, inv.Y + 5);
            hitRects.Add(new RectangleF(sx - 8, yv + 164, 190, 46)); hitActions.Add("invert" + index);

            // Small cursor simulation box
            RectangleF sim = new RectangleF(card.Right - simW - 26, y + 87, simW, Math.Min(198, card.Height - 105));
            Theme.FillRound(g, Theme.Hex("#0E1720"), sim, 10);
            Theme.DrawRound(g, Theme.StrokeSoft, sim, 10);
            Theme.Text(g, "输出预览", Theme.Ui(8f, FontStyle.Bold), Theme.Muted, sim.X + 13, sim.Y + 11);
            Theme.Text(g, cfg.Enabled ? cfg.Sensitivity + " px/s" : "OFF", monoFont, cfg.Enabled ? Theme.Accent : Theme.Faint, sim.X + 16, sim.Y + 33);
            RectangleF field = new RectangleF(sim.X + 13, sim.Y + 61, sim.Width - 26, sim.Height - 75);
            Theme.FillRound(g, Theme.Hex("#0A1219"), field, 6);
            Theme.DrawRound(g, Theme.StrokeSoft, field, 6);
            using (Pen p = new Pen(Theme.Alpha(Theme.StrokeSoft, 160), 1f))
            {
                for (int i = 1; i < 4; i++) g.DrawLine(p, field.X + 8, field.Y + field.Height * i / 4, field.Right - 8, field.Y + field.Height * i / 4);
                for (int i = 1; i < 4; i++) g.DrawLine(p, field.X + field.Width * i / 4, field.Y + 7, field.X + field.Width * i / 4, field.Bottom - 7);
            }
            if (!cursorInit) { cursorX = field.X + field.Width / 2; cursorY = field.Y + field.Height / 2; cursorInit = true; }
            // Move a decorative pointer inside the preview based on the live stick, scaled gently.
            if (cfg.Enabled && connected)
            {
                float strength = mag > dz ? (mag - dz) / (1 - dz) : 0;
                float vx = nx / Math.Max(0.001f, mag) * strength * 240f;
                float vy = ny / Math.Max(0.001f, mag) * strength * 240f * (cfg.InvertY ? -1 : 1);
                cursorX += vx / 30f; cursorY -= vy / 30f;
            }
            if (cursorX < field.X + 9) cursorX = field.X + 9;
            if (cursorX > field.Right - 9) cursorX = field.Right - 9;
            if (cursorY < field.Y + 9) cursorY = field.Y + 9;
            if (cursorY > field.Bottom - 9) cursorY = field.Bottom - 9;
            using (Pen p = new Pen(cfg.Enabled ? Theme.Accent : Theme.Faint, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawPolygon(p, new PointF[] { new PointF(cursorX, cursorY), new PointF(cursorX + 1, cursorY + 15), new PointF(cursorX + 5, cursorY + 11), new PointF(cursorX + 9, cursorY + 17), new PointF(cursorX + 12, cursorY + 15), new PointF(cursorX + 8, cursorY + 9), new PointF(cursorX + 13, cursorY + 8) });
            }
        }

        private void DrawSlider(Graphics g, float x, float y, float width, string label, int value, int min, int max, int step, string suffix, string action, string help)
        {
            Theme.Text(g, label, boldSmall, Theme.Hex("#C5D5DF"), x, y);
            string val = value + suffix;
            Theme.Text(g, val, monoFont, Theme.Accent, new RectangleF(x, y - 1, width, 22), Theme.Align(ContentAlignment.MiddleRight));
            float ty = y + 33;
            float fraction = (value - min) / (float)(max - min);
            Theme.FillRound(g, Theme.Surface3, new RectangleF(x, ty, width, 6), 3);
            Theme.FillRound(g, Theme.Accent, new RectangleF(x, ty, Math.Max(6, width * fraction), 6), 3);
            float knobX = x + width * fraction;
            using (SolidBrush b = new SolidBrush(Theme.Hex("#E9FFF7"))) g.FillEllipse(b, knobX - 7, ty - 4, 14, 14);
            using (Pen p = new Pen(Theme.Accent, 1.6f)) g.DrawEllipse(p, knobX - 6, ty - 3, 12, 12);
            hitRects.Add(new RectangleF(x - 10, ty - 14, width + 20, 36)); hitActions.Add(action);
            // Slider ranges are conveyed by the label/value row; drawing tiny min/max captions under
            // closely stacked tracks overlapped the next control's label, so they are intentionally omitted.
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < hitRects.Count; i++)
            {
                if (!hitRects[i].Contains(e.Location)) continue;
                string a = hitActions[i];
                if (a.StartsWith("slider"))
                {
                    draggingSlider = i;
                    ApplySlider(i, e.X);
                    return;
                }
                if (a.StartsWith("toggle"))
                {
                    StickMouse cfg = a.EndsWith("0") ? left : right;
                    cfg.Enabled = !cfg.Enabled;
                    app.CommitProfile();
                    return;
                }
                if (a.StartsWith("invert"))
                {
                    StickMouse cfg = a.EndsWith("0") ? left : right;
                    cfg.InvertY = !cfg.InvertY;
                    app.CommitProfile();
                    return;
                }
            }
        }

        private void ApplySlider(int i, int mouseX)
        {
            // Slider geometry mirrors DrawSlider: x = card.X + 22 + 188 + 32.
            int cardIndex = i / 3;
            int sliderIndex = i % 3;
            float cardW = Width - 44;
            float cardH = CardHeight;
            float scopeD = Math.Min(176, cardH - 104);
            float cardX = 22 + 22 + scopeD + 32;
            float simW = Width < 1000 ? 176 : 200;
            float sliderWidth = Math.Max(180, cardW + 22 - 26 - (scopeD + 54) - simW - 22);
            float fraction = (mouseX - cardX) / sliderWidth;
            fraction = Math.Max(0f, Math.Min(1f, fraction));
            StickMouse cfg = cardIndex == 0 ? left : right;
            if (sliderIndex == 0) cfg.Sensitivity = 100 + (int)Math.Round(fraction * 3900 / 100.0) * 100;
            else if (sliderIndex == 1) cfg.DeadzonePercent = (int)Math.Round(5 + fraction * 45);
            else cfg.CurvePercent = 100 + (int)Math.Round(fraction * 200 / 5.0) * 5;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (draggingSlider >= 0) { ApplySlider(draggingSlider, e.X); return; }
            bool hand = false;
            for (int i = 0; i < hitRects.Count; i++) if (hitRects[i].Contains(e.Location)) { hand = true; break; }
            Cursor = hand ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (draggingSlider >= 0) { draggingSlider = -1; app.CommitProfile(); }
            base.OnMouseUp(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { anim.Stop(); anim.Dispose(); }
            base.Dispose(disposing);
        }
    }
}

namespace PulsePad
{
    /// <summary>
    /// Responsive guide page. All copy is measured and wrapped into the current client width;
    /// when the window is short the page becomes vertically scrollable instead of clipping.
    /// </summary>
    public sealed class GuidePage : UserControl
    {
        private sealed class Section
        {
            public string Number;
            public string Title;
            public Color Tone;
            public string[] Paragraphs;
        }

        private Profile profile;
        private readonly VScrollBar vbar;
        private int scrollY;
        private int contentHeight;
        private readonly List<RectangleF> cardRects = new List<RectangleF>();
        private readonly ToolTip tip = new ToolTip();
        private readonly Font pageTitleFont = Theme.Ui(12.5f, FontStyle.Bold);
        private readonly Font titleFont = Theme.Ui(11.5f, FontStyle.Bold);
        private readonly Font bodyFont = Theme.Ui(9.25f);
        private readonly Font smallFont = Theme.Ui(8.5f);
        private readonly Font badgeFont = Theme.Mono(8.5f, FontStyle.Bold);

        public int ContentHeight { get { return contentHeight; } }
        public int ScrollOffset { get { return scrollY; } }
        public bool CanScroll { get { return scrollingNeeded; } }
        private bool scrollingNeeded;

        public GuidePage(MainForm app)
        {
            cachedMeasureBitmap = new Bitmap(1, 1);
            cachedMeasureGraphics = Graphics.FromImage(cachedMeasureBitmap);
            cachedMeasureGraphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            Font = Theme.Ui(9f);
            vbar = new VScrollBar { Width = 14, Visible = false, TabStop = true };
            vbar.ValueChanged += delegate
            {
                if (suppressScrollEvent) return;
                if (scrollY != vbar.Value) { scrollY = vbar.Value; Invalidate(); }
            };
            Controls.Add(vbar);
            tip.InitialDelay = 350;
            tip.SetToolTip(vbar, "滚动查看完整使用指南");
            SetProfile(app.Working);
        }

        public void SetProfile(Profile p) { profile = p; Invalidate(); }
        public void RefreshView() { Invalidate(); }

        private List<Section> Sections()
        {
            List<Section> list = new List<Section>();
            list.Add(new Section { Number = "01", Title = "连接手柄并启动映射", Tone = Theme.Accent, Paragraphs = new string[]
            {
                "用 USB 数据线或无线接收器连接支持 XInput 的 Xbox 手柄。左侧状态卡显示「XInput 手柄」即已识别。",
                "在「映射工作台」点击手柄按键或下方输入行选中输入，再点击输出框分配键盘、鼠标或宏。",
                "点击右上角「启动映射」（Ctrl+F5）。停止映射、关闭程序或拔掉手柄时，会释放全部模拟按键。"
            } });
            list.Add(new Section { Number = "02", Title = "按住、切换与连发", Tone = Theme.Blue, Paragraphs = new string[]
            {
                "按住 Hold：按下时输出，松开即释放，适合绝大多数游戏操作。",
                "切换 Toggle：按一下持续输出，再按一下关闭；停止映射、切换配置或拔掉手柄时自动复位。",
                "连发 Turbo：按住期间以 1–50 Hz 重复按下并释放；松开手柄按键立即停止。"
            } });
            list.Add(new Section { Number = "03", Title = "基础映射与 Shift 映射", Tone = Theme.Violet, Paragraphs = new string[]
            {
                "列表顶部有两个页签。「基础映射」是平时生效的输出；「Shift 映射」是按住激活键时生效的第二套输出。",
                "先在基础映射中为按键分配输出；再点击「添加激活键…」，勾选一个或几个手柄输入作为 Shift 激活键。",
                "切换到「Shift 映射」页签，点击要变更的输入输出框分配第二套输出。激活键本身不输出，松开后恢复基础映射。"
            } });
            list.Add(new Section { Number = "04", Title = "宏：一个按键执行一串动作", Tone = Theme.Amber, Paragraphs = new string[]
            {
                "在映射输出类型中选择「宏」，点击「新建宏…」编排步骤。每个步骤可以是一个键盘按键或鼠标按键，并单独设置按住时间和间隔时间。",
                "宏可以设置重复次数 1–50；开启「按住循环」后，只要按住手柄按键就会循环执行，松开立即停止并释放当前步骤。"
            } });
            list.Add(new Section { Number = "05", Title = "摇杆控制鼠标", Tone = Theme.Hex("#6FE6A7"), Paragraphs = new string[]
            {
                "在「摇杆与鼠标」中分别启用左摇杆或右摇杆。敏感度决定满偏时的移动速度，死区过滤轻微漂移，响应曲线让小幅推杆更精细。",
                "鼠标移动采用系统 SendInput 相对位移，不会锁定窗口或抢占前台焦点。修改立即生效并自动保存。"
            } });
            list.Add(new Section { Number = "06", Title = "配置与故障排查", Tone = Theme.Red, Paragraphs = new string[]
            {
                "映射、摇杆和宏的修改会自动保存到程序目录的 data\\profiles.json。侧栏可新建、切换、复制、重命名、导出和导入配置。",
                "按键无反应：确认状态卡显示已连接、已点击「启动映射」，并检查是否在正确的映射页签中分配了输出。若游戏以管理员身份运行，请同样以管理员身份启动 PulsePad。"
            } });
            return list;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (cachedMeasureGraphics != null) { cachedMeasureGraphics.Dispose(); cachedMeasureGraphics = null; }
                if (cachedMeasureBitmap != null) { cachedMeasureBitmap.Dispose(); cachedMeasureBitmap = null; }
                if (vbar != null) vbar.Dispose();
                if (tip != null) tip.Dispose();
            }
            base.Dispose(disposing);
        }

        private void LayoutGuide()
        {
            int W = Width;
            if (W < 100) return;
            // During startup the page may briefly report its default 150px width before the parent
            // lays it out. Avoid measuring hundreds of wrapped lines at that tiny width.
            if (W < 360 || Height < 80) return;
            // Scroll offset is owned here: assigning VScrollBar.Value raises ValueChanged, which would
            // otherwise overwrite the pending offset with the clamped old value during resize.
            suppressScrollEvent = true;
            try
            {
            int y = 12;
            int innerW = Math.Max(120, W - 44);
            bool narrow = innerW < 800;
            y += MeasureBanner(innerW) + 12;
            foreach (Section s in Sections())
            {
                int h = MeasureCard(s, narrow ? innerW : (innerW - 16) / 2);
                y += h + 12;
            }
            y += MeasureFooter(innerW) + 12;
            contentHeight = y + 8;
            int max = Math.Max(0, contentHeight - Height);
            if (scrollY > max) scrollY = max;
            if (scrollY < 0) scrollY = 0;
            bool need = max > 0;
            scrollingNeeded = need;
            vbar.Visible = need;
            vbar.SetBounds(W - 16, 0, 14, Height);
            if (need)
            {
                vbar.Minimum = 0;
                vbar.LargeChange = Math.Max(1, Height);
                vbar.SmallChange = 48;
                vbar.Maximum = contentHeight - 1;
                if (vbar.Value != scrollY) vbar.Value = scrollY;
            }
            }
            finally { suppressScrollEvent = false; }
            Invalidate();
        }
        private bool suppressScrollEvent;

        private int MeasureBanner(int innerW)
        {
            {
                Graphics g = CreateMeasureGraphics();
                string intro = "PulsePad 是一款单进程 XInput 手柄映射工具：不注入游戏、不安装驱动、不联网。它在本地把按键、扳机和摇杆转换为键盘、鼠标或宏。";
                int textH = MeasureWrapped(g, intro, smallFont, innerW - 48);
                return 16 + 26 + 4 + textH + 16;
            }
        }

        private int MeasureFooter(int innerW)
        {
            {
                Graphics g = CreateMeasureGraphics();
                int h = 16 + 28 + 10;
                h += MeasureWrapped(g, "✓ 支持：XInput 手柄、键盘组合键、鼠标按键 / 滚轮 / 相对移动、基础与 Shift 映射、切换、连发、宏、配置管理。", bodyFont, innerW - 48) + 7;
                h += MeasureWrapped(g, "— 不包含：虚拟手柄 / 驱动级重映射、陀螺仪、触摸板、外部 .rewasd 配置导入、云同步、RGB 灯效。", bodyFont, innerW - 48) + 7;
                h += MeasureWrapped(g, "当前配置：" + (profile != null ? profile.Name : "") + "  ·  24 个输入  ·  " + (profile != null ? profile.ShiftActivators.Count : 0) + " 个 Shift 激活键  ·  " + (profile != null ? profile.Macros.Count : 0) + " 个宏", smallFont, innerW - 48) + 16;
                return h;
            }
        }

        private int MeasureCard(Section s, int cardW)
        {
            {
                Graphics g = CreateMeasureGraphics();
                int h = 14 + 25 + 8;
                int textW = cardW - 64;
                foreach (string p in s.Paragraphs)
                {
                    h += MeasureWrapped(g, p, bodyFont, textW) + 7;
                }
                return h + 6;
            }
        }
        private Graphics CreateMeasureGraphics()
        {
            if (cachedMeasureGraphics == null)
            {
                cachedMeasureBitmap = new Bitmap(1, 1);
                cachedMeasureGraphics = Graphics.FromImage(cachedMeasureBitmap);
                cachedMeasureGraphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            }
            return cachedMeasureGraphics;
        }
        private Graphics cachedMeasureGraphics;
        private Bitmap cachedMeasureBitmap;
        private bool measuring;
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LayoutGuide();
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (IsHandleCreated) LayoutGuide();
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            base.OnHandleDestroyed(e);
            // WinForms disposes GDI objects, including our cached measurement Graphics, with the handle.
            cachedMeasureGraphics = null;
            cachedMeasureBitmap = null;
            measuring = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(-Math.Sign(e.Delta) * 72);
            base.OnMouseWheel(e);
        }

        public void ScrollBy(int delta)
        {
            if (!scrollingNeeded || contentHeight <= Height) return;
            int max = Math.Max(0, contentHeight - Height);
            int next = Math.Max(0, Math.Min(max, scrollY + delta));
            if (next == scrollY) return;
            scrollY = next;
            suppressScrollEvent = true;
            if (vbar.Value != scrollY) vbar.Value = scrollY;
            suppressScrollEvent = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.HighQuality(g);
            if (Width < 100 || Height < 40) return;
            // Recompute geometry on every paint so profile/state changes are reflected immediately.
            int W = Width;
            int innerW = Math.Max(120, W - 44);
            bool narrow = innerW < 800;
            int contentX = 22;
            int y = 12 - scrollY;

            // Banner
            int bh = MeasureBanner(innerW);
            RectangleF banner = new RectangleF(contentX, y, innerW, bh);
            using (LinearGradientBrush bg = new LinearGradientBrush(banner, Theme.Hex("#123036"), Theme.Hex("#152530"), 0f))
            using (GraphicsPath p = Theme.Round(banner, 13)) g.FillPath(bg, p);
            Theme.DrawRound(g, Theme.Hex("#224B4F"), banner, 13);
            Theme.Text(g, "轻量、透明、可控", pageTitleFont, Theme.TextColor, contentX + 22, y + 14);
            DrawWrapped(g, "PulsePad 是一款单进程 XInput 手柄映射工具：不注入游戏、不安装驱动、不联网。它在本地把按键、扳机和摇杆转换为键盘、鼠标或宏。", smallFont, Theme.Muted, new RectangleF(contentX + 24, y + 46, innerW - 48, bh));
            y += bh + 12;

            // Cards: two columns when wide enough, single column otherwise. Heights come from wrapped text.
            List<Section> sections = Sections();
            if (!narrow)
            {
                int gap = 16;
                int colW = (innerW - gap) / 2;
                for (int i = 0; i < sections.Count; i += 2)
                {
                    int leftH = MeasureCard(sections[i], colW);
                    int rightH = i + 1 < sections.Count ? MeasureCard(sections[i + 1], colW) : 0;
                    int rowH = Math.Max(leftH, rightH);
                    DrawCard(g, new RectangleF(contentX, y, colW, rowH), sections[i]);
                    if (i + 1 < sections.Count) DrawCard(g, new RectangleF(contentX + colW + gap, y, colW, rowH), sections[i + 1]);
                    y += rowH + 12;
                }
            }
            else
            {
                foreach (Section s in sections)
                {
                    int h = MeasureCard(s, innerW);
                    DrawCard(g, new RectangleF(contentX, y, innerW, h), s);
                    y += h + 12;
                }
            }

            // Footer note with scope summary and current profile.
            int fh = MeasureFooter(innerW);
            RectangleF note = new RectangleF(contentX, y, innerW, fh);
            Theme.FillRound(g, Theme.Surface, note, 12);
            Theme.DrawRound(g, Theme.StrokeSoft, note, 12);
            Theme.Text(g, "适用范围与当前配置", titleFont, Theme.TextColor, note.X + 22, note.Y + 14);
            float ny = note.Y + 47;
            int tw = innerW - 48;
            ny = DrawWrapped(g, "✓ 支持：XInput 手柄、键盘组合键、鼠标按键 / 滚轮 / 相对移动、基础与 Shift 映射、切换、连发、宏、配置管理。", bodyFont, Theme.Hex("#C3D3DD"), new RectangleF(note.X + 24, ny, tw, fh)) + 7;
            ny = DrawWrapped(g, "— 不包含：虚拟手柄 / 驱动级重映射、陀螺仪、触摸板、外部 .rewasd 配置导入、云同步、RGB 灯效。", bodyFont, Theme.Muted, new RectangleF(note.X + 24, ny, tw, fh)) + 7;
            DrawWrapped(g, "当前配置：" + (profile != null ? profile.Name : "") + "  ·  24 个输入  ·  " + (profile != null ? profile.ShiftActivators.Count : 0) + " 个 Shift 激活键  ·  " + (profile != null ? profile.Macros.Count : 0) + " 个宏", smallFont, Theme.Accent, new RectangleF(note.X + 24, ny, tw, fh));
        }

        private int MeasureWrapped(Graphics g, string text, Font font, int width)
        {
            // Guard against re-entrant WM_SIZE/Layout messages raised while GDI processes wrapped text.
            if (measuring) return 24;
            measuring = true;
            try
            {
                SizeF s = g.MeasureString(text, font, Math.Max(20, width));
                return (int)Math.Ceiling(s.Height);
            }
            finally { measuring = false; }
        }

        private float DrawWrapped(Graphics g, string text, Font font, Color color, RectangleF bounds)
        {
            int h = MeasureWrapped(g, text, font, (int)bounds.Width);
            RectangleF r = new RectangleF(bounds.X, bounds.Y, bounds.Width, h + 4);
            using (SolidBrush b = new SolidBrush(color))
            {
                g.DrawString(text, font, b, r);
            }
            return bounds.Y + h;
        }

        private void DrawCard(Graphics g, RectangleF card, Section s)
        {
            Theme.FillRound(g, Theme.Surface, card, 12);
            Theme.DrawRound(g, Theme.StrokeSoft, card, 12);
            RectangleF badge = new RectangleF(card.X + 18, card.Y + 13, 32, 24);
            Theme.FillRound(g, Theme.Alpha(s.Tone, 30), badge, 6);
            Theme.Text(g, s.Number, badgeFont, s.Tone, badge, Theme.Align(ContentAlignment.MiddleCenter));
            Theme.Text(g, s.Title, titleFont, Theme.TextColor, card.X + 60, card.Y + 11);
            float yy = card.Y + 47;
            float textW = card.Width - 64;
            foreach (string p in s.Paragraphs)
            {
                int h = MeasureWrapped(g, p, bodyFont, (int)textW);
                using (SolidBrush dot = new SolidBrush(Theme.Alpha(s.Tone, 220))) g.FillEllipse(dot, card.X + 25, yy + 7, 4, 4);
                RectangleF pr = new RectangleF(card.X + 38, yy, textW, h + 3);
                using (SolidBrush b = new SolidBrush(Theme.Hex("#BDD0DC")))
                    g.DrawString(p, bodyFont, b, pr);
                yy += h + 7;
            }
        }
    }
}
