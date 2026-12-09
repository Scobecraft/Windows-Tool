using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Text;

namespace Corenook.Core
{
    public static class AppInfo
    {
        public const string Name = "Corenook";
        public const string Version = "2.5.0";
        static readonly CultureInfo deCulture = CultureInfo.GetCultureInfo("de-DE"), enCulture = CultureInfo.GetCultureInfo("en-GB");
        /// <summary>Kultur für Zahlen und Datumsangaben in der Oberfläche (Deutsch, bei englischer Oberfläche Englisch).</summary>
        public static CultureInfo De => Lang.En ? enCulture : deCulture;
        public static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;
        /// <summary>Demo-Modus (--demo) oder kein Windows: Funktionen liefern Beispieldaten statt echte Eingriffe.</summary>
        public static bool Demo;
        public static bool Fake => Demo || !IsWindows;
        public static bool IsMac => !IsWindows && (Directory.Exists("/System/Library/CoreServices") || Directory.Exists("/Applications/Utilities"));
        public static bool IsLinux => !IsWindows && !IsMac;
        /// <summary>Echte Werte unter Linux/macOS (eigene Quellen statt Windows-Schnittstellen).</summary>
        public static bool UnixLive => !IsWindows && !Demo;
        /// <summary>Name des Betriebssystems für Anzeige, Feedback und Statistik.</summary>
        public static string OsName => IsWindows ? "Windows" : IsMac ? "macOS" : "Linux";
        /// <summary>Plattform-Kennung für Updates und Downloads: windows, mac, linux.</summary>
        public static string PlatformId => IsWindows ? "windows" : IsMac ? "mac" : "linux";
        /// <summary>Haftungsausschluss – gleicher Wortlaut wie im Setup und auf der Webseite.</summary>
        public const string Disclaimer =
            "Corenook wird kostenlos und ohne Gewähr bereitgestellt. Die Nutzung erfolgt auf eigene Verantwortung. Viele Funktionen ändern Windows-Einstellungen, Treiber, Programme oder Dateien.\n" +
            "Lies bei allem, wo du dir nicht sicher bist, zuerst die Erklärung (das „i“ bzw. die Beschreibung) und lege vor Änderungen einen Wiederherstellungspunkt und eine Sicherung deiner wichtigen Dateien an.\n" +
            "Für Schäden an Hardware, Software oder Daten, für Datenverlust oder Ausfälle, die durch die Nutzung von Corenook entstehen, wird keine Haftung übernommen. Das gilt nicht bei Vorsatz oder grober Fahrlässigkeit, bei Verletzung von Leben, Körper oder Gesundheit und in anderen Fällen, in denen die Haftung gesetzlich nicht ausgeschlossen werden kann (z. B. nach dem Produkthaftungsgesetz).";
    }

    /// <summary>Prozessor-Architektur von Windows und von Corenook selbst (x64, ARM64, 32 Bit).</summary>
    public static class Platform
    {
        public enum Arch { X86, X64, Arm64, Unknown }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);
        static Arch? os;
        /// <summary>Echte Architektur von Windows – auch wenn Corenook emuliert läuft.</summary>
        public static Arch Os
        {
            get
            {
                if (os.HasValue) return os.Value;
                var a = Arch.Unknown;
                if (AppInfo.IsWindows)
                {
                    try
                    {
                        // ab Windows 10 1709: liefert die echte Maschine, auch unter x86/x64-Emulation auf ARM
                        if (IsWow64Process2(Process.GetCurrentProcess().Handle, out _, out var native))
                            a = native == 0xAA64 ? Arch.Arm64 : native == 0x8664 ? Arch.X64 : native == 0x014C ? Arch.X86 : Arch.Unknown;
                    }
                    catch { }
                    if (a == Arch.Unknown)
                    {
                        var env = (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "").ToUpperInvariant();
                        a = env == "ARM64" ? Arch.Arm64 : env == "AMD64" ? Arch.X64 : env == "X86" ? Arch.X86 : Environment.Is64BitOperatingSystem ? Arch.X64 : Arch.X86;
                    }
                }
                else
                {
                    var m = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture;
                    a = m == System.Runtime.InteropServices.Architecture.Arm64 ? Arch.Arm64 : m == System.Runtime.InteropServices.Architecture.X86 ? Arch.X86 : Arch.X64;
                }
                os = a; return a;
            }
        }
        /// <summary>Architektur, in der Corenook gerade läuft (unter ARM64 ohne .NET 4.8.1 z. B. emuliert als x64).</summary>
        public static Arch Proc
        {
            get
            {
                try
                {
                    var p = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture;
                    return p == System.Runtime.InteropServices.Architecture.Arm64 ? Arch.Arm64 : p == System.Runtime.InteropServices.Architecture.X86 ? Arch.X86 : p == System.Runtime.InteropServices.Architecture.X64 ? Arch.X64 : Arch.Unknown;
                }
                catch { return IntPtr.Size == 8 ? Arch.X64 : Arch.X86; }
            }
        }
        public static bool IsArm => Os == Arch.Arm64;
        public static bool Is32BitOs => Os == Arch.X86;
        /// <summary>Kernel-Treiber wie PawnIO gibt es nur für x64-Windows.</summary>
        public static bool DriverSupported => AppInfo.IsWindows && Os == Arch.X64;
        /// <summary>Direkte Hardware-Zugriffe (CPUID, Super-I/O-Chip) gibt es nur auf x86/x64-Prozessoren.</summary>
        public static bool X86Hardware => Os == Arch.X64 || Os == Arch.X86;
        public static string Name(Arch a) => a == Arch.Arm64 ? "ARM64" : a == Arch.X64 ? "x64 (64 Bit)" : a == Arch.X86 ? "x86 (32 Bit)" : "unbekannt";
        public static string Describe() => Name(Os) + (Proc != Os && Proc != Arch.Unknown ? ", Corenook läuft emuliert als " + Name(Proc) : "");
        /// <summary>Programm aus System32 – ein 32-Bit-Prozess auf 64-Bit-Windows landet sonst in SysWOW64, wo z. B. pnputil oder manage-bde fehlen.</summary>
        public static string SystemExe(string exe)
        {
            if (!AppInfo.IsWindows || exe.IndexOfAny(new[] { '\\', '/' }) >= 0) return exe;
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
            {
                var name = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : exe + ".exe";
                var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sysnative", name);
                if (File.Exists(p)) return p;
            }
            return exe;
        }
    }

    public static class Paths
    {
        public static string DataDir
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Corenook");
                Directory.CreateDirectory(d);
                return d;
            }
        }
        public static string TestsDir { get { var d = Path.Combine(DataDir, "Langzeittests"); Directory.CreateDirectory(d); return d; } }
        public static string SettingsFile => Path.Combine(DataDir, "settings.ini");
        public static string LogFile => Path.Combine(DataDir, "corenook.log");
        public static string AppDir => AppDomain.CurrentDomain.BaseDirectory;
        public static string ExePath => Process.GetCurrentProcess().MainModule.FileName;

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("Öffnen fehlgeschlagen: " + path + " – " + ex.Message); }
        }
    }

    public static class Log
    {
        static readonly object Gate = new object();
        public static void Write(string msg)
        {
            try
            {
                lock (Gate)
                {
                    var f = Paths.LogFile;
                    if (File.Exists(f) && new FileInfo(f).Length > 2_000_000)
                        File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    /// <summary>Einfache key=value-Datei. Werte werden invariant gespeichert.</summary>
    public class Ini
    {
        readonly Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Ini() { }
        public static Ini Load(string file)
        {
            var ini = new Ini();
            try
            {
                if (File.Exists(file))
                    foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
                    {
                        var i = line.IndexOf('=');
                        if (i > 0) ini.map[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
            }
            catch { }
            return ini;
        }
        public void Save(string file)
        {
            var sb = new StringBuilder();
            foreach (var kv in map) sb.Append(kv.Key).Append('=').Append(kv.Value).AppendLine();
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
        }
        public string Get(string k, string def = "") => map.TryGetValue(k, out var v) ? v : def;
        public int GetInt(string k, int def) => int.TryParse(Get(k), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;
        public float GetFloat(string k, float def) => float.TryParse(Get(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;
        public bool GetBool(string k, bool def) { var s = Get(k); return s == "" ? def : s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase); }
        public DateTime GetDate(string k) => DateTime.TryParse(Get(k), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.MinValue;
        public void Set(string k, string v) => map[k] = (v ?? "").Replace("\r", " ").Replace("\n", " ");
        public void Set(string k, int v) => map[k] = v.ToString(CultureInfo.InvariantCulture);
        public void Set(string k, float v) => map[k] = float.IsNaN(v) ? "" : v.ToString("0.##", CultureInfo.InvariantCulture);
        public void Set(string k, bool v) => map[k] = v ? "1" : "0";
        public void Set(string k, DateTime v) => map[k] = v.ToString("o", CultureInfo.InvariantCulture);
        public IEnumerable<string> Keys => map.Keys.ToList();
        public void Remove(string k) => map.Remove(k);
    }

    public class Settings
    {
        public static Settings Current { get; private set; } = new Settings();

        public bool Fahrenheit;
        public int LiveIntervalMs = 1000;
        public bool CloseToTray = true;
        public bool TrayTemperature = true;
        public bool IntroSeen;
        public bool TrayHintShown;
        public float CpuWarn = 95, GpuWarn = 88, BoardWarn = 75, DiskWarn = 70;
        public bool AlertsEnabled = true;
        public int TestDurationMin = 120;   // 0 = unbegrenzt
        public int TestIntervalSec = 2;
        public bool TestMinimizeToTray = true;
        public bool Dark = true;
        public int Palette = 0, AccentColor = -1;
        public int ViewMode = 0;            // 0 = Einfach, 1 = Erweitert
        // In-Game-Overlay
        public bool OverlayEnabled;
        public int OverlayCorner;           // 0 oben links, 1 oben rechts, 2 unten links, 3 unten rechts, 4 frei
        public int OverlayX = 40, OverlayY = 40, OverlayMargin = 16;
        public int OverlaySize = 1;         // 0..3
        public int OverlayBg = 2;           // 0..3
        public int OverlayItems = 0x1F;     // Bitmaske, siehe OverlayItem
        public bool OverlayHotkey = true;
        // Updates
        public bool AutoUpdateCheck = true;
        public DateTime LastUpdateCheck;
        public string LastVersion = "";
        public string FeedbackEmail = "", FeedbackName = "";
        public int UpdateChannel;            // 0 = Stabil, 1 = Beta
        public bool ShareStats = true;       // anonyme Nutzungsstatistik
        public bool Animations = true;       // weiche Übergänge in der Oberfläche
        public bool PrivacyRestorePoint = true; // vor Datenschutz-Änderungen Wiederherstellungspunkt anlegen
        public bool PrivacyReapply = true;      // von Windows zurückgesetzte Datenschutz-Einstellungen automatisch wieder setzen
        public string InstallId = "";
        // Lüftersteuerung: 0 = BIOS, 1 Leise, 2 Ausgewogen, 3 Leistung, 4 Eigene
        public int FanProfile;
        public bool NetHideVirtual = true;   // virtuelle Netzwerkadapter (VMware, Hyper-V …) ausblenden
        public string Language = "";        // "de", "en" oder leer (= beim ersten Start automatisch)
        public int LogsRange = 1;           // Fehlerprotokoll: 0 = 24 Stunden, 1 = 7 Tage, 2 = 30 Tage
        public string FanCurveCpu = "", FanCurveGpu = "";

        public static void Load()
        {
            var i = Ini.Load(Paths.SettingsFile);
            var s = new Settings();
            s.Fahrenheit = i.GetBool("fahrenheit", false);
            s.LiveIntervalMs = Math.Max(500, i.GetInt("live_interval_ms", 1000));
            s.CloseToTray = i.GetBool("close_to_tray", true);
            s.TrayTemperature = i.GetBool("tray_temperature", true);
            s.IntroSeen = i.GetBool("intro_seen", false);
            s.TrayHintShown = i.GetBool("tray_hint", false);
            s.CpuWarn = i.GetFloat("cpu_warn", 95);
            s.GpuWarn = i.GetFloat("gpu_warn", 88);
            s.BoardWarn = i.GetFloat("board_warn", 75);
            s.DiskWarn = i.GetFloat("disk_warn", 70);
            s.AlertsEnabled = i.GetBool("alerts", true);
            s.TestDurationMin = i.GetInt("test_duration_min", 120);
            s.TestIntervalSec = Math.Max(1, i.GetInt("test_interval_s", 2));
            s.TestMinimizeToTray = i.GetBool("test_minimize", true);
            s.Dark = i.GetBool("dark", true);
            s.Palette = i.GetInt("theme", 0); s.AccentColor = i.GetInt("accent", -1);
            // Früher drei Ansichten (0 Einfach, 1 Voll, 2 Profi) unter „view_mode“ – Voll und Profi werden zu „Erweitert“
            s.ViewMode = i.Get("view") != "" ? Math.Max(0, Math.Min(1, i.GetInt("view", 0))) : i.Get("view_mode") != "" ? (i.GetInt("view_mode", 1) >= 1 ? 1 : 0) : 0;
            s.OverlayEnabled = i.GetBool("overlay", false);
            s.OverlayCorner = i.GetInt("overlay_corner", 0);
            s.OverlayX = i.GetInt("overlay_x", 40); s.OverlayY = i.GetInt("overlay_y", 40);
            s.OverlayMargin = i.GetInt("overlay_margin", 16);
            s.OverlaySize = i.GetInt("overlay_size", 1); s.OverlayBg = i.GetInt("overlay_bg", 2);
            s.OverlayItems = i.GetInt("overlay_items", 0x1F);
            s.OverlayHotkey = i.GetBool("overlay_hotkey", true);
            s.AutoUpdateCheck = i.GetBool("auto_update", true);
            s.LastUpdateCheck = i.GetDate("last_update_check");
            s.LastVersion = i.Get("last_version", "");
            s.FeedbackEmail = i.Get("feedback_email", ""); s.FeedbackName = i.Get("feedback_name", "");
            s.UpdateChannel = i.GetInt("update_channel", 0) == 1 ? 1 : 0;
            s.ShareStats = i.GetBool("share_stats", true);
            s.Animations = i.GetBool("animations", true);
            s.PrivacyRestorePoint = i.GetBool("privacy_restore_point", true);
            s.PrivacyReapply = i.GetBool("privacy_reapply", true);
            s.FanProfile = Math.Max(0, Math.Min(4, i.GetInt("fan_profile", 0)));
            s.NetHideVirtual = i.GetBool("net_hide_virtual", true);
            s.LogsRange = Math.Max(0, Math.Min(2, i.GetInt("logs_range", 1)));
            s.Language = i.Get("language", "");
            s.FanCurveCpu = i.Get("fan_curve_cpu", ""); s.FanCurveGpu = i.Get("fan_curve_gpu", "");
            // Zufällige Installations-ID (eigene Datei, damit sie sofort dauerhaft ist)
            try
            {
                var idf = Path.Combine(Paths.DataDir, "install-id");
                s.InstallId = File.Exists(idf) ? File.ReadAllText(idf).Trim() : "";
                if (!System.Text.RegularExpressions.Regex.IsMatch(s.InstallId, "^[0-9a-f]{32}$")) { s.InstallId = Guid.NewGuid().ToString("N"); File.WriteAllText(idf, s.InstallId); }
            }
            catch { s.InstallId = ""; }
            Current = s;
        }

        public void Save()
        {
            try
            {
                var i = new Ini();
                i.Set("fahrenheit", Fahrenheit);
                i.Set("live_interval_ms", LiveIntervalMs);
                i.Set("close_to_tray", CloseToTray);
                i.Set("tray_temperature", TrayTemperature);
                i.Set("intro_seen", IntroSeen);
                i.Set("tray_hint", TrayHintShown);
                i.Set("cpu_warn", CpuWarn);
                i.Set("gpu_warn", GpuWarn);
                i.Set("board_warn", BoardWarn);
                i.Set("disk_warn", DiskWarn);
                i.Set("alerts", AlertsEnabled);
                i.Set("test_duration_min", TestDurationMin);
                i.Set("test_interval_s", TestIntervalSec);
                i.Set("test_minimize", TestMinimizeToTray);
                i.Set("dark", Dark); i.Set("theme", Palette); i.Set("accent", AccentColor); i.Set("view", ViewMode);
                i.Set("overlay", OverlayEnabled); i.Set("overlay_corner", OverlayCorner);
                i.Set("overlay_x", OverlayX); i.Set("overlay_y", OverlayY); i.Set("overlay_margin", OverlayMargin);
                i.Set("overlay_size", OverlaySize); i.Set("overlay_bg", OverlayBg);
                i.Set("overlay_items", OverlayItems); i.Set("overlay_hotkey", OverlayHotkey);
                i.Set("last_version", AppInfo.Version);
                i.Set("auto_update", AutoUpdateCheck); i.Set("last_update_check", LastUpdateCheck); i.Set("feedback_email", FeedbackEmail); i.Set("feedback_name", FeedbackName);
                i.Set("update_channel", UpdateChannel); i.Set("share_stats", ShareStats); i.Set("animations", Animations); i.Set("privacy_restore_point", PrivacyRestorePoint); i.Set("privacy_reapply", PrivacyReapply);
                i.Set("fan_profile", FanProfile); i.Set("net_hide_virtual", NetHideVirtual); i.Set("logs_range", LogsRange); i.Set("language", Language); i.Set("fan_curve_cpu", FanCurveCpu); i.Set("fan_curve_gpu", FanCurveGpu);
                i.Save(Paths.SettingsFile);
            }
            catch (Exception ex) { Log.Write("Einstellungen nicht gespeichert: " + ex.Message); }
        }
    }

    public static class Native
    {
        public const int HWND_BROADCAST = 0xFFFF;
        public const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string msg);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, int msg, int action, IntPtr p);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        static int showMsg, quitMsg;
        public static int ShowMessage { get { if (showMsg == 0 && AppInfo.IsWindows) showMsg = RegisterWindowMessage("Corenook.Show"); return showMsg; } }
        public static int QuitMessage { get { if (quitMsg == 0 && AppInfo.IsWindows) quitMsg = RegisterWindowMessage("Corenook.Quit"); return quitMsg; } }

        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; public SIZE(int x, int y) { CX = x; CY = y; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        public static void TryRoundCorners(IntPtr hwnd)
        {
            if (!AppInfo.IsWindows) return;
            try { int pref = 2; DwmSetWindowAttribute(hwnd, 33, ref pref, 4); } catch { }
        }

        public static bool IsAdmin()
        {
            if (!AppInfo.IsWindows) return false;
            try
            {
                var id = System.Security.Principal.WindowsIdentity.GetCurrent();
                return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    /// <summary>Autostart über die Aufgabenplanung, damit Corenook ohne UAC-Abfrage mit Adminrechten startet.</summary>
    public static class Autostart
    {
        const string TaskName = "Corenook";
        public static bool IsEnabled()
        {
            if (!AppInfo.IsWindows) return false;
            return Run("/Query /TN \"" + TaskName + "\"") == 0;
        }
        public static bool Exists(string name) => AppInfo.IsWindows && Run("/Query /TN \"" + name + "\"") == 0;
        public static bool Delete(string name) => AppInfo.IsWindows && Run("/Delete /F /TN \"" + name + "\"") == 0;
        public static bool Set(bool on)
        {
            if (!AppInfo.IsWindows) return false;
            if (on)
                return Run("/Create /F /TN \"" + TaskName + "\" /SC ONLOGON /RL HIGHEST /DELAY 0000:20 /TR \"\\\"" + Paths.ExePath + "\\\" --tray\"") == 0;
            return Run("/Delete /F /TN \"" + TaskName + "\"") == 0;
        }
        static int Run(string args)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(Platform.SystemExe("schtasks.exe"), args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
                p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                p.WaitForExit(10000);
                return p.ExitCode;
            }
            catch (Exception ex) { Log.Write("schtasks: " + ex.Message); return -1; }
        }
    }

    /// <summary>PawnIO ist der signierte Treiber, über den LibreHardwareMonitor CPU-/Mainboard-Sensoren liest.</summary>
    public static class PawnIO
    {
        public static bool IsInstalled()
        {
            if (!AppInfo.IsWindows) return false;
            try
            {
                using (var k = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                    .OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    return k != null;
            }
            catch { return false; }
        }
        static bool? cached;
        public static bool IsInstalledCached { get { if (!cached.HasValue) cached = IsInstalled(); return cached.Value; } }
        public static void Refresh() => cached = IsInstalled();
        public static string SetupPath => Path.Combine(Paths.AppDir, "driver", "PawnIO_setup.exe");

        /// <summary>Installiert PawnIO still. Gibt true zurück, wenn es danach installiert ist.</summary>
        /// <summary>PawnIO ist ein x64-Kerneltreiber – auf ARM64 und 32-Bit-Windows nicht installierbar.</summary>
        public static bool Supported => Platform.DriverSupported;
        public static bool Install()
        {
            if (!Supported || !File.Exists(SetupPath)) return false;
            try
            {
                var p = Process.Start(new ProcessStartInfo(SetupPath, "-install -silent") { UseShellExecute = true, Verb = "runas" });
                p.WaitForExit(120000);
                Log.Write("PawnIO-Setup beendet mit " + p.ExitCode);
            }
            catch (Exception ex) { Log.Write("PawnIO-Setup fehlgeschlagen: " + ex.Message); }
            return IsInstalled();
        }
    }
}

namespace Corenook.Core
{
    /// <summary>Absturzberichte: werden bei einem Absturz gespeichert und beim nächsten Start zum Senden angeboten.</summary>
    public static class CrashReport
    {
        static string Dir { get { var d = Path.Combine(Paths.DataDir, "Abstürze"); Directory.CreateDirectory(d); return d; } }
        static string PendingFile => Path.Combine(Dir, "offen.txt");

        public static void Save(object ex, bool fatal)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine((fatal ? "Absturz" : "Unbehandelter Fehler") + " am " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("Corenook " + AppInfo.Version + " · " + Environment.OSVersion.VersionString + " · .NET " + Environment.Version);
                sb.AppendLine();
                sb.AppendLine(ex?.ToString() ?? "(keine Details)");
                var text = sb.ToString();
                File.WriteAllText(Path.Combine(Dir, "absturz-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt"), text, Encoding.UTF8);
                // Nur den ersten Fehler bis zum nächsten Start zum Senden merken
                if (!File.Exists(PendingFile)) File.WriteAllText(PendingFile, text, Encoding.UTF8);
                // Nicht mehr als 20 alte Berichte aufheben
                foreach (var old in new DirectoryInfo(Dir).GetFiles("absturz-*.txt").OrderByDescending(f => f.Name).Skip(20)) old.Delete();
            }
            catch { }
        }

        /// <summary>Offener Bericht vom letzten Lauf oder null.</summary>
        public static string Pending { get { try { return File.Exists(PendingFile) ? File.ReadAllText(PendingFile, Encoding.UTF8) : null; } catch { return null; } } }
        public static void Clear() { try { File.Delete(PendingFile); } catch { } }
    }
}

namespace Corenook.Core
{
    /// <summary>
    /// Übernahme aus der Zeit vor der Umbenennung (früherer Programmname): Daten-Ordner und Autostart-Aufgabe
    /// werden einmalig auf Corenook umgezogen. Das Setup erledigt Programmordner, Verknüpfungen und Deinstallations-Eintrag.
    /// </summary>
    public static class Legacy
    {
        /// <summary>Früherer Programmname – nur für den Umzug alter Installationen.</summary>
        public const string OldName = "Tempy";
        static string LocalData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string OldDataDir => Path.Combine(LocalData, OldName);

        /// <summary>Muss vor dem ersten Zugriff auf <see cref="Paths.DataDir"/> laufen.</summary>
        public static void MigrateData()
        {
            try
            {
                var neu = Path.Combine(LocalData, "Corenook");
                if (!Directory.Exists(OldDataDir)) return;
                if (!Directory.Exists(neu)) { Directory.Move(OldDataDir, neu); }
                else
                {
                    // Beide vorhanden (z. B. abgebrochener Umzug): fehlende Dateien übernehmen
                    foreach (var f in Directory.GetFiles(OldDataDir, "*", SearchOption.AllDirectories))
                    {
                        var t = Path.Combine(neu, f.Substring(OldDataDir.Length).TrimStart(Path.DirectorySeparatorChar));
                        if (File.Exists(t)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(t));
                        File.Copy(f, t);
                    }
                    Directory.Delete(OldDataDir, true);
                }
                var oldLog = Path.Combine(neu, OldName.ToLowerInvariant() + ".log");
                if (File.Exists(oldLog)) File.Delete(oldLog);
                Log.Write("Daten aus dem früheren Programmordner übernommen");
            }
            catch (Exception ex) { Log.Write("Datenübernahme: " + ex.Message); }
        }

        /// <summary>Alte Autostart-Aufgabe durch die neue ersetzen (braucht Administratorrechte).</summary>
        public static void MigrateAutostart()
        {
            if (!AppInfo.IsWindows || !Native.IsAdmin()) return;
            try
            {
                if (!Autostart.Exists(OldName)) return;
                Autostart.Set(true);
                Autostart.Delete(OldName);
                Log.Write("Autostart übernommen");
            }
            catch (Exception ex) { Log.Write("Autostart-Übernahme: " + ex.Message); }
        }
    }
}
