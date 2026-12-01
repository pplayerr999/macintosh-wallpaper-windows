using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace MacintoshWallpaper
{
    public enum VSyncMode
    {
        NativeVSync = 0,   // 原生高刷垂直同步 (跟随显示器 60/120/144/170/240Hz VBlank)
        HalfVSync = 1,     // 半刷新率垂直同步 (如 170Hz->85fps, 120Hz->60fps 省电且无撕裂)
        PowerSave60 = 2    // 60 FPS 节能限帧
    }

    public class AppConfig
    {
        public ColorTheme Theme = ColorTheme.Spectrum;
        public DesktopBehaviorMode Behavior = DesktopBehaviorMode.LiveContinuous;
        public VSyncMode VSync = VSyncMode.NativeVSync;
        public string SelectedScene = "All";
        public float AnimationSpeed = 1.0f;      // 0.25x .. 2.5x
        public float SpectrumCycleSeconds = 90f; // Full spectrum cycle time
        public float ZoomScale = 1.0f;           // 0.7x .. 1.6x (1.0 = exact macOS Sequoia scale)
        public int IdleTriggerSeconds = 60;      // Used in MacOSDecelerate mode
        public bool PauseOnFullscreen = true;
        public bool IndependentMultiMonitor = true;
        public bool EnableLockScreen = false;
        public int TargetFps = 0;                // Legacy compat (0 = NativeVSync)

        private static string ConfigPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacintoshWallpaper");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.ini");
            }
        }

        public static AppConfig Load()
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (!File.Exists(ConfigPath)) return cfg;
                foreach (string raw in File.ReadAllLines(ConfigPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();

                    ColorTheme ct;
                    DesktopBehaviorMode dbm;
                    VSyncMode vsm;
                    float fv;
                    int iv;
                    bool bv;

                    switch (k)
                    {
                        case "Theme": if (Enum.TryParse(v, true, out ct)) cfg.Theme = ct; break;
                        case "Behavior": if (Enum.TryParse(v, true, out dbm)) cfg.Behavior = dbm; break;
                        case "VSync": if (Enum.TryParse(v, true, out vsm)) cfg.VSync = vsm; break;
                        case "SelectedScene": cfg.SelectedScene = v; break;
                        case "AnimationSpeed": if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fv)) cfg.AnimationSpeed = Math.Max(0.2f, Math.Min(3.0f, fv)); break;
                        case "SpectrumCycleSeconds": if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fv)) cfg.SpectrumCycleSeconds = Math.Max(15f, Math.Min(600f, fv)); break;
                        case "ZoomScale": if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fv)) cfg.ZoomScale = Math.Max(0.5f, Math.Min(2.0f, fv)); break;
                        case "IdleTriggerSeconds": if (int.TryParse(v, out iv)) cfg.IdleTriggerSeconds = Math.Max(10, Math.Min(3600, iv)); break;
                        case "PauseOnFullscreen": if (bool.TryParse(v, out bv)) cfg.PauseOnFullscreen = bv; break;
                        case "IndependentMultiMonitor": if (bool.TryParse(v, out bv)) cfg.IndependentMultiMonitor = bv; break;
                        case "EnableLockScreen": if (bool.TryParse(v, out bv)) cfg.EnableLockScreen = bv; break;
                    }
                }
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# Macintosh Dynamic Wallpaper Configuration");
                sb.AppendLine("Theme=" + Theme);
                sb.AppendLine("Behavior=" + Behavior);
                sb.AppendLine("VSync=" + VSync);
                sb.AppendLine("SelectedScene=" + (SelectedScene ?? "All"));
                sb.AppendLine("AnimationSpeed=" + AnimationSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("SpectrumCycleSeconds=" + SpectrumCycleSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("ZoomScale=" + ZoomScale.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("IdleTriggerSeconds=" + IdleTriggerSeconds);
                sb.AppendLine("PauseOnFullscreen=" + PauseOnFullscreen);
                sb.AppendLine("IndependentMultiMonitor=" + IndependentMultiMonitor);
                sb.AppendLine("EnableLockScreen=" + EnableLockScreen);
                sb.AppendLine("TargetFps=" + TargetFps);
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private const string AutoStartRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutoStartValueName = "MacintoshDynamicWallpaper";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(AutoStartRegKey, false))
                {
                    if (rk == null) return false;
                    string val = rk.GetValue(AutoStartValueName) as string;
                    return !string.IsNullOrEmpty(val);
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(AutoStartRegKey, true))
                {
                    if (rk == null) return;
                    if (enable)
                        rk.SetValue(AutoStartValueName, "\"" + exePath + "\" --minimized");
                    else
                        rk.DeleteValue(AutoStartValueName, false);
                }
            }
            catch { }
        }
    }
}
