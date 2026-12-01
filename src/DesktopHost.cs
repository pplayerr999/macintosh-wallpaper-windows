using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MacintoshWallpaper
{
    public static class Win32Desktop
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODEW
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

        [DllImport("dwmapi.dll")]
        public static extern int DwmFlush();

        [DllImport("winmm.dll")]
        public static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll")]
        public static extern uint timeEndPeriod(uint uPeriod);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;

        public const int WS_CHILD = 0x40000000;
        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_VISIBLE = 0x10000000;

        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;

        public const uint LWA_ALPHA = 0x00000002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_FRAMECHANGED = 0x0020;

        public const uint SPI_SETDESKWALLPAPER = 0x0014;
        public const uint SPIF_UPDATEINIFILE = 0x0001;
        public const uint SPIF_SENDCHANGE = 0x0002;

        public static bool SetWindowsDefaultWallpaper(string imagePath)
        {
            if (string.IsNullOrEmpty(imagePath) || !System.IO.File.Exists(imagePath))
                return false;
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (key != null)
                    {
                        key.SetValue("WallpaperStyle", "10"); // Fill
                        key.SetValue("TileWallpaper", "0");
                    }
                }
            }
            catch { }
            return SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, System.IO.Path.GetFullPath(imagePath), SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        public static int GetPrimaryDisplayRefreshRate()
        {
            try
            {
                DEVMODEW dm = new DEVMODEW();
                dm.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW));
                if (EnumDisplaySettingsW(null, -1, ref dm) && dm.dmDisplayFrequency >= 30 && dm.dmDisplayFrequency <= 500)
                {
                    return (int)dm.dmDisplayFrequency;
                }
            }
            catch { }
            return 60;
        }

        public static bool AttachToDesktopWallpaperLayer(IntPtr hwnd, Rectangle screenBounds)
        {
            IntPtr hProgman = FindWindow("Progman", null);
            if (hProgman == IntPtr.Zero) return false;

            IntPtr result;
            SendMessageTimeout(hProgman, 0x052C, new IntPtr(0xD), new IntPtr(0x1), 0, 500, out result);
            SendMessageTimeout(hProgman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 500, out result);

            int progmanEx = GetWindowLong(hProgman, GWL_EXSTYLE);
            bool isWin11_24H2 = (progmanEx & WS_EX_NOREDIRECTIONBITMAP) != 0;

            IntPtr hShellViewInProgman = FindWindowEx(hProgman, IntPtr.Zero, "SHELLDLL_DefView", null);

            if (isWin11_24H2 || hShellViewInProgman != IntPtr.Zero)
            {
                IntPtr hShellView = hShellViewInProgman;
                if (hShellView == IntPtr.Zero)
                {
                    IntPtr cur = IntPtr.Zero;
                    while ((cur = FindWindowEx(IntPtr.Zero, cur, "WorkerW", null)) != IntPtr.Zero)
                    {
                        hShellView = FindWindowEx(cur, IntPtr.Zero, "SHELLDLL_DefView", null);
                        if (hShellView != IntPtr.Zero) break;
                    }
                }

                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                exStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
                SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);

                int style = GetWindowLong(hwnd, GWL_STYLE);
                style = (style & ~WS_POPUP) | WS_CHILD | WS_VISIBLE;
                SetWindowLong(hwnd, GWL_STYLE, style);

                SetParent(hwnd, hProgman);

                POINT pt = new POINT { X = screenBounds.Left, Y = screenBounds.Top };
                ScreenToClient(hProgman, ref pt);

                IntPtr insertAfter = hShellView != IntPtr.Zero ? hShellView : IntPtr.Zero;
                SetWindowPos(hwnd, insertAfter, pt.X, pt.Y, screenBounds.Width, screenBounds.Height,
                    SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_FRAMECHANGED);
                return true;
            }
            else
            {
                IntPtr hWallpaperWorkerW = IntPtr.Zero;
                IntPtr cur = IntPtr.Zero;
                while ((cur = FindWindowEx(IntPtr.Zero, cur, "WorkerW", null)) != IntPtr.Zero)
                {
                    IntPtr shellView = FindWindowEx(cur, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (shellView != IntPtr.Zero)
                    {
                        hWallpaperWorkerW = FindWindowEx(IntPtr.Zero, cur, "WorkerW", null);
                        break;
                    }
                }

                IntPtr targetParent = hWallpaperWorkerW != IntPtr.Zero ? hWallpaperWorkerW : hProgman;

                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);

                int style = GetWindowLong(hwnd, GWL_STYLE);
                style = (style & ~WS_POPUP) | WS_CHILD | WS_VISIBLE;
                SetWindowLong(hwnd, GWL_STYLE, style);

                SetParent(hwnd, targetParent);

                POINT pt = new POINT { X = screenBounds.Left, Y = screenBounds.Top };
                ScreenToClient(targetParent, ref pt);

                SetWindowPos(hwnd, IntPtr.Zero, pt.X, pt.Y, screenBounds.Width, screenBounds.Height,
                    SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_FRAMECHANGED);
                return true;
            }
        }

        public static void RefreshSystemWallpaper()
        {
            try
            {
                SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, null, SPIF_SENDCHANGE);
            }
            catch { }
        }

        public static double GetUserIdleSeconds()
        {
            LASTINPUTINFO lii = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref lii)) return 0.0;
            uint elapsedMs = unchecked((uint)Environment.TickCount - lii.dwTime);
            return elapsedMs / 1000.0;
        }

        private static readonly StringBuilder _clsScratch = new StringBuilder(64);

        public static bool IsMonitorCoveredByMaximizedWindow(Rectangle monitorBounds)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || !IsWindowVisible(fg) || IsIconic(fg))
                return false;

            int cloaked = 0;
            if (DwmGetWindowAttribute(fg, 14 /* DWMWA_CLOAKED */, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                return false;

            string cn;
            lock (_clsScratch)
            {
                _clsScratch.Clear();
                GetClassName(fg, _clsScratch, _clsScratch.Capacity);
                cn = _clsScratch.ToString();
            }
            if (cn == "Progman" || cn == "WorkerW" || cn == "Shell_TrayWnd" || cn == "Shell_SecondaryTrayWnd")
                return false;

            RECT r;
            if (!GetWindowRect(fg, out r)) return false;

            Rectangle winRect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            Screen scr = Screen.FromRectangle(monitorBounds);
            Rectangle work = scr.WorkingArea;
            Rectangle inter = Rectangle.Intersect(winRect, work);
            long coveredArea = (long)Math.Max(0, inter.Width) * Math.Max(0, inter.Height);
            long workArea = (long)Math.Max(1, work.Width) * Math.Max(1, work.Height);
            return coveredArea >= (workArea * 95) / 100;
        }
    }

    public class WallpaperSurfaceForm : Form
    {
        private readonly uint _msgTaskbarCreated;
        private readonly bool _isDesktopChild;
        public Rectangle TargetMonitorBounds;

        public D3D11Renderer Renderer;
        public SceneDirector Director;
        public MacCanvas Canvas;
        public float SpectrumOffset;
        public volatile bool IsOccluded;

        public WallpaperSurfaceForm(Rectangle bounds, bool isDesktopChild, AssetBundle assets, int monitorIndex)
        {
            TargetMonitorBounds = bounds;
            _isDesktopChild = isDesktopChild;
            _msgTaskbarCreated = Win32Desktop.RegisterWindowMessage("TaskbarCreated");

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.Black;
            Text = "Macintosh Dynamic Wallpaper Surface " + monitorIndex;

            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);

            Canvas = new MacCanvas();
            Director = new SceneDirector(assets, monitorIndex);
            SpectrumOffset = monitorIndex * 0.27f;
        }

        public void InitializeGpuAndAttach()
        {
            Show();
            if (_isDesktopChild)
            {
                Win32Desktop.AttachToDesktopWallpaperLayer(Handle, TargetMonitorBounds);
            }
            Renderer = new D3D11Renderer(Handle, Width, Height);
        }

        public void ReattachToDesktop()
        {
            if (_isDesktopChild && IsHandleCreated)
            {
                Win32Desktop.AttachToDesktopWallpaperLayer(Handle, TargetMonitorBounds);
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void WndProc(ref Message m)
        {
            if (_isDesktopChild && _msgTaskbarCreated != 0 && m.Msg == _msgTaskbarCreated)
            {
                BeginInvoke(new Action(ReattachToDesktop));
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (Renderer != null)
            {
                Renderer.Dispose();
                Renderer = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Unified Dedicated High-Refresh VSync Engine:
    /// Synchronizes directly to Windows DWM VBlank (DwmFlush) on a dedicated high-priority thread
    /// with Phase-Locked-Loop (PLL) VBlank time-snapping — delivering tear-free, zero-judder 170Hz/144Hz/120Hz/60Hz motion.
    /// </summary>
    public class DesktopWallpaperManager : IDisposable
    {
        private readonly AssetBundle _assets;
        public AppConfig Config;

        private readonly object _renderLock = new object();
        private readonly List<WallpaperSurfaceForm> _surfaces = new List<WallpaperSurfaceForm>();

        // Optional live Settings Preview surface rendered in exact VBlank lockstep!
        private D3D11Renderer _previewRenderer;
        private SceneDirector _previewDirector;
        private MacCanvas _previewCanvas;
        private volatile bool _previewActive;

        // Opt-in Windhawk Lock-Screen Shared Memory Bridge (0 overhead when disabled)
        private LockScreenBridge _lockBridge;
        private volatile bool _sessionLocked;
        private bool _warmFramePublished;

        private Thread _vsyncThread;
        private volatile bool _running;
        public volatile bool IsPaused = false;
        public volatile int MeasuredFps = 0;
        public int DisplayRefreshHz { get; private set; }

        public DesktopWallpaperManager(AssetBundle assets, AppConfig config)
        {
            _assets = assets;
            Config = config;
            DisplayRefreshHz = Win32Desktop.GetPrimaryDisplayRefreshRate();

            Win32Desktop.timeBeginPeriod(1);
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;

            RebuildSurfaces();

            _running = true;
            _vsyncThread = new Thread(VSyncRenderLoop)
            {
                Name = "MacintoshVSyncRenderThread",
                IsBackground = true,
                Priority = ThreadPriority.Highest
            };
            _vsyncThread.Start();
        }

        public void AttachPreviewTarget(IntPtr previewHwnd, int width, int height)
        {
            lock (_renderLock)
            {
                if (_previewRenderer == null && previewHwnd != IntPtr.Zero)
                {
                    _previewCanvas = new MacCanvas();
                    _previewDirector = new SceneDirector(_assets, 99);
                    _previewDirector.JumpToSceneByName(Config.SelectedScene);
                    _previewRenderer = new D3D11Renderer(previewHwnd, width, height);
                }
                _previewActive = (_previewRenderer != null);
            }
        }

        public void SetPreviewActive(bool active)
        {
            _previewActive = active && (_previewRenderer != null);
        }

        public void DetachPreviewTarget()
        {
            lock (_renderLock)
            {
                _previewActive = false;
                if (_previewRenderer != null)
                {
                    _previewRenderer.Dispose();
                    _previewRenderer = null;
                }
            }
        }

        private bool _toggleWallSlot = false;

        public void ExportPngThreadSafe(int width, int height, string outputPath)
        {
            lock (_renderLock)
            {
                D3D11Renderer r = _previewRenderer ?? (_surfaces.Count > 0 ? _surfaces[0].Renderer : null);
                SceneDirector d = _previewDirector ?? (_surfaces.Count > 0 ? _surfaces[0].Director : null);
                MacCanvas c = _previewCanvas ?? (_surfaces.Count > 0 ? _surfaces[0].Canvas : null);
                if (r == null || d == null || c == null) return;

                FrameRenderState st = d.UpdateAndCompose(c, 0.0, 0.0, Config.ZoomScale, DesktopBehaviorMode.StaticDynamic, true);
                ThemeColors col = ColorPalettes.Evaluate(Config.Theme, 0.25f, st.SceneSerial);
                r.RenderOffscreenPng(width, height, c.Buffer, st, col, outputPath);
            }
        }

        public bool SetCurrentAsWindowsWallpaper()
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacintoshWallpaper");
            System.IO.Directory.CreateDirectory(dir);
            _toggleWallSlot = !_toggleWallSlot;
            string path = System.IO.Path.Combine(dir, _toggleWallSlot ? "win_default_a.png" : "win_default_b.png");

            Rectangle primary = Screen.PrimaryScreen.Bounds;
            int w = Math.Max(2560, primary.Width);
            int h = Math.Max(1440, (int)Math.Round((double)w * primary.Height / Math.Max(1, primary.Width)));

            ExportPngThreadSafe(w, h, path);
            return ApplyCustomImageAsWindowsWallpaper(path);
        }

        public bool ApplyCustomImageAsWindowsWallpaper(string imagePath)
        {
            bool ok = Win32Desktop.SetWindowsDefaultWallpaper(imagePath);
            ReanchorSurfacesAfterWallpaperChange();
            return ok;
        }

        private void ReanchorSurfacesAfterWallpaperChange()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int[] delays = new int[] { 120, 500 };
                foreach (int ms in delays)
                {
                    Thread.Sleep(ms);
                    lock (_renderLock)
                    {
                        foreach (WallpaperSurfaceForm s in _surfaces)
                        {
                            if (!s.IsDisposed && s.IsHandleCreated)
                            {
                                try { s.BeginInvoke(new Action(s.ReattachToDesktop)); } catch { }
                            }
                        }
                    }
                }
            });
        }

        private void SyncLockScreenBridgeLocked()
        {
            if (Config.EnableLockScreen)
            {
                Rectangle primary = Screen.PrimaryScreen != null
                    ? Screen.PrimaryScreen.Bounds
                    : (_surfaces.Count > 0 ? _surfaces[0].TargetMonitorBounds : new Rectangle(0, 0, 1920, 1080));
                int bw, bh;
                LockScreenBridge.ComputeBridgeDimensions(primary.Width, primary.Height, out bw, out bh);

                if (_lockBridge == null || _lockBridge.Width != bw || _lockBridge.Height != bh)
                {
                    if (_lockBridge != null) _lockBridge.Dispose();
                    try
                    {
                        _lockBridge = new LockScreenBridge(primary.Width, primary.Height);
                        _warmFramePublished = false;
                    }
                    catch
                    {
                        _lockBridge = null;
                    }
                }
            }
            else if (_lockBridge != null)
            {
                _lockBridge.Dispose();
                _lockBridge = null;
                _warmFramePublished = false;
                for (int i = 0; i < _surfaces.Count; i++)
                {
                    if (_surfaces[i].Renderer != null)
                        _surfaces[i].Renderer.ReleaseLockScreenResources();
                }
            }
        }

        public void UpdateLockScreenBridgeState()
        {
            lock (_renderLock)
            {
                SyncLockScreenBridgeLocked();
            }
        }

        public void ApplyConfigChanges()
        {
            lock (_renderLock)
            {
                DisplayRefreshHz = Win32Desktop.GetPrimaryDisplayRefreshRate();
                SyncLockScreenBridgeLocked();
                foreach (WallpaperSurfaceForm s in _surfaces)
                    s.Director.JumpToSceneByName(Config.SelectedScene);
                if (_previewDirector != null)
                    _previewDirector.JumpToSceneByName(Config.SelectedScene);
            }
        }

        public void NextSceneAll()
        {
            lock (_renderLock)
            {
                foreach (WallpaperSurfaceForm s in _surfaces)
                    s.Director.SkipToNextScene();
                if (_previewDirector != null)
                    _previewDirector.SkipToNextScene();
            }
        }

        public void RebuildSurfaces()
        {
            lock (_renderLock)
            {
                DisplayRefreshHz = Win32Desktop.GetPrimaryDisplayRefreshRate();
                DisposeSurfacesLocked();
                Screen[] screens = Screen.AllScreens;
                for (int i = 0; i < screens.Length; i++)
                {
                    WallpaperSurfaceForm surf = new WallpaperSurfaceForm(screens[i].Bounds, true, _assets, i);
                    surf.Director.JumpToSceneByName(Config.SelectedScene);
                    surf.InitializeGpuAndAttach();
                    _surfaces.Add(surf);
                }
                SyncLockScreenBridgeLocked();
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            RebuildSurfaces();
        }

        private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock)
                _sessionLocked = true;
            else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock)
                _sessionLocked = false;
        }

        private void VSyncRenderLoop()
        {
            Stopwatch clock = Stopwatch.StartNew();
            double lastWallSec = clock.Elapsed.TotalSeconds;
            double virtualSec = lastWallSec;
            double lastOcclusionCheckSec = -10.0;
            double lastWarmStageSec = -10.0;
            double lastHeartbeatSec = -10.0;
            double fpsWindowStart = lastWallSec;
            int fpsFrames = 0;

            while (_running)
            {
                if (IsPaused)
                {
                    if (Config.EnableLockScreen)
                    {
                        double nowPause = clock.Elapsed.TotalSeconds;
                        if (nowPause - lastHeartbeatSec >= 0.5)
                        {
                            lastHeartbeatSec = nowPause;
                            lock (_renderLock)
                            {
                                if (_lockBridge != null)
                                {
                                    uint pFlags = LockScreenBridge.FlagPaused | (_sessionLocked ? LockScreenBridge.FlagSessionLocked : 0u);
                                    _lockBridge.TouchHeartbeat(pFlags);
                                }
                            }
                        }
                    }
                    Thread.Sleep(50);
                    lastWallSec = clock.Elapsed.TotalSeconds;
                    virtualSec = lastWallSec;
                    continue;
                }

                // Dedicated 60 FPS offscreen lock-screen rendering while Windows session is locked (Win+L)
                if (_sessionLocked)
                {
                    if (!Config.EnableLockScreen)
                    {
                        Thread.Sleep(100);
                        lastWallSec = clock.Elapsed.TotalSeconds;
                        virtualSec = lastWallSec;
                        continue;
                    }

                    const double lockInterval = 1.0 / 60.0;
                    double elapsedLock = clock.Elapsed.TotalSeconds - lastWallSec;
                    double remLockMs = (lockInterval - elapsedLock) * 1000.0 - 1.5;
                    if (remLockMs > 1.0)
                        Thread.Sleep((int)remLockMs);
                    while (clock.Elapsed.TotalSeconds - lastWallSec < lockInterval)
                        Thread.SpinWait(32);

                    double nowLockSec = clock.Elapsed.TotalSeconds;
                    double lockDt = nowLockSec - lastWallSec;
                    lastWallSec = nowLockSec;
                    if (lockDt <= 0.0 || lockDt > 0.25)
                        lockDt = lockInterval;
                    virtualSec += lockDt;

                    float lockSpecPhase = (float)((virtualSec / Math.Max(15.0, Config.SpectrumCycleSeconds)) % 1.0);
                    lock (_renderLock)
                    {
                        SyncLockScreenBridgeLocked();
                        if (_lockBridge != null && _surfaces.Count > 0 && _surfaces[0].Renderer != null)
                        {
                            WallpaperSurfaceForm s0 = _surfaces[0];
                            float ph0 = Config.IndependentMultiMonitor ? (lockSpecPhase + s0.SpectrumOffset) : lockSpecPhase;
                            FrameRenderState st0 = s0.Director.UpdateAndCompose(
                                s0.Canvas, lockDt, Config.AnimationSpeed, Config.ZoomScale, Config.Behavior, true);
                            ThemeColors col0 = ColorPalettes.Evaluate(Config.Theme, ph0, st0.SceneSerial);
                            s0.Renderer.RenderLockScreenOffscreenNonBlocking(
                                s0.Canvas.Buffer, s0.Canvas.ContentHash, st0, col0, _lockBridge, LockScreenBridge.FlagSessionLocked);
                            _warmFramePublished = true;
                        }
                    }
                    continue;
                }

                // 1. Synchronize directly to Windows DWM hardware VBlank!
                VSyncMode vsMode = Config.VSync;
                int hz = Math.Max(30, DisplayRefreshHz);

                if (vsMode == VSyncMode.PowerSave60 && hz > 75)
                {
                    // Pace cleanly near 60 FPS using integer VBlank divider when >=120Hz, or precision sleep + DwmFlush
                    double targetInterval = 1.0 / 60.0;
                    double elapsedSinceLast = clock.Elapsed.TotalSeconds - lastWallSec;
                    double remainMs = (targetInterval - elapsedSinceLast) * 1000.0 - 2.5;
                    if (remainMs > 1.0)
                        Thread.Sleep((int)remainMs);
                    Win32Desktop.DwmFlush();
                }
                else
                {
                    int vblankDiv = (vsMode == VSyncMode.HalfVSync && hz >= 90) ? 2 : 1;
                    for (int v = 0; v < vblankDiv; v++)
                    {
                        double beforeFlush = clock.Elapsed.TotalSeconds;
                        int hr = Win32Desktop.DwmFlush();
                        double flushMs = (clock.Elapsed.TotalSeconds - beforeFlush) * 1000.0;
                        // Fallback sleep if DWM composition is temporarily unavailable (e.g., display asleep / RDP)
                        if (hr < 0 || flushMs < 0.5)
                        {
                            int sleepMs = Math.Max(1, (int)Math.Round(1000.0 / hz));
                            Thread.Sleep(sleepMs);
                        }
                    }
                }

                // 2. VBlank PLL Time-Snapping: eliminates OS wakeup micro-jitter for glass-smooth 170Hz panning!
                double nowWallSec = clock.Elapsed.TotalSeconds;
                double rawDt = nowWallSec - lastWallSec;
                lastWallSec = nowWallSec;

                if (rawDt <= 0.0 || rawDt > 0.25)
                {
                    rawDt = 1.0 / hz;
                    virtualSec = nowWallSec;
                }

                double idealVBlank = 1.0 / hz;
                int snappedVBlanks = Math.Max(1, Math.Min(12, (int)Math.Round(rawDt / idealVBlank)));
                double snappedDt = snappedVBlanks * idealVBlank;
                double phaseError = nowWallSec - (virtualSec + snappedDt);
                double maxCorr = idealVBlank * 0.005;
                double pllDt = snappedDt + Math.Max(-maxCorr, Math.Min(maxCorr, phaseError * 0.02));
                virtualSec += pllDt;

                // FPS telemetry (1s window)
                fpsFrames++;
                if (nowWallSec - fpsWindowStart >= 0.5)
                {
                    MeasuredFps = (int)Math.Round(fpsFrames / (nowWallSec - fpsWindowStart));
                    fpsFrames = 0;
                    fpsWindowStart = nowWallSec;
                }

                // 3. Periodic occlusion check (once per second, zero allocations)
                bool checkOcclusion = (nowWallSec - lastOcclusionCheckSec >= 1.0);
                if (checkOcclusion)
                    lastOcclusionCheckSec = nowWallSec;

                bool isIdleActive = (Config.Behavior == DesktopBehaviorMode.MacOSDecelerate) &&
                                    (Win32Desktop.GetUserIdleSeconds() >= Config.IdleTriggerSeconds);

                double specCycle = Math.Max(15.0, Config.SpectrumCycleSeconds);
                float baseSpecPhase = (float)((virtualSec / specCycle) % 1.0);

                // 4. Render all visible surfaces & Present(0, 0) ready for next DWM VBlank!
                bool allOccluded = true;
                lock (_renderLock)
                {
                    for (int i = 0; i < _surfaces.Count; i++)
                    {
                        WallpaperSurfaceForm s = _surfaces[i];
                        if (checkOcclusion)
                        {
                            s.IsOccluded = Config.PauseOnFullscreen && Win32Desktop.IsMonitorCoveredByMaximizedWindow(s.TargetMonitorBounds);
                        }

                        bool forceWarmSeed = (i == 0 && Config.EnableLockScreen && _lockBridge != null && !_warmFramePublished);
                        if ((s.IsOccluded && !forceWarmSeed) || s.Renderer == null) continue;
                        if (!s.IsOccluded) allOccluded = false;

                        float phase = Config.IndependentMultiMonitor ? (baseSpecPhase + s.SpectrumOffset) : baseSpecPhase;
                        FrameRenderState state = s.Director.UpdateAndCompose(
                            s.Canvas, pllDt, Config.AnimationSpeed, Config.ZoomScale, Config.Behavior, isIdleActive);

                        ThemeColors colors = ColorPalettes.Evaluate(Config.Theme, phase, state.SceneSerial + i * 31);
                        if (i == 0 && Config.EnableLockScreen && _lockBridge != null)
                        {
                            bool stageWarm = forceWarmSeed || (nowWallSec - lastWarmStageSec >= 0.20);
                            if (stageWarm)
                            {
                                lastWarmStageSec = nowWallSec;
                                _warmFramePublished = true;
                            }
                            s.Renderer.RenderFrameAndStageLockScreen(
                                s.Canvas.Buffer, s.Canvas.ContentHash, state, colors,
                                vsync: false, enqueueStageThisTick: stageWarm, bridge: _lockBridge, bridgeFlags: 0u);
                        }
                        else
                        {
                            s.Renderer.RenderFrame(s.Canvas.Buffer, s.Canvas.ContentHash, state, colors, vsync: false);
                        }
                    }

                    if (_previewActive && _previewRenderer != null)
                    {
                        allOccluded = false;
                        DesktopBehaviorMode prevMode = Config.Behavior == DesktopBehaviorMode.StaticDynamic
                            ? DesktopBehaviorMode.StaticDynamic
                            : DesktopBehaviorMode.LiveContinuous;
                        FrameRenderState pState = _previewDirector.UpdateAndCompose(
                            _previewCanvas, pllDt, Config.AnimationSpeed, Config.ZoomScale, prevMode, true);
                        ThemeColors pColors = ColorPalettes.Evaluate(Config.Theme, baseSpecPhase, pState.SceneSerial);
                        _previewRenderer.RenderFrame(_previewCanvas.Buffer, _previewCanvas.ContentHash, pState, pColors, vsync: false);
                    }
                }

                if (allOccluded)
                {
                    if (Config.EnableLockScreen && nowWallSec - lastHeartbeatSec >= 0.5)
                    {
                        lastHeartbeatSec = nowWallSec;
                        lock (_renderLock)
                        {
                            if (_lockBridge != null)
                                _lockBridge.TouchHeartbeat(LockScreenBridge.FlagPaused);
                        }
                    }
                    // All monitors covered by fullscreen app/game and Settings hidden -> 0% GPU sleep!
                    Thread.Sleep(100);
                    lastWallSec = clock.Elapsed.TotalSeconds;
                    virtualSec = lastWallSec;
                }
            }
        }

        private void DisposeSurfacesLocked()
        {
            foreach (WallpaperSurfaceForm s in _surfaces)
            {
                try
                {
                    if (s.IsHandleCreated)
                        Win32Desktop.SetParent(s.Handle, IntPtr.Zero);
                    s.Close();
                    s.Dispose();
                }
                catch { }
            }
            _surfaces.Clear();
        }

        public void Dispose()
        {
            _running = false;
            if (_vsyncThread != null && _vsyncThread.IsAlive)
                _vsyncThread.Join(1000);

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            DetachPreviewTarget();
            lock (_renderLock)
            {
                if (_lockBridge != null)
                {
                    _lockBridge.Dispose();
                    _lockBridge = null;
                }
                DisposeSurfacesLocked();
            }
            Win32Desktop.timeEndPeriod(1);
            Win32Desktop.RefreshSystemWallpaper();
        }
    }
}
