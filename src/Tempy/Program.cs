using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Tempy.Core;
using Tempy.Recording;
using Tempy.Sensors;
using Tempy.UI;
using Tempy.UI.Pages;

namespace Tempy
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool demo = args.Contains("--demo") || !AppInfo.IsWindows;
            bool tray = args.Contains("--tray");

            using (var mutex = new Mutex(true, demo ? "Local\\Tempy.Demo" : "Local\\Tempy.Single", out bool first))
            {
                if (!first && args.Contains("--restart"))
                {
                    try { first = mutex.WaitOne(10000); } catch (AbandonedMutexException) { first = true; }
                }
                if (!first)
                {
                    // Schon gestartet: vorhandenes Fenster nach vorne holen
                    if (AppInfo.IsWindows) Native.PostMessage((IntPtr)Native.HWND_BROADCAST, Native.ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log.Write("Fehler: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Absturz: " + e.ExceptionObject);

                Settings.Load();
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = Math.Max(1f, g.DpiX / 96f);
                var scaleEnv = Environment.GetEnvironmentVariable("TEMPY_SCALE");
                if (float.TryParse(scaleEnv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sc)) Theme.Scale = sc;

                Log.Write("--- Tempy " + AppInfo.Version + " gestartet" + (demo ? " (Demo)" : "") + (Native.IsAdmin() ? ", Administrator" : "") + " ---");

                // SynchronizationContext für den Sensor-Thread bereitstellen
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                Theme.Dark = Settings.Current.Dark; Theme.PaletteIndex = Math.Max(0, Math.Min(Theme.Palettes.Length - 1, Settings.Current.Palette)); Theme.AccentOverride = Settings.Current.AccentColor;
                Tempy.SystemTools.Drivers.Demo = demo; Tempy.SystemTools.Startup.Demo = demo; Tempy.SystemTools.NetScan.Demo = demo; Tempy.SystemTools.EventLogs.Demo = demo; Tempy.SystemTools.SpeedTest.Demo = demo && Environment.GetEnvironmentVariable("TEMPY_REAL_SPEEDTEST") != "1";
                Tempy.Privacy.Tweaks.Demo = demo;
                Tempy.SystemTools.Disks.Demo = demo; Tempy.SystemTools.Cleaner.Demo = demo && Environment.GetEnvironmentVariable("TEMPY_REAL_CLEAN") != "1";
                Tempy.Bench.DiskBench.Demo = demo && Environment.GetEnvironmentVariable("TEMPY_REAL_DISKBENCH") != "1";
                Tempy.Online.Server.DemoServer = demo && Environment.GetEnvironmentVariable("TEMPY_REAL_SERVER") != "1";
                App.Hub = new SensorHub(demo);
                App.Procs = new ProcessMonitor(demo);
                App.Recorder = new Recorder { Procs = App.Procs };
                Tempy.Bench.App2.Hub = App.Hub; Tempy.Bench.App2.Recorder = App.Recorder;
                App.Bench = new Tempy.Bench.BenchmarkRunner();
                var lastVersion = Settings.Current.LastVersion;
                if (demo && args.Contains("--seed")) Recorder.SeedDemo(App.Hub);

                var form = new MainForm(tray);
                App.Main = form;
                App.Hub.Start();
                form.Shown += (o, e) =>
                {
                    Overlay.Apply();
                    // Nach einem Update zeigen, was neu ist
                    if (lastVersion != "" && Tempy.Online.Updater.Compare(lastVersion, AppInfo.Version) < 0 || args.Contains("--whatsnew"))
                        form.BeginInvoke(new Action(() => form.ShowWhatsNew(Tempy.Online.Updater.NewSince(args.Contains("--whatsnew") ? "0.0" : lastVersion))));
                    Settings.Current.Save();
                    UpdateCheck.Schedule();
                };
                if (tray) { Overlay.Apply(); Settings.Current.Save(); UpdateCheck.Schedule(); }
                Application.Run(form);
                App.Hub.Dispose();
                Log.Write("--- Tempy beendet ---");
            }
            return 0;
        }
    }
}
