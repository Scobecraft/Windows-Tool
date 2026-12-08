using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Corenook.Core;

namespace Corenook.Tools
{
    public sealed class MonitorInfo
    {
        public string Device;        // \\.\DISPLAY1
        public string Name;          // Anzeigename des Monitors
        public string Gpu;           // Grafikchip, an dem der Monitor hängt
        public bool Primary, Internal, OnIgpu;
        public string Connection;    // HDMI, DisplayPort, …
        public int Width, Height, Hz, Bits;
        public int MaxHz;            // höchste Bildrate bei der aktuellen Auflösung
        public int NativeW, NativeH; // größte angebotene Auflösung
        public int Scale;            // Skalierung in Prozent (0 = unbekannt)
        public bool HdrSupported, HdrOn;
        public bool HzLow => MaxHz > Hz + 2;
        public bool ResLow => NativeW * NativeH > Width * Height && !(NativeW == Height && NativeH == Width);
    }

    /// <summary>Bildschirm-Check: Bildrate, Auflösung, Anschluss an der richtigen Grafikkarte, HDR und Skalierung.</summary>
    public static class Display
    {
        public static string DedicatedGpu;  // gefundene Grafikkarte (wenn vorhanden)

        public static List<MonitorInfo> Monitors()
        {
            if (AppInfo.Fake) return Demo();
            var list = new List<MonitorInfo>();
            var gpus = new List<string>();
            for (uint i = 0; ; i++)
            {
                var dd = new DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(dd);
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if (!string.IsNullOrWhiteSpace(dd.DeviceString) && !gpus.Contains(dd.DeviceString)) gpus.Add(dd.DeviceString);
                if ((dd.StateFlags & 1) == 0) continue; // nicht am Desktop
                var m = new MonitorInfo { Device = dd.DeviceName, Gpu = dd.DeviceString, Primary = (dd.StateFlags & 4) != 0 };
                var mon = new DISPLAY_DEVICE(); mon.cb = Marshal.SizeOf(mon);
                if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0)) m.Name = mon.DeviceString;
                var cur = NewMode();
                if (!EnumDisplaySettings(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref cur)) continue;
                m.Width = cur.dmPelsWidth; m.Height = cur.dmPelsHeight; m.Hz = cur.dmDisplayFrequency; m.Bits = cur.dmBitsPerPel; m.MaxHz = m.Hz;
                m.NativeW = m.Width; m.NativeH = m.Height;
                for (int k = 0; ; k++)
                {
                    var dm = NewMode();
                    if (!EnumDisplaySettings(dd.DeviceName, k, ref dm)) break;
                    if ((dm.dmDisplayFlags & 2) != 0 || dm.dmBitsPerPel < 24) continue; // Zeilensprung / wenige Farben
                    if (dm.dmPelsWidth == m.Width && dm.dmPelsHeight == m.Height && dm.dmDisplayFrequency > m.MaxHz && dm.dmDisplayFrequency < 1000) m.MaxHz = dm.dmDisplayFrequency;
                    if ((long)dm.dmPelsWidth * dm.dmPelsHeight > (long)m.NativeW * m.NativeH) { m.NativeW = dm.dmPelsWidth; m.NativeH = dm.dmPelsHeight; }
                }
                list.Add(m);
            }
            try { AddDisplayConfig(list); } catch (Exception ex) { Log.Write("Display-Config: " + ex.Message); }
            try { AddScaling(list); } catch (Exception ex) { Log.Write("Skalierung: " + ex.Message); }
            DedicatedGpu = gpus.FirstOrDefault(IsDedicated);
            bool desktop = SystemInformation.PowerStatus.BatteryChargeStatus == BatteryChargeStatus.NoSystemBattery;
            foreach (var m in list)
                m.OnIgpu = desktop && DedicatedGpu != null && IsIntegrated(m.Gpu) && !m.Internal;
            return list;
        }

        static bool Has(string s, string t) => s != null && s.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0;
        public static bool IsDedicated(string g) =>
            Has(g, "NVIDIA") && !Has(g, "Tegra") || Has(g, "Radeon RX") || Has(g, "Radeon Pro") || Has(g, "Radeon R9") || Has(g, "Radeon R7") ||
            System.Text.RegularExpressions.Regex.IsMatch(g ?? "", @"Arc\(TM\)\s*[AB]\d|Arc\s+[AB]\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        public static bool IsIntegrated(string g) =>
            Has(g, "Intel") && !IsDedicated(g) ||
            Has(g, "AMD") && !IsDedicated(g) && (Has(g, "Radeon(TM) Graphics") || Has(g, "Radeon Graphics") || Has(g, "Vega"));

        /// <summary>Stellt die höchste Bildrate bei gleicher Auflösung ein. Gibt einen Fehlertext oder null zurück.</summary>
        public static string SetMaxHz(MonitorInfo m)
        {
            if (AppInfo.Fake) { m.Hz = m.MaxHz; return null; }
            DEVMODE best = NewMode(); bool found = false;
            for (int k = 0; ; k++)
            {
                var dm = NewMode();
                if (!EnumDisplaySettings(m.Device, k, ref dm)) break;
                if ((dm.dmDisplayFlags & 2) != 0 || dm.dmPelsWidth != m.Width || dm.dmPelsHeight != m.Height || dm.dmDisplayFrequency != m.MaxHz) continue;
                if (!found || dm.dmBitsPerPel == m.Bits) { best = dm; found = true; }
            }
            if (!found) return "Die Bildrate " + m.MaxHz + " Hz wird nicht mehr angeboten.";
            best.dmFields = DM_BITSPERPEL | DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
            int r = ChangeDisplaySettingsEx(m.Device, ref best, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            if (r != 0) return "Windows lehnt diese Einstellung ab (Code " + r + "). Stelle die Bildrate in den Anzeigeeinstellungen ein.";
            r = ChangeDisplaySettingsEx(m.Device, ref best, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (r == 1) return "Umgestellt – wirkt nach einem Neustart.";
            if (r != 0) return "Umstellen fehlgeschlagen (Code " + r + ").";
            Log.Write("Bildrate " + m.Device + ": " + m.Hz + " → " + m.MaxHz + " Hz");
            m.Hz = m.MaxHz; return null;
        }

        /// <summary>Für Rückgängig: alte Bildrate wiederherstellen.</summary>
        public static string SetHz(MonitorInfo m, int hz)
        {
            int old = m.MaxHz; m.MaxHz = hz;
            var err = SetMaxHz(m); m.MaxHz = old; return err;
        }

        static List<MonitorInfo> Demo() => new List<MonitorInfo>
        {
            new MonitorInfo { Device = @"\\.\DISPLAY1", Name = "ASUS VG27AQ", Gpu = "NVIDIA GeForce RTX 4070", Primary = true, Connection = "DisplayPort", Width = 2560, Height = 1440, Hz = 60, MaxHz = 165, Bits = 32, NativeW = 2560, NativeH = 1440, Scale = 100, HdrSupported = true },
            new MonitorInfo { Device = @"\\.\DISPLAY2", Name = "DELL P2419H", Gpu = "Intel(R) UHD Graphics 770", Connection = "HDMI", Width = 1920, Height = 1080, Hz = 60, MaxHz = 60, Bits = 32, NativeW = 1920, NativeH = 1080, Scale = 100, OnIgpu = true },
        };

        // ---------------- Anschlussart und HDR (DisplayConfig-API) ----------------
        static void AddDisplayConfig(List<MonitorInfo> list)
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint np, out uint nm) != 0) return;
            IntPtr paths = Marshal.AllocHGlobal((int)np * 72), modes = Marshal.AllocHGlobal((int)nm * 64);
            IntPtr buf = Marshal.AllocHGlobal(512);
            try
            {
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return;
                for (int i = 0; i < np; i++)
                {
                    IntPtr p = paths + i * 72;
                    // Quelle → GDI-Name (\\.\DISPLAYn)
                    Header(buf, 1, 84, Marshal.ReadInt64(p, 0), Marshal.ReadInt32(p, 8));
                    if (DisplayConfigGetDeviceInfo(buf) != 0) continue;
                    var gdi = Marshal.PtrToStringUni(buf + 20);
                    var m = list.FirstOrDefault(x => string.Equals(x.Device, gdi, StringComparison.OrdinalIgnoreCase));
                    if (m == null) continue;
                    long tAdapter = Marshal.ReadInt64(p, 20); int tId = Marshal.ReadInt32(p, 28);
                    uint tech = (uint)Marshal.ReadInt32(p, 36);
                    m.Internal = (tech & 0x80000000) != 0 || tech == 11 || tech == 13 || tech == 16;
                    m.Connection = Tech(tech);
                    // Ziel → Klarname des Monitors
                    Header(buf, 2, 420, tAdapter, tId);
                    if (DisplayConfigGetDeviceInfo(buf) == 0)
                    {
                        var name = Marshal.PtrToStringUni(buf + 36);
                        if (!string.IsNullOrWhiteSpace(name)) m.Name = name;
                    }
                    if (m.Internal && (string.IsNullOrWhiteSpace(m.Name) || Has(m.Name, "Generic") || Has(m.Name, "PnP"))) m.Name = "Eingebauter Bildschirm";
                    // HDR
                    Header(buf, 9, 32, tAdapter, tId);
                    if (DisplayConfigGetDeviceInfo(buf) == 0)
                    {
                        uint v = (uint)Marshal.ReadInt32(buf, 20);
                        m.HdrSupported = (v & 1) != 0; m.HdrOn = (v & 2) != 0;
                    }
                }
            }
            finally { Marshal.FreeHGlobal(paths); Marshal.FreeHGlobal(modes); Marshal.FreeHGlobal(buf); }
        }

        static void Header(IntPtr b, int type, int size, long adapter, int id)
        {
            for (int i = 0; i < size; i += 4) Marshal.WriteInt32(b, i, 0);
            Marshal.WriteInt32(b, 0, type); Marshal.WriteInt32(b, 4, size); Marshal.WriteInt64(b, 8, adapter); Marshal.WriteInt32(b, 16, id);
        }

        static string Tech(uint t)
        {
            if ((t & 0x80000000) != 0) return "intern";
            switch (t)
            {
                case 0: return "VGA";
                case 4: return "DVI";
                case 5: return "HDMI";
                case 6: return "LVDS (intern)";
                case 10: return "DisplayPort";
                case 11: return "DisplayPort (intern)";
                case 12: return "USB-C/Thunderbolt";
                case 13: return "intern";
                case 15: return "Miracast (drahtlos)";
                case 16: return "intern";
                default: return null;
            }
        }

        // ---------------- Skalierung je Monitor ----------------
        static void AddScaling(List<MonitorInfo> list)
        {
            IntPtr old = IntPtr.Zero; bool set = false;
            try { old = SetThreadDpiAwarenessContext(new IntPtr(-4)); set = old != IntPtr.Zero; } catch { }
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, r, d) =>
                {
                    var mi = new MONITORINFOEX(); mi.cbSize = Marshal.SizeOf(mi);
                    if (GetMonitorInfo(h, ref mi))
                    {
                        var m = list.FirstOrDefault(x => string.Equals(x.Device, mi.szDevice, StringComparison.OrdinalIgnoreCase));
                        if (m != null && set && GetDpiForMonitor(h, 0, out uint dx, out uint dy) == 0) m.Scale = (int)Math.Round(dx * 100 / 96.0);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            finally { if (set) try { SetThreadDpiAwarenessContext(old); } catch { } }
        }

        // ---------------- Windows-API ----------------
        const int ENUM_CURRENT_SETTINGS = -1, CDS_UPDATEREGISTRY = 1, CDS_TEST = 2;
        const int DM_BITSPERPEL = 0x40000, DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000;
        const uint QDC_ONLY_ACTIVE_PATHS = 2;

        static DEVMODE NewMode() { var d = new DEVMODE(); d.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); return d; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, IntPtr r, IntPtr d);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string dev, uint i, ref DISPLAY_DEVICE dd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, IntPtr paths, ref uint nm, IntPtr modes, IntPtr topo);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(IntPtr packet);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX mi);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h, int type, out uint x, out uint y);
    }
}

namespace Corenook.Tools
{
    public sealed class DisplayProblem { public Level Level; public string Kind, Title, Text; }

    /// <summary>Bewertung eines Bildschirms in verständlichen Hinweisen.</summary>
    public static class DisplayAdvice
    {
        public static string Summary(MonitorInfo m)
        {
            var parts = new List<string> { m.Width + " × " + m.Height };
            if (!string.IsNullOrEmpty(m.Connection)) parts.Add(m.Connection);
            if (!string.IsNullOrEmpty(m.Gpu)) parts.Add(m.Gpu);
            if (m.Scale > 0) parts.Add("Skalierung " + m.Scale + " %");
            parts.Add(m.HdrOn ? "HDR an" : m.HdrSupported ? "HDR aus" : "kein HDR");
            return string.Join(" · ", parts);
        }

        public static List<DisplayProblem> Problems(MonitorInfo m)
        {
            var res = new List<DisplayProblem>();
            if (m.OnIgpu)
                res.Add(new DisplayProblem { Level = Level.Bad, Kind = "igpu", Title = "Am Mainboard statt an der Grafikkarte angeschlossen",
                    Text = "Kabel steckt am Mainboard (" + m.Gpu + ") – steck es in die Grafikkarte (" + Display.DedicatedGpu + ")." });
            if (m.HzLow)
                res.Add(new DisplayProblem { Level = m.MaxHz >= 100 ? Level.Warn : Level.Info, Kind = "hz", Title = "Läuft mit " + m.Hz + " Hz statt " + m.MaxHz + " Hz",
                    Text = "Flüssigere Bewegungen beim Spielen und Scrollen. Ohne Bestätigung stellt Corenook nach 15 s zurück." });
            else if (m.MaxHz == 60 && !m.Internal && m.NativeW >= 3840 && m.Connection == "HDMI")
                res.Add(new DisplayProblem { Level = Level.Info, Kind = "cable", Title = "4K nur mit 60 Hz",
                    Text = "Kann dein Monitor mehr? Dann bremst evtl. das Kabel – nimm DisplayPort oder HDMI 2.1." });
            if (m.ResLow)
                res.Add(new DisplayProblem { Level = Level.Warn, Kind = "res", Title = "Auflösung niedriger als möglich (" + m.Width + " × " + m.Height + ")",
                    Text = "Möglich: " + m.NativeW + " × " + m.NativeH + " – schärfer. Zu kleine Schrift? Lieber die Skalierung erhöhen." });
            if (m.HdrSupported && !m.HdrOn)
                res.Add(new DisplayProblem { Level = Level.Info, Kind = "hdr", Title = "HDR ist verfügbar, aber aus",
                    Text = "Für Spiele und Filme einschalten. Wirkt der Desktop dann blass, einfach wieder aus." });
            if (m.Connection == "VGA")
                res.Add(new DisplayProblem { Level = Level.Warn, Kind = "vga", Title = "Analoger VGA-Anschluss",
                    Text = "VGA ist unscharf – nimm HDMI, DisplayPort oder DVI, wenn vorhanden." });
            return res;
        }
    }
}
