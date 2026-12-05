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
                Application.ThreadException += (s, e) => { Log.Write("Fehler: " + e.Exception); CrashReport.Save(e.Exception, false); };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => { Log.Write("Absturz: " + e.ExceptionObject); CrashReport.Save(e.ExceptionObject, true); };

                Settings.Load();
                Tempy.UI.Anim.Enabled = Settings.Current.Animations && Environment.GetEnvironmentVariable("TEMPY_NO_ANIM") != "1";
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
                App.Main = form; BorderlessForm.ScrimHost = form;
                App.Hub.Start();
                form.Shown += (o, e) =>
                {
                    Overlay.Apply();
                    // Nach einem Update zeigen, was neu ist
                    if (lastVersion != "" && Tempy.Online.Updater.Compare(lastVersion, AppInfo.Version) < 0 || args.Contains("--whatsnew"))
                        form.BeginInvoke(new Action(() => form.ShowWhatsNew(Tempy.Online.Updater.NewSince(args.Contains("--whatsnew") ? "0.0" : lastVersion))));
                    Settings.Current.Save();
                    UpdateCheck.Schedule();
                    var crash = CrashReport.Pending;
                    if (crash != null) form.BeginInvoke(new Action(() => OfferCrashReport(form, crash)));
                    if (Environment.GetEnvironmentVariable("TEMPY_CRASH_TEST") == "1")
                    {
                        var t = new System.Windows.Forms.Timer { Interval = 1500 };
                        t.Tick += (o2, e2) => { t.Stop(); throw new InvalidOperationException("Absturztest (TEMPY_CRASH_TEST)"); };
                        t.Start();
                    }
                };
                if (tray) { Overlay.Apply(); Settings.Current.Save(); UpdateCheck.Schedule(); }
                Application.Run(form);
                App.Hub.Dispose();
                Log.Write("--- Tempy beendet ---");
            }
            return 0;
        }

        /// <summary>Nach einem Absturz beim letzten Mal fragen, ob der Bericht an den Entwickler gehen darf.</summary>
        static async void OfferCrashReport(Form owner, string report)
        {
            CrashReport.Clear();
            if (TDialog.Ask(owner, "Tempy ist abgestürzt", "Beim letzten Mal ist in Tempy ein Fehler aufgetreten. Darf Tempy einen Fehlerbericht an den Entwickler schicken? Er enthält nur die technische Fehlermeldung, die Tempy-Version und deine Hardware – keine persönlichen Daten.", "Bericht senden", "Nicht senden") != DialogResult.OK) return;
            try
            {
                var f = new Tempy.Online.FeedbackForm { Category = "Absturz", Subject = FirstLine(report), Message = report.Length > 9000 ? report.Substring(0, 9000) + "\n…" : report };
                await Tempy.Online.Feedback.SendAsync(f, CancellationToken.None);
                Log.Write("Absturzbericht gesendet");
                if (App.Main != null) App.Main.Notify("Danke!", "Der Fehlerbericht wurde gesendet.", null);
            }
            catch (Exception ex) { Log.Write("Absturzbericht senden: " + ex.Message); }
        }
        static string FirstLine(string report)
        {
            // Die Zeile mit der Ausnahme (z. B. „System.NullReferenceException: …“) als Betreff
            var line = report.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains("Exception")) ?? "Absturz";
            return line.Length > 150 ? line.Substring(0, 150) : line;
        }
    }
}
