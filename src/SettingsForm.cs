using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace MacintoshWallpaper
{
    /// <summary>
    /// Sleek, DPI-aware custom slider that replaces Win32 TrackBar (eliminating oversized AutoSize overlap bugs).
    /// </summary>
    public class ModernSlider : Control
    {
        private int _minimum = 0;
        private int _maximum = 100;
        private int _value = 50;
        private bool _dragging = false;
        private bool _hovered = false;

        public event EventHandler ValueChanged;

        public int Minimum
        {
            get { return _minimum; }
            set { _minimum = value; if (_value < _minimum) Value = _minimum; Invalidate(); }
        }

        public int Maximum
        {
            get { return _maximum; }
            set { _maximum = Math.Max(_minimum + 1, value); if (_value > _maximum) Value = _maximum; Invalidate(); }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(_minimum, Math.Min(_maximum, value));
                if (_value != clamped)
                {
                    _value = clamped;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public ModernSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint |
                     ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
        }

        private void UpdateFromMouseX(int mouseX)
        {
            int pad = Height / 2;
            int trackW = Math.Max(1, Width - pad * 2);
            double ratio = Math.Max(0.0, Math.Min(1.0, (double)(mouseX - pad) / trackW));
            Value = _minimum + (int)Math.Round(ratio * (_maximum - _minimum));
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                _dragging = true;
                Capture = true;
                UpdateFromMouseX(e.X);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
                UpdateFromMouseX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int step = Math.Max(1, (_maximum - _minimum) / 25);
            Value += (e.Delta > 0 ? step : -step);
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            float h = Height;
            float w = Width;
            float thumbR = Math.Max(6f, h * 0.34f);
            float pad = thumbR + 2f;
            float trackW = Math.Max(4f, w - pad * 2f);
            float trackH = Math.Max(4f, h * 0.20f);
            float trackY = (h - trackH) * 0.5f;

            float frac = (_maximum > _minimum) ? (float)(_value - _minimum) / (_maximum - _minimum) : 0f;
            float thumbX = pad + frac * trackW;
            float thumbY = h * 0.5f;

            // Background track pill
            using (GraphicsPath bgPath = RoundedRect(pad, trackY, trackW, trackH, trackH * 0.5f))
            using (SolidBrush bgBrush = new SolidBrush(Color.FromArgb(214, 214, 222)))
            {
                g.FillPath(bgBrush, bgPath);
            }

            // Active filled track pill
            float fillW = Math.Max(trackH, thumbX - pad);
            using (GraphicsPath fgPath = RoundedRect(pad, trackY, fillW, trackH, trackH * 0.5f))
            using (SolidBrush fgBrush = new SolidBrush(Color.FromArgb(0, 122, 255)))
            {
                g.FillPath(fgBrush, fgPath);
            }

            // Circular thumb shadow + body + accent ring
            RectangleF shadowRect = new RectangleF(thumbX - thumbR, thumbY - thumbR + 1.2f, thumbR * 2f, thumbR * 2f);
            using (SolidBrush shBrush = new SolidBrush(Color.FromArgb(32, 0, 0, 0)))
                g.FillEllipse(shBrush, shadowRect);

            RectangleF thumbRect = new RectangleF(thumbX - thumbR, thumbY - thumbR, thumbR * 2f, thumbR * 2f);
            Color fillCol = _dragging ? Color.FromArgb(0, 108, 232) : Color.White;
            Color ringCol = (_dragging || _hovered) ? Color.FromArgb(0, 112, 240) : Color.FromArgb(180, 182, 192);
            using (SolidBrush tb = new SolidBrush(fillCol))
                g.FillEllipse(tb, thumbRect);
            using (Pen tp = new Pen(ringCol, _dragging ? 1.8f : 1.4f))
                g.DrawEllipse(tp, thumbRect);
        }

        private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(Math.Min(w, h), r * 2f);
            if (d <= 0.5f)
            {
                path.AddRectangle(new RectangleF(x, y, w, h));
                return path;
            }
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public class SettingsForm : Form
    {
        private readonly AssetBundle _assets;
        private readonly DesktopWallpaperManager _manager;
        private float _dpi = 1.0f;

        private Panel _previewHost;
        private Button _btnSetDefaultWall;
        private Button _btnCustomDefaultWall;

        private ComboBox _cmbTheme;
        private ComboBox _cmbScene;
        private ComboBox _cmbBehavior;
        private ComboBox _cmbVSync;
        private ModernSlider _sldSpeed;
        private Label _lblSpeedVal;
        private ModernSlider _sldZoom;
        private Label _lblZoomVal;
        private CheckBox _chkPauseFullscreen;
        private CheckBox _chkMultiMonitor;
        private CheckBox _chkLockScreen;
        private CheckBox _chkAutoStart;

        private struct ComboItem<T>
        {
            public string Label;
            public T Value;
            public override string ToString() { return Label; }
        }

        private int S(int px) { return (int)Math.Round(px * _dpi); }
        private Point SP(int x, int y) { return new Point(S(x), S(y)); }
        private Size SS(int w, int h) { return new Size(S(w), S(h)); }

        public SettingsForm(AssetBundle assets, DesktopWallpaperManager manager, Icon appIcon)
        {
            _assets = assets;
            _manager = manager;

            AutoScaleMode = AutoScaleMode.None;
            using (Graphics g = CreateGraphics())
            {
                _dpi = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            Text = "Macintosh 壁纸";
            Icon = appIcon;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(246, 246, 248);
            Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular);

            BuildUI();
            LoadValuesFromConfig();
        }

        private void BuildUI()
        {
            // Left Column (x = 20, width = 440)
            int leftX = 20;
            int leftW = 440;

            Panel previewBorder = new Panel
            {
                Location = SP(leftX, 20),
                Size = SS(leftW, 280),
                BackColor = Color.FromArgb(32, 32, 36),
                Padding = new Padding(S(2))
            };
            _previewHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Black
            };
            previewBorder.Controls.Add(_previewHost);
            Controls.Add(previewBorder);

            int gap4 = 8;
            int btn4W = (leftW - gap4 * 3) / 4; // 104
            int row1Y = 314;

            Button btnNextScene = CreateStyledButton("下一场景", SP(leftX, row1Y), SS(btn4W, 36), false);
            btnNextScene.Click += (s, e) => _manager.NextSceneAll();
            Controls.Add(btnNextScene);

            Button btnFullscreenTest = CreateStyledButton("全屏预览", SP(leftX + (btn4W + gap4) * 1, row1Y), SS(btn4W, 36), false);
            btnFullscreenTest.Click += (s, e) => Program.LaunchFullscreenScreensaver(_assets, _manager.Config);
            Controls.Add(btnFullscreenTest);

            Button btnExport6K = CreateStyledButton("导出 6K", SP(leftX + (btn4W + gap4) * 2, row1Y), SS(btn4W, 36), false);
            btnExport6K.Click += OnExport6KClicked;
            Controls.Add(btnExport6K);

            Button btnInstallScr = CreateStyledButton("生成 .scr", SP(leftX + (btn4W + gap4) * 3, row1Y), SS(leftW - (btn4W + gap4) * 3, 36), false);
            btnInstallScr.Click += OnExportScreensaverClicked;
            Controls.Add(btnInstallScr);

            int row2Y = 362;
            int btn2W = (leftW - gap4) / 2;

            _btnSetDefaultWall = CreateStyledButton("设为系统默认壁纸", SP(leftX, row2Y), SS(btn2W, 38), false);
            _btnSetDefaultWall.Click += OnSetCurrentAsDefaultWallpaperClicked;
            Controls.Add(_btnSetDefaultWall);

            _btnCustomDefaultWall = CreateStyledButton("选择图片设为默认壁纸...", SP(leftX + btn2W + gap4, row2Y), SS(leftW - btn2W - gap4, 38), false);
            _btnCustomDefaultWall.Click += OnChooseCustomDefaultWallpaperClicked;
            Controls.Add(_btnCustomDefaultWall);

            int row3Y = 412;
            Button btnApplyHide = CreateStyledButton("隐藏至托盘", SP(leftX, row3Y), SS(leftW, 40), true);
            btnApplyHide.Click += (s, e) =>
            {
                _manager.Config.Save();
                _manager.SetPreviewActive(false);
                Hide();
            };
            Controls.Add(btnApplyHide);

            // Right Column (x = 480, width = 300)
            int rightX = 480;
            int rightW = 300;
            int hz = (_manager != null) ? _manager.DisplayRefreshHz : 60;
            int cy = 18;

            Controls.Add(new Label { Text = "配色", Location = SP(rightX, cy), AutoSize = true });
            cy += 22;
            _cmbTheme = new ComboBox { Location = SP(rightX, cy), Size = SS(rightW, 28), DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbTheme.Items.AddRange(new object[]
            {
                new ComboItem<ColorTheme> { Label = "光谱", Value = ColorTheme.Spectrum },
                new ComboItem<ColorTheme> { Label = "深色光谱", Value = ColorTheme.SpectrumDark },
                new ComboItem<ColorTheme> { Label = "自动光谱", Value = ColorTheme.DynamicAuto },
                new ComboItem<ColorTheme> { Label = "系统强调色", Value = ColorTheme.Accent },
                new ComboItem<ColorTheme> { Label = "六色彩虹 (自动)", Value = ColorTheme.RainbowDynamic },
                new ComboItem<ColorTheme> { Label = "六色彩虹 (浅色)", Value = ColorTheme.RainbowLight },
                new ComboItem<ColorTheme> { Label = "六色彩虹 (深色)", Value = ColorTheme.RainbowDark },
                new ComboItem<ColorTheme> { Label = "青柠绿", Value = ColorTheme.Lime },
                new ComboItem<ColorTheme> { Label = "复古暖黄", Value = ColorTheme.ClassicBeige },
                new ComboItem<ColorTheme> { Label = "经典蓝", Value = ColorTheme.Blue },
                new ComboItem<ColorTheme> { Label = "薄荷绿", Value = ColorTheme.Green },
                new ComboItem<ColorTheme> { Label = "活力橙", Value = ColorTheme.Orange },
                new ComboItem<ColorTheme> { Label = "珊瑚红", Value = ColorTheme.Red },
                new ComboItem<ColorTheme> { Label = "樱花粉", Value = ColorTheme.Pink },
                new ComboItem<ColorTheme> { Label = "丁香紫", Value = ColorTheme.Purple },
                new ComboItem<ColorTheme> { Label = "浅灰", Value = ColorTheme.Gray },
                new ComboItem<ColorTheme> { Label = "深空灰", Value = ColorTheme.DarkGray },
                new ComboItem<ColorTheme> { Label = "随机", Value = ColorTheme.Random },
            });
            _cmbTheme.SelectedIndexChanged += OnControlChanged;
            Controls.Add(_cmbTheme);

            cy += 36;
            Controls.Add(new Label { Text = "场景", Location = SP(rightX, cy), AutoSize = true });
            cy += 22;
            _cmbScene = new ComboBox { Location = SP(rightX, cy), Size = SS(rightW, 28), DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbScene.Items.AddRange(new object[]
            {
                new ComboItem<string> { Label = "全部轮播", Value = "All" },
                new ComboItem<string> { Label = "Icon Garden", Value = "IconGarden" },
                new ComboItem<string> { Label = "System 6 控制面板", Value = "System6ControlPanel" },
                new ComboItem<string> { Label = "1984 宣言", Value = "MacWrite1984" },
                new ComboItem<string> { Label = "Hello 手写体", Value = "MacPaintHello" },
                new ComboItem<string> { Label = "MacPaint 画板", Value = "MacPaint" },
                new ComboItem<string> { Label = "计算器与拼图", Value = "DeskAccessories" },
                new ComboItem<string> { Label = "System 1 控制面板", Value = "System1ControlPanel" },
                new ComboItem<string> { Label = "Finder 废纸篓", Value = "FinderTrash" },
                new ComboItem<string> { Label = "Finder 窗口", Value = "FinderWindow" },
                new ComboItem<string> { Label = "提示音面板", Value = "AlertSounds" },
                new ComboItem<string> { Label = "Crazy Ones", Value = "MacWriteCrazyOnes" },
                new ComboItem<string> { Label = "MacWrite 菜单", Value = "MacWriteEmpty" },
                new ComboItem<string> { Label = "保存对话框", Value = "QuitDialog" },
                new ComboItem<string> { Label = "开机磁盘", Value = "StartupDesktop" },
                new ComboItem<string> { Label = "欢迎界面", Value = "StartupWelcome" },
            });
            _cmbScene.SelectedIndexChanged += OnControlChanged;
            Controls.Add(_cmbScene);

            cy += 36;
            Controls.Add(new Label { Text = "模式", Location = SP(rightX, cy), AutoSize = true });
            cy += 22;
            _cmbBehavior = new ComboBox { Location = SP(rightX, cy), Size = SS(rightW, 28), DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbBehavior.Items.AddRange(new object[]
            {
                new ComboItem<DesktopBehaviorMode> { Label = "常驻动态", Value = DesktopBehaviorMode.LiveContinuous },
                new ComboItem<DesktopBehaviorMode> { Label = "空闲漫游", Value = DesktopBehaviorMode.MacOSDecelerate },
                new ComboItem<DesktopBehaviorMode> { Label = "静态画面", Value = DesktopBehaviorMode.StaticDynamic },
            });
            _cmbBehavior.SelectedIndexChanged += OnControlChanged;
            Controls.Add(_cmbBehavior);

            cy += 36;
            Controls.Add(new Label { Text = "帧率", Location = SP(rightX, cy), AutoSize = true });
            cy += 22;
            _cmbVSync = new ComboBox { Location = SP(rightX, cy), Size = SS(rightW, 28), DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbVSync.Items.AddRange(new object[]
            {
                new ComboItem<VSyncMode> { Label = string.Format("垂直同步 ({0}Hz)", hz), Value = VSyncMode.NativeVSync },
                new ComboItem<VSyncMode> { Label = string.Format("半刷新率 ({0}Hz)", Math.Max(30, hz / 2)), Value = VSyncMode.HalfVSync },
                new ComboItem<VSyncMode> { Label = "60 FPS", Value = VSyncMode.PowerSave60 },
            });
            _cmbVSync.SelectedIndexChanged += OnControlChanged;
            Controls.Add(_cmbVSync);

            cy += 40;
            _lblSpeedVal = new Label
            {
                Text = "速度 1.0x",
                Location = SP(rightX, cy + 3),
                Size = SS(94, 22),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(_lblSpeedVal);
            _sldSpeed = new ModernSlider
            {
                Location = SP(rightX + 96, cy),
                Size = SS(rightW - 96, 26),
                Minimum = 3,
                Maximum = 25,
                Value = 10
            };
            _sldSpeed.ValueChanged += OnControlChanged;
            Controls.Add(_sldSpeed);

            cy += 32;
            _lblZoomVal = new Label
            {
                Text = "缩放 1.00x",
                Location = SP(rightX, cy + 3),
                Size = SS(94, 22),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(_lblZoomVal);
            _sldZoom = new ModernSlider
            {
                Location = SP(rightX + 96, cy),
                Size = SS(rightW - 96, 26),
                Minimum = 65,
                Maximum = 160,
                Value = 100
            };
            _sldZoom.ValueChanged += OnControlChanged;
            Controls.Add(_sldZoom);

            cy += 34;
            _chkPauseFullscreen = new CheckBox { Text = "全屏应用时暂停", Location = SP(rightX + 2, cy), AutoSize = true };
            _chkPauseFullscreen.CheckedChanged += OnControlChanged;
            Controls.Add(_chkPauseFullscreen);

            cy += 26;
            _chkMultiMonitor = new CheckBox { Text = "多屏独立画面", Location = SP(rightX + 2, cy), AutoSize = true };
            _chkMultiMonitor.CheckedChanged += OnControlChanged;
            Controls.Add(_chkMultiMonitor);

            cy += 26;
            _chkLockScreen = new CheckBox { Text = "锁屏同步 (Windhawk)", Location = SP(rightX + 2, cy), AutoSize = true };
            _chkLockScreen.CheckedChanged += OnControlChanged;
            Controls.Add(_chkLockScreen);

            cy += 26;
            _chkAutoStart = new CheckBox { Text = "开机自启", Location = SP(rightX + 2, cy), AutoSize = true };
            _chkAutoStart.CheckedChanged += (s, e) =>
            {
                AppConfig.SetAutoStart(_chkAutoStart.Checked, Application.ExecutablePath);
            };
            Controls.Add(_chkAutoStart);

            int bottomMost = Math.Max(row3Y + 40, cy + 26) + 20;
            ClientSize = SS(rightX + rightW + 20, bottomMost);
        }

        private static Button CreateStyledButton(string text, Point loc, Size sz, bool primary)
        {
            Button b = new Button
            {
                Text = text,
                Location = loc,
                Size = sz,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Color.FromArgb(0, 122, 255) : Color.White,
                ForeColor = primary ? Color.White : Color.FromArgb(35, 35, 45),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = primary ? Color.FromArgb(0, 105, 225) : Color.FromArgb(205, 205, 215);
            return b;
        }

        private static void FlashButtonFeedback(Button btn, string tempText)
        {
            string orig = btn.Tag as string ?? btn.Text;
            btn.Tag = orig;
            btn.Text = tempText;
            WinTimer t = new WinTimer { Interval = 1500 };
            t.Tick += (s, e) =>
            {
                t.Stop();
                t.Dispose();
                if (!btn.IsDisposed) btn.Text = orig;
            };
            t.Start();
        }

        private bool _loading = false;

        private void LoadValuesFromConfig()
        {
            if (_manager == null) return;
            _loading = true;
            AppConfig c = _manager.Config;

            for (int i = 0; i < _cmbTheme.Items.Count; i++)
                if (((ComboItem<ColorTheme>)_cmbTheme.Items[i]).Value == c.Theme)
                    _cmbTheme.SelectedIndex = i;

            for (int i = 0; i < _cmbScene.Items.Count; i++)
                if (string.Equals(((ComboItem<string>)_cmbScene.Items[i]).Value, c.SelectedScene ?? "All", StringComparison.OrdinalIgnoreCase))
                    _cmbScene.SelectedIndex = i;
            if (_cmbScene.SelectedIndex < 0) _cmbScene.SelectedIndex = 0;

            for (int i = 0; i < _cmbBehavior.Items.Count; i++)
                if (((ComboItem<DesktopBehaviorMode>)_cmbBehavior.Items[i]).Value == c.Behavior)
                    _cmbBehavior.SelectedIndex = i;

            for (int i = 0; i < _cmbVSync.Items.Count; i++)
                if (((ComboItem<VSyncMode>)_cmbVSync.Items[i]).Value == c.VSync)
                    _cmbVSync.SelectedIndex = i;

            _sldSpeed.Value = Math.Max(_sldSpeed.Minimum, Math.Min(_sldSpeed.Maximum, (int)Math.Round(c.AnimationSpeed * 10f)));
            _lblSpeedVal.Text = string.Format("速度 {0:0.0}x", _sldSpeed.Value / 10.0);

            _sldZoom.Value = Math.Max(_sldZoom.Minimum, Math.Min(_sldZoom.Maximum, (int)Math.Round(c.ZoomScale * 100f)));
            _lblZoomVal.Text = string.Format("缩放 {0:0.00}x", _sldZoom.Value / 100.0);

            _chkPauseFullscreen.Checked = c.PauseOnFullscreen;
            _chkMultiMonitor.Checked = c.IndependentMultiMonitor;
            _chkLockScreen.Checked = c.EnableLockScreen;
            _chkAutoStart.Checked = AppConfig.IsAutoStartEnabled();
            _loading = false;
        }

        private void OnControlChanged(object sender, EventArgs e)
        {
            if (_loading || _manager == null) return;
            AppConfig c = _manager.Config;
            if (_cmbTheme.SelectedItem != null)
                c.Theme = ((ComboItem<ColorTheme>)_cmbTheme.SelectedItem).Value;
            if (_cmbScene.SelectedItem != null)
                c.SelectedScene = ((ComboItem<string>)_cmbScene.SelectedItem).Value;
            if (_cmbBehavior.SelectedItem != null)
                c.Behavior = ((ComboItem<DesktopBehaviorMode>)_cmbBehavior.SelectedItem).Value;
            if (_cmbVSync.SelectedItem != null)
                c.VSync = ((ComboItem<VSyncMode>)_cmbVSync.SelectedItem).Value;

            c.AnimationSpeed = _sldSpeed.Value / 10f;
            _lblSpeedVal.Text = string.Format("速度 {0:0.0}x", c.AnimationSpeed);

            c.ZoomScale = _sldZoom.Value / 100f;
            _lblZoomVal.Text = string.Format("缩放 {0:0.00}x", c.ZoomScale);

            bool prevLockScreen = c.EnableLockScreen;
            c.PauseOnFullscreen = _chkPauseFullscreen.Checked;
            c.IndependentMultiMonitor = _chkMultiMonitor.Checked;
            c.EnableLockScreen = _chkLockScreen.Checked;

            c.Save();
            if (c.EnableLockScreen != prevLockScreen)
                _manager.UpdateLockScreenBridgeState();
            if (sender == _cmbScene)
                _manager.ApplyConfigChanges();
        }

        private void OnSetCurrentAsDefaultWallpaperClicked(object sender, EventArgs e)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                bool ok = _manager.SetCurrentAsWindowsWallpaper();
                Cursor = Cursors.Default;
                FlashButtonFeedback(_btnSetDefaultWall, ok ? "✔ 已设为默认壁纸" : "设置失败");
            }
            catch (Exception ex)
            {
                Cursor = Cursors.Default;
                MessageBox.Show(this, ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnChooseCustomDefaultWallpaperClicked(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择系统默认壁纸";
                ofd.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    Cursor = Cursors.WaitCursor;
                    bool ok = _manager.ApplyCustomImageAsWindowsWallpaper(ofd.FileName);
                    Cursor = Cursors.Default;
                    FlashButtonFeedback(_btnCustomDefaultWall, ok ? "✔ 已更新默认壁纸" : "设置失败");
                }
                catch (Exception ex)
                {
                    Cursor = Cursors.Default;
                    MessageBox.Show(this, ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnExport6KClicked(object sender, EventArgs e)
        {
            Button btn = sender as Button;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出 6K PNG";
                sfd.Filter = "PNG (*.png)|*.png";
                sfd.FileName = string.Format("Macintosh_{0}_6K.png", _manager.Config.Theme);
                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    Cursor = Cursors.WaitCursor;
                    _manager.ExportPngThreadSafe(6400, 3552, sfd.FileName);
                    Cursor = Cursors.Default;
                    if (btn != null) FlashButtonFeedback(btn, "✔ 已导出");
                }
                catch (Exception ex)
                {
                    Cursor = Cursors.Default;
                    MessageBox.Show(this, ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnExportScreensaverClicked(object sender, EventArgs e)
        {
            Button btn = sender as Button;
            try
            {
                string exePath = Application.ExecutablePath;
                string scrPath = Path.Combine(Path.GetDirectoryName(exePath), "MacintoshWallpaper.scr");
                File.Copy(exePath, scrPath, true);
                if (btn != null) FlashButtonFeedback(btn, "✔ 已生成");
                Process.Start("explorer.exe", "/select,\"" + scrPath + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsurePreviewRunning();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_manager != null)
                _manager.SetPreviewActive(Visible && WindowState != FormWindowState.Minimized);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_manager != null)
                _manager.SetPreviewActive(Visible && WindowState != FormWindowState.Minimized);
        }

        public void EnsurePreviewRunning()
        {
            if (_manager != null && _previewHost.IsHandleCreated)
            {
                _manager.AttachPreviewTarget(_previewHost.Handle, _previewHost.Width, _previewHost.Height);
                _manager.SetPreviewActive(Visible && WindowState != FormWindowState.Minimized);
            }
            LoadValuesFromConfig();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && _manager != null)
            {
                e.Cancel = true;
                _manager.SetPreviewActive(false);
                Hide();
                return;
            }
            if (_manager != null)
                _manager.DetachPreviewTarget();
            base.OnFormClosing(e);
        }
    }
}
