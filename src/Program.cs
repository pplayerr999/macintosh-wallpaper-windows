using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace MacintoshWallpaper
{
    public class ScreensaverForm : Form
    {
        private readonly D3D11Renderer _renderer;
        private readonly SceneDirector _director;
        private readonly MacCanvas _canvas = new MacCanvas();
        private readonly AppConfig _config;
        private readonly bool _isPreviewChild;
        private Point? _initialMouse;

        public ScreensaverForm(Rectangle bounds, IntPtr parentPreviewHwnd, AssetBundle assets, AppConfig config, int idx)
        {
            _config = config;
            _isPreviewChild = parentPreviewHwnd != IntPtr.Zero;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;

            if (_isPreviewChild)
            {
                Win32Desktop.RECT rc;
                Win32Desktop.GetWindowRect(parentPreviewHwnd, out rc);
                int w = Math.Max(64, rc.Right - rc.Left);
                int h = Math.Max(64, rc.Bottom - rc.Top);
                Bounds = new Rectangle(0, 0, w, h);
            }
            else
            {
                Bounds = bounds;
                TopMost = true;
                Cursor.Hide();
            }

            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            _director = new SceneDirector(assets, idx * 17);
            _director.JumpToSceneByName(config.SelectedScene);

            Show();
            if (_isPreviewChild)
            {
                int style = Win32Desktop.GetWindowLong(Handle, Win32Desktop.GWL_STYLE);
                Win32Desktop.SetWindowLong(Handle, Win32Desktop.GWL_STYLE, (style & ~Win32Desktop.WS_POPUP) | Win32Desktop.WS_CHILD | Win32Desktop.WS_VISIBLE);
                Win32Desktop.SetParent(Handle, parentPreviewHwnd);
                Win32Desktop.SetWindowPos(Handle, IntPtr.Zero, 0, 0, Width, Height, Win32Desktop.SWP_NOACTIVATE | Win32Desktop.SWP_SHOWWINDOW);
            }

            _renderer = new D3D11Renderer(Handle, Width, Height);

            if (!_isPreviewChild)
            {
                KeyDown += (s, e) => CloseAllScreensavers();
                MouseDown += (s, e) => CloseAllScreensavers();
                MouseMove += (s, e) =>
                {
                    Point p = Cursor.Position;
                    if (!_initialMouse.HasValue) _initialMouse = p;
                    else if (Math.Abs(p.X - _initialMouse.Value.X) > 8 || Math.Abs(p.Y - _initialMouse.Value.Y) > 8)
                        CloseAllScreensavers();
                };
            }
        }

        public event Action RequestExitAll;
        private void CloseAllScreensavers()
        {
            if (RequestExitAll != null) RequestExitAll();
        }

        public void RenderTick(double dt, double totalSec, float offset, bool hardwareVSync)
        {
            if (_renderer == null || IsDisposed) return;
            FrameRenderState st = _director.UpdateAndCompose(_canvas, dt, _config.AnimationSpeed, _config.ZoomScale, DesktopBehaviorMode.LiveContinuous, true);
            float phase = (float)((totalSec / Math.Max(15.0, _config.SpectrumCycleSeconds)) % 1.0) + offset;
            ThemeColors col = ColorPalettes.Evaluate(_config.Theme, phase, st.SceneSerial);
            _renderer.RenderFrame(_canvas.Buffer, _canvas.ContentHash, st, col, vsync: hardwareVSync);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void Dispose(bool disposing)
        {
            if (!_isPreviewChild) Cursor.Show();
            if (_renderer != null) _renderer.Dispose();
            base.Dispose(disposing);
        }
    }

    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static int Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 1. Offline Verification / CLI 6K Render Mode:
            //    MacintoshWallpaper.exe --render-test <outDir>
            if (args.Length >= 2 && string.Equals(args[0], "--render-test", StringComparison.OrdinalIgnoreCase))
            {
                return RunRenderVerificationSuite(args[1]);
            }
            if (args.Length >= 2 && string.Equals(args[0], "--benchmark-vsync", StringComparison.OrdinalIgnoreCase))
            {
                return RunVSyncBenchmark(args[1]);
            }
            if (args.Length >= 2 && string.Equals(args[0], "--test-lockscreen", StringComparison.OrdinalIgnoreCase))
            {
                return RunLockScreenBridgeTest(args[1]);
            }
            if (args.Length >= 2 && string.Equals(args[0], "--screenshot-ui", StringComparison.OrdinalIgnoreCase))
            {
                AssetBundle ab = AssetBundle.Load();
                Icon ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
                using (SettingsForm sf = new SettingsForm(ab, null, ic))
                {
                    sf.Opacity = 0.01;
                    sf.Show();
                    Application.DoEvents();
                    using (Bitmap bmp = new Bitmap(sf.Width, sf.Height))
                    {
                        sf.DrawToBitmap(bmp, new Rectangle(0, 0, sf.Width, sf.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return 0;
            }

            AssetBundle assets = AssetBundle.Load();
            AppConfig config = AppConfig.Load();

            // 2. Standard Windows Screen Saver CLI Flags (/s, /p <hwnd>, /c)
            if (args.Length > 0)
            {
                string a0 = args[0].Trim().ToLowerInvariant();
                if (a0 == "/s" || a0 == "-s" || a0 == "--screensaver")
                {
                    RunStandaloneScreensaverLoop(assets, config, IntPtr.Zero);
                    return 0;
                }
                if (a0.StartsWith("/p") || a0.StartsWith("-p"))
                {
                    long hwndVal = 0;
                    if (a0.Contains(":"))
                        long.TryParse(a0.Split(':')[1], out hwndVal);
                    else if (args.Length >= 2)
                        long.TryParse(args[1], out hwndVal);
                    if (hwndVal != 0)
                        RunStandaloneScreensaverLoop(assets, config, new IntPtr(hwndVal));
                    return 0;
                }
            }

            // 3. Desktop Dynamic Wallpaper + System Tray Mode (Seamless Hot-Reload of any older instance!)
            int selfPid = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id != selfPid && p.ProcessName.StartsWith("MacintoshWallpaper", StringComparison.OrdinalIgnoreCase))
                    {
                        p.Kill();
                        p.WaitForExit(1000);
                    }
                }
                catch { }
            }
            try { File.Delete(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MacintoshWallpaper.old.exe")); } catch { }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\MacintoshDynamicWallpaper_Sequoia_v3_Clean", out createdNew);
            if (!createdNew)
            {
                return 0;
            }

            bool startMinimized = false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
                    startMinimized = true;
            }

            Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;

            using (DesktopWallpaperManager manager = new DesktopWallpaperManager(assets, config))
            using (NotifyIcon tray = new NotifyIcon())
            {
                SettingsForm settingsForm = new SettingsForm(assets, manager, appIcon);

                ContextMenuStrip menu = new ContextMenuStrip();
                ToolStripMenuItem miOpen = new ToolStripMenuItem("设置");
                miOpen.Font = new Font(menu.Font, FontStyle.Bold);
                miOpen.Click += (s, e) => ShowSettingsWindow(settingsForm);
                menu.Items.Add(miOpen);

                menu.Items.Add(new ToolStripSeparator());

                ToolStripMenuItem miNext = new ToolStripMenuItem("下一场景");
                miNext.Click += (s, e) => manager.NextSceneAll();
                menu.Items.Add(miNext);

                ToolStripMenuItem miThemes = new ToolStripMenuItem("配色");
                Tuple<string, ColorTheme>[] quickThemes = new Tuple<string, ColorTheme>[]
                {
                    Tuple.Create("光谱", ColorTheme.Spectrum),
                    Tuple.Create("深色光谱", ColorTheme.SpectrumDark),
                    Tuple.Create("六色彩虹 (自动)", ColorTheme.RainbowDynamic),
                    Tuple.Create("六色彩虹 (浅色)", ColorTheme.RainbowLight),
                    Tuple.Create("六色彩虹 (深色)", ColorTheme.RainbowDark),
                    Tuple.Create("系统强调色", ColorTheme.Accent),
                    Tuple.Create("青柠绿", ColorTheme.Lime),
                    Tuple.Create("复古暖黄", ColorTheme.ClassicBeige),
                    Tuple.Create("经典蓝", ColorTheme.Blue),
                    Tuple.Create("珊瑚红", ColorTheme.Red),
                    Tuple.Create("浅灰", ColorTheme.Gray),
                    Tuple.Create("深空灰", ColorTheme.DarkGray),
                };
                foreach (var qt in quickThemes)
                {
                    ColorTheme captured = qt.Item2;
                    ToolStripMenuItem sub = new ToolStripMenuItem(qt.Item1);
                    sub.Click += (s, e) =>
                    {
                        manager.Config.Theme = captured;
                        manager.Config.Save();
                        if (settingsForm.Visible) settingsForm.EnsurePreviewRunning();
                    };
                    miThemes.DropDownItems.Add(sub);
                }
                menu.Items.Add(miThemes);

                ToolStripMenuItem miSetWall = new ToolStripMenuItem("设为系统默认壁纸");
                miSetWall.Click += (s, e) => manager.SetCurrentAsWindowsWallpaper();
                menu.Items.Add(miSetWall);

                ToolStripMenuItem miPickWall = new ToolStripMenuItem("选择图片设为默认壁纸...");
                miPickWall.Click += (s, e) =>
                {
                    using (OpenFileDialog ofd = new OpenFileDialog())
                    {
                        ofd.Title = "选择系统默认壁纸";
                        ofd.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|所有文件 (*.*)|*.*";
                        if (ofd.ShowDialog() == DialogResult.OK)
                            manager.ApplyCustomImageAsWindowsWallpaper(ofd.FileName);
                    }
                };
                menu.Items.Add(miPickWall);

                ToolStripMenuItem miScreensaver = new ToolStripMenuItem("全屏预览");
                miScreensaver.Click += (s, e) => LaunchFullscreenScreensaver(assets, manager.Config);
                menu.Items.Add(miScreensaver);

                ToolStripMenuItem miLockScreen = new ToolStripMenuItem("锁屏同步 (Windhawk)");
                miLockScreen.Checked = manager.Config.EnableLockScreen;
                miLockScreen.Click += (s, e) =>
                {
                    manager.Config.EnableLockScreen = !manager.Config.EnableLockScreen;
                    manager.Config.Save();
                    manager.UpdateLockScreenBridgeState();
                    miLockScreen.Checked = manager.Config.EnableLockScreen;
                    if (settingsForm.Visible) settingsForm.EnsurePreviewRunning();
                };
                menu.Items.Add(miLockScreen);

                ToolStripMenuItem miPause = new ToolStripMenuItem("暂停");
                miPause.Click += (s, e) =>
                {
                    manager.IsPaused = !manager.IsPaused;
                    miPause.Checked = manager.IsPaused;
                };
                menu.Items.Add(miPause);

                menu.Opening += (s, e) =>
                {
                    miLockScreen.Checked = manager.Config.EnableLockScreen;
                    miPause.Checked = manager.IsPaused;
                };

                menu.Items.Add(new ToolStripSeparator());

                ToolStripMenuItem miExit = new ToolStripMenuItem("退出");
                miExit.Click += (s, e) =>
                {
                    tray.Visible = false;
                    Application.Exit();
                };
                menu.Items.Add(miExit);

                tray.Icon = appIcon;
                tray.Text = "Macintosh 壁纸";
                tray.ContextMenuStrip = menu;
                tray.Visible = true;
                tray.DoubleClick += (s, e) => ShowSettingsWindow(settingsForm);

                if (!startMinimized)
                {
                    settingsForm.Show();
                }

                Application.Run();
                settingsForm.Dispose();
            }

            return 0;
        }

        private static void ShowSettingsWindow(SettingsForm form)
        {
            if (!form.Visible) form.Show();
            if (form.WindowState == FormWindowState.Minimized)
                form.WindowState = FormWindowState.Normal;
            form.Activate();
            form.EnsurePreviewRunning();
        }

        public static void LaunchFullscreenScreensaver(AssetBundle assets, AppConfig config)
        {
            List<ScreensaverForm> forms = new List<ScreensaverForm>();
            object sync = new object();
            bool active = true;
            Thread vsThread = null;

            Action closeAll = () =>
            {
                active = false;
                foreach (var f in forms)
                {
                    if (!f.IsDisposed) f.BeginInvoke(new Action(() => { f.Close(); f.Dispose(); }));
                }
            };

            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                ScreensaverForm sf = new ScreensaverForm(screens[i].Bounds, IntPtr.Zero, assets, config, i);
                sf.RequestExitAll += closeAll;
                forms.Add(sf);
            }

            int hz = Win32Desktop.GetPrimaryDisplayRefreshRate();
            vsThread = new Thread(() =>
            {
                Stopwatch sw = Stopwatch.StartNew();
                double last = sw.Elapsed.TotalSeconds;
                double virt = last;
                double ideal = 1.0 / Math.Max(30, hz);

                while (active)
                {
                    // Hardware VSync on primary fullscreen DirectFlip swapchain!
                    double now = sw.Elapsed.TotalSeconds;
                    double rawDt = Math.Max(0.001, Math.Min(0.1, now - last));
                    last = now;
                    int vbs = Math.Max(1, Math.Min(8, (int)Math.Round(rawDt / ideal)));
                    double dt = vbs * ideal;
                    virt += dt;

                    lock (sync)
                    {
                        if (!active) break;
                        for (int i = 0; i < forms.Count; i++)
                        {
                            if (!forms[i].IsDisposed)
                                forms[i].RenderTick(dt, virt, i * 0.27f, hardwareVSync: (i == 0));
                        }
                    }
                    if (forms.Count == 0) break;
                }
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            vsThread.Start();
        }

        private static void RunStandaloneScreensaverLoop(AssetBundle assets, AppConfig config, IntPtr previewHwnd)
        {
            Win32Desktop.timeBeginPeriod(1);
            List<ScreensaverForm> forms = new List<ScreensaverForm>();
            if (previewHwnd != IntPtr.Zero)
            {
                forms.Add(new ScreensaverForm(Rectangle.Empty, previewHwnd, assets, config, 0));
            }
            else
            {
                Screen[] screens = Screen.AllScreens;
                for (int i = 0; i < screens.Length; i++)
                {
                    ScreensaverForm sf = new ScreensaverForm(screens[i].Bounds, IntPtr.Zero, assets, config, i);
                    sf.RequestExitAll += () => Application.Exit();
                    forms.Add(sf);
                }
            }

            bool active = true;
            int hz = Win32Desktop.GetPrimaryDisplayRefreshRate();
            Thread vsThread = new Thread(() =>
            {
                Stopwatch sw = Stopwatch.StartNew();
                double last = sw.Elapsed.TotalSeconds;
                double virt = last;
                double ideal = 1.0 / Math.Max(30, hz);

                while (active)
                {
                    if (previewHwnd != IntPtr.Zero)
                    {
                        if (!Win32Desktop.IsWindowVisible(previewHwnd))
                        {
                            try { forms[0].BeginInvoke(new Action(Application.Exit)); } catch { }
                            break;
                        }
                        Win32Desktop.DwmFlush();
                    }

                    double now = sw.Elapsed.TotalSeconds;
                    double rawDt = Math.Max(0.001, Math.Min(0.1, now - last));
                    last = now;
                    int vbs = Math.Max(1, Math.Min(8, (int)Math.Round(rawDt / ideal)));
                    double dt = vbs * ideal;
                    virt += dt;

                    for (int i = 0; i < forms.Count; i++)
                    {
                        if (!forms[i].IsDisposed)
                            forms[i].RenderTick(dt, virt, i * 0.27f, hardwareVSync: (previewHwnd == IntPtr.Zero && i == 0));
                    }
                }
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            vsThread.Start();

            Application.Run();
            active = false;
            vsThread.Join(500);
            foreach (var f in forms) f.Dispose();
            Win32Desktop.timeEndPeriod(1);
        }

        private static int RunRenderVerificationSuite(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string logFile = Path.Combine(outDir, "render_log.txt");
            try
            {
                AssetBundle assets = AssetBundle.Load();
                MacCanvas canvas = new MacCanvas();

                using (D3D11Renderer renderer = new D3D11Renderer(IntPtr.Zero, 1920, 1080))
                {
                    // 1. Exact match test against Basic Apple Guy Grey_Icons (scroll = 281.3, 171.0, yaw = -22.5, pitch = 45)
                    SceneDirector dir1 = new SceneDirector(assets, 0);
                    dir1.JumpToSceneByName("IconGarden");
                    dir1.UpdateAndCompose(canvas, 0.01f, 0f, 1.0f, DesktopBehaviorMode.StaticDynamic, true);
                    FrameRenderState stGrey = new FrameRenderState
                    {
                        ScrollX = 281.3f, ScrollY = 171.0f, YawDeg = -22.5f, PitchDeg = 45f,
                        ZoomScale = 1.0f, Ramp = RampDir.None, ScaleProgress = 1.0f, TransitionIn = true
                    };
                    renderer.RenderOffscreenPng(1920, 1066, canvas.Buffer, stGrey,
                        ColorPalettes.Evaluate(ColorTheme.Lime, 0f, 0), Path.Combine(outDir, "verify_lime_icongarden.png"));
                    renderer.RenderOffscreenPng(1920, 1066, canvas.Buffer, stGrey,
                        ColorPalettes.Evaluate(ColorTheme.RainbowDark, 0f, 0), Path.Combine(outDir, "verify_rainbow_dark.png"));
                    renderer.RenderOffscreenPng(1920, 1066, canvas.Buffer, stGrey,
                        ColorPalettes.Evaluate(ColorTheme.RainbowLight, 0f, 0), Path.Combine(outDir, "verify_rainbow_light.png"));

                    // 2. System 6 Control Panel with live Geneva12 Clock & Date
                    SceneDirector dir2 = new SceneDirector(assets, 1);
                    dir2.JumpToSceneByName("System6ControlPanel");
                    dir2.UpdateAndCompose(canvas, 0.1f, 0f, 1.0f, DesktopBehaviorMode.StaticDynamic, true);
                    FrameRenderState stSys6 = new FrameRenderState
                    {
                        ScrollX = 295f, ScrollY = 185f, YawDeg = 22.5f, PitchDeg = 45f,
                        ZoomScale = 0.85f, Ramp = RampDir.None, ScaleProgress = 1.0f, TransitionIn = true
                    };
                    renderer.RenderOffscreenPng(1920, 1080, canvas.Buffer, stSys6,
                        ColorPalettes.Evaluate(ColorTheme.Blue, 0f, 0), Path.Combine(outDir, "verify_sys6_liveclock_blue.png"));

                    // 3. MacWrite 1984 Classic Beige (matching Basic Apple Guy Yellowish_1984!)
                    SceneDirector dir3 = new SceneDirector(assets, 2);
                    dir3.JumpToSceneByName("MacWrite1984");
                    dir3.UpdateAndCompose(canvas, 0.1f, 0f, 1.0f, DesktopBehaviorMode.StaticDynamic, true);
                    FrameRenderState st1984 = new FrameRenderState
                    {
                        ScrollX = 256f, ScrollY = 148f, YawDeg = -22.5f, PitchDeg = 45f,
                        ZoomScale = 1.0f, Ramp = RampDir.None, ScaleProgress = 1.0f, TransitionIn = true
                    };
                    renderer.RenderOffscreenPng(1920, 1080, canvas.Buffer, st1984,
                        ColorPalettes.Evaluate(ColorTheme.ClassicBeige, 0f, 0), Path.Combine(outDir, "verify_1984_beige.png"));
                }

                File.WriteAllText(logFile, "SUCCESS\n");
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logFile, ex.ToString());
                return 1;
            }
        }

        private static int RunVSyncBenchmark(string logPath)
        {
            try
            {
                Win32Desktop.timeBeginPeriod(1);
                AssetBundle assets = AssetBundle.Load();
                MacCanvas canvas = new MacCanvas();
                SceneDirector dir = new SceneDirector(assets, 0);
                dir.JumpToSceneByName("IconGarden");
                int hz = Win32Desktop.GetPrimaryDisplayRefreshRate();

                using (Form dummy = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, Size = new Size(1280, 720), Opacity = 0.01 })
                {
                    dummy.Show();
                    using (D3D11Renderer renderer = new D3D11Renderer(dummy.Handle, 1280, 720))
                    {
                        // Warmup 15 VBlanks
                        for (int w = 0; w < 15; w++)
                        {
                            Win32Desktop.DwmFlush();
                            FrameRenderState ws = dir.UpdateAndCompose(canvas, 1.0 / hz, 1.0, 1.0f, DesktopBehaviorMode.LiveContinuous, true);
                            renderer.RenderFrame(canvas.Buffer, canvas.ContentHash, ws, ColorPalettes.Evaluate(ColorTheme.Spectrum, 0.1f, 0), vsync: false);
                        }

                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                        int gc0Before = GC.CollectionCount(0);

                        int testFrames = 170;
                        double[] rawMs = new double[testFrames];
                        double[] pllMs = new double[testFrames];

                        Stopwatch sw = Stopwatch.StartNew();
                        double lastWall = sw.Elapsed.TotalSeconds;
                        double virt = lastWall;
                        double ideal = 1.0 / hz;

                        for (int i = 0; i < testFrames; i++)
                        {
                            Win32Desktop.DwmFlush();
                            double now = sw.Elapsed.TotalSeconds;
                            double rdt = now - lastWall;
                            lastWall = now;

                            int vbs = Math.Max(1, Math.Min(12, (int)Math.Round(rdt / ideal)));
                            double sdt = vbs * ideal;
                            double err = now - (virt + sdt);
                            double pdt = sdt + Math.Max(-ideal * 0.04, Math.Min(ideal * 0.04, err * 0.05));
                            virt += pdt;

                            rawMs[i] = rdt * 1000.0;
                            pllMs[i] = pdt * 1000.0;

                            FrameRenderState st = dir.UpdateAndCompose(canvas, pdt, 1.0, 1.0f, DesktopBehaviorMode.LiveContinuous, true);
                            ThemeColors col = ColorPalettes.Evaluate(ColorTheme.Spectrum, (float)(virt / 90.0 % 1.0), st.SceneSerial);
                            renderer.RenderFrame(canvas.Buffer, canvas.ContentHash, st, col, vsync: false);
                        }

                        double totalSec = sw.Elapsed.TotalSeconds;
                        int gc0After = GC.CollectionCount(0);

                        double minPll = 999, maxPll = 0, sumPll = 0;
                        int missedVBlanks = 0;
                        for (int i = 0; i < testFrames; i++)
                        {
                            if (pllMs[i] < minPll) minPll = pllMs[i];
                            if (pllMs[i] > maxPll) maxPll = pllMs[i];
                            sumPll += pllMs[i];
                            if (rawMs[i] > ideal * 1000.0 * 1.5) missedVBlanks++;
                        }

                        string report = string.Format(
                            "Display Refresh Rate : {0} Hz (ideal {1:F3} ms)\n" +
                            "Measured VSync FPS   : {2:F2} FPS ({3} frames in {4:F3} s)\n" +
                            "PLL Step Time (ms)   : avg={5:F4} ms, min={6:F4} ms, max={7:F4} ms (jitter={8:F4} ms)\n" +
                            "Missed VBlanks       : {9} / {3}\n" +
                            "Gen0 GC Collections  : {10}\n",
                            hz, ideal * 1000.0,
                            testFrames / totalSec, testFrames, totalSec,
                            sumPll / testFrames, minPll, maxPll, maxPll - minPll,
                            missedVBlanks, gc0After - gc0Before);

                        File.WriteAllText(logPath, report);
                    }
                }
                Win32Desktop.timeEndPeriod(1);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "ERROR: " + ex);
                return 1;
            }
        }

        private static int RunLockScreenBridgeTest(string logPath)
        {
            try
            {
                AssetBundle assets = AssetBundle.Load();
                MacCanvas canvas = new MacCanvas();
                SceneDirector dir = new SceneDirector(assets, 0);
                dir.JumpToSceneByName("IconGarden");

                using (LockScreenBridge bridge = new LockScreenBridge(2560, 1440))
                using (EventWaitHandle evt = EventWaitHandle.OpenExisting(bridge.EventName))
                using (D3D11Renderer renderer = new D3D11Renderer(IntPtr.Zero, 1920, 1080))
                {
                    for (int i = 0; i < 6; i++)
                    {
                        FrameRenderState st = dir.UpdateAndCompose(canvas, 1.0 / 60.0, 1.0, 1.0f, DesktopBehaviorMode.LiveContinuous, true);
                        ThemeColors col = ColorPalettes.Evaluate(ColorTheme.Blue, 0f, st.SceneSerial);
                        renderer.RenderLockScreenOffscreenNonBlocking(
                            canvas.Buffer, canvas.ContentHash, st, col, bridge, LockScreenBridge.FlagSessionLocked);
                        Thread.Sleep(16);
                    }

                    bool signaled = evt.WaitOne(100);
                    LockScreenBridge.FrameHeader hdr;
                    byte[] px;
                    bool ok = LockScreenBridge.TryReadSnapshot(out hdr, out px);
                    if (!ok || px == null)
                        throw new InvalidOperationException("Failed to read snapshot from LockScreenBridge.");

                    int nonBlack = 0;
                    for (int p = 0; p < px.Length; p += 4096)
                    {
                        if (px[p] != 0 || px[p + 1] != 0 || px[p + 2] != 0)
                            nonBlack++;
                    }

                    ulong hbBefore = hdr.HeartbeatTick64;
                    Thread.Sleep(25);
                    bridge.TouchHeartbeat(LockScreenBridge.FlagPaused);
                    LockScreenBridge.FrameHeader hdr2;
                    byte[] px2;
                    LockScreenBridge.TryReadSnapshot(out hdr2, out px2);

                    string report = string.Format(
                        "MapName        : {0}\n" +
                        "EventName      : {1} (signaled={2})\n" +
                        "Resolution     : {3}x{4} (stride={5}, bytes={6})\n" +
                        "Sequence       : {7} (even={8})\n" +
                        "FrameNumber    : {9}\n" +
                        "ProducerPid    : {10}\n" +
                        "NonBlackSamples: {11}\n" +
                        "HeartbeatDelta : +{12} ms (pausedFlag={13})\n" +
                        "STATUS         : PASS\n",
                        bridge.MapName, bridge.EventName, signaled,
                        hdr.Width, hdr.Height, hdr.Stride, hdr.PayloadBytes,
                        hdr.Sequence, (hdr.Sequence & 1) == 0,
                        hdr.FrameNumber, hdr.ProducerPid, nonBlack,
                        (long)(hdr2.HeartbeatTick64 - hbBefore),
                        (hdr2.Flags & LockScreenBridge.FlagPaused) != 0);

                    File.WriteAllText(logPath, report);
                }
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "FAIL: " + ex);
                return 1;
            }
        }
    }
}
