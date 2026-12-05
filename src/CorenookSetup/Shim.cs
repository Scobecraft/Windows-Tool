using System;
using System.Runtime.InteropServices;

// Minimale Gegenstücke zu Corenook.Core, damit Theme.cs und Controls.cs unverändert mitgenutzt werden können.
namespace Corenook.Core
{
    public static class AppInfo
    {
        public const string Name = "Corenook";
        public static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;
    }

    public static class Native
    {
        public const int HWND_BROADCAST = 0xFFFF;
        public const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string msg);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        public static void TryRoundCorners(IntPtr hwnd)
        {
            if (!AppInfo.IsWindows) return;
            try { int pref = 2; DwmSetWindowAttribute(hwnd, 33, ref pref, 4); } catch { }
        }
    }
}
