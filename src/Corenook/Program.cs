using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Recording;
using Corenook.Sensors;
using Corenook.UI;
using Corenook.UI.Pages;

namespace Corenook
{
    static class Program
    {
        /// <summary>Lädt LibreHardwareMonitorLib passend zur Architektur (x64, ARM64, x86) aus lhm\win-…\.</summary>
        static Program()
        {
            try
            {
                var dir = AppDomain.CurrentDomain.BaseDirectory;
                // Ältere Versionen lagen direkt im Programmordner (immer x64) – die würde Windows sonst zuerst laden
                var stale = System.IO.Path.Combine(dir, "LibreHardwareMonitorLib.dll");
                if (System.IO.File.Exists(stale) && System.IO.Directory.Exists(System.IO.Path.Combine(dir, "lhm"))) try { System.IO.File.Delete(stale); } catch { }
                AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
                {
                    if (!e.Name.StartsWith("LibreHardwareMonitorLib", StringComparison.OrdinalIgnoreCase)) return null;
                    var a = Platform.Proc;
                    string rid = a == Platform.Arch.Arm64 ? "win-arm64" : a == Platform.Arch.X86 ? "win-x86" : "win-x64";
                    var f = System.IO.Path.Combine(dir, "lhm", rid, "LibreHardwareMonitorLib.dll");
                    return System.IO.File.Exists(f) ? System.Reflection.Assembly.LoadFrom(f) : null;
                };
            }
            catch { }
        }

        [STAThread]
        static int Main(string[] args)
        {
            // Unter Linux/macOS liest Corenook echte Werte über eigene Quellen; --demo zeigt Beispieldaten
            bool demo = args.Contains("--demo");
            bool tray = args.Contains("--tray");

            using (var mutex = new Mutex(true, demo ? "Local\\Corenook.Demo" : "Local\\Corenook.Single", out bool first))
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
                AppDomain.CurrentDomain.UnhandledException += (s, e) => { App.Hub?.EmergencyRelease(); Log.Write("Absturz: " + e.ExceptionObject); CrashReport.Save(e.ExceptionObject, true); };

                if (!demo) Legacy.MigrateData();
                Settings.Load();
                var lang = Environment.GetEnvironmentVariable("CORENOOK_LANG");
                if (string.IsNullOrEmpty(lang)) lang = Settings.Current.Language;
                if (string.IsNullOrEmpty(lang)) lang = Settings.Current.IntroSeen ? "de" : Lang.SystemDefault();
                Lang.Init(lang);
                Corenook.UI.Anim.Enabled = Settings.Current.Animations && Environment.GetEnvironmentVariable("CORENOOK_NO_ANIM") != "1";
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = Math.Max(1f, g.DpiX / 96f);
                var scaleEnv = Environment.GetEnvironmentVariable("CORENOOK_SCALE");
                if (float.TryParse(scaleEnv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sc)) Theme.Scale = sc;

                Log.Write("--- Corenook " + AppInfo.Version + " gestartet" + (demo ? " (Demo)" : "") + (Native.IsAdmin() ? ", Administrator" : "") + " ---");
                if (!demo) System.Threading.Tasks.Task.Run(() => Legacy.MigrateAutostart());

                // SynchronizationContext für den Sensor-Thread bereitstellen
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                Theme.Dark = Settings.Current.Dark; Theme.PaletteIndex = Math.Max(0, Math.Min(Theme.Palettes.Length - 1, Settings.Current.Palette)); Theme.AccentOverride = Settings.Current.AccentColor;
                Corenook.SystemTools.Drivers.Demo = demo; Corenook.SystemTools.Startup.Demo = demo; Corenook.SystemTools.NetScan.Demo = demo; Corenook.SystemTools.EventLogs.Demo = demo; Corenook.SystemTools.SpeedTest.Demo = demo && Environment.GetEnvironmentVariable("CORENOOK_REAL_SPEEDTEST") != "1";
                Corenook.Privacy.Tweaks.Demo = demo; AppInfo.Demo = demo;
                Corenook.SystemTools.Disks.Demo = demo; Corenook.SystemTools.Cleaner.Demo = demo && Environment.GetEnvironmentVariable("CORENOOK_REAL_CLEAN") != "1";
                Corenook.Bench.DiskBench.Demo = demo && Environment.GetEnvironmentVariable("CORENOOK_REAL_DISKBENCH") != "1";
                Corenook.Online.Server.DemoServer = demo && Environment.GetEnvironmentVariable("CORENOOK_REAL_SERVER") != "1";
                App.Hub = new SensorHub(demo);
                App.Procs = new ProcessMonitor(demo);
                App.Recorder = new Recorder { Procs = App.Procs };
                Corenook.Bench.App2.Hub = App.Hub; Corenook.Bench.App2.Recorder = App.Recorder;
                App.Bench = new Corenook.Bench.BenchmarkRunner();
                var lastVersion = Settings.Current.LastVersion;
                if (demo && args.Contains("--seed")) Recorder.SeedDemo(App.Hub);

                var form = new MainForm(tray);
                App.Main = form; BorderlessForm.ScrimHost = form;
                // Demo: bestimmte Seite direkt öffnen (für Screenshots), z. B. --page=Disks
                var pageArg = args.FirstOrDefault(x => x.StartsWith("--page="));
                if ((demo || !AppInfo.IsWindows) && pageArg != null && Enum.TryParse<Nav>(pageArg.Substring(7), true, out var startNav)) form.Shown += (o, e) => form.BeginInvoke(new Action(() => form.ShowPage(startNav)));
                App.Hub.Start();
                // Gespeicherte Lüfterkurve wieder aktivieren – nach einem Absturz zur Sicherheit nicht
                if (Settings.Current.FanProfile > 0)
                {
                    if (CrashReport.Pending == null) Corenook.Sensors.FanSetup.Apply(App.Hub, (Corenook.Sensors.FanProfile)Settings.Current.FanProfile);
                    else { Log.Write("Lüfterkurve nach Absturz nicht aktiviert"); Settings.Current.FanProfile = 0; }
                }
                form.Shown += (o, e) =>
                {
                    Overlay.Apply();
                    // Nach einem Update zeigen, was neu ist
                    if (lastVersion != "" && Corenook.Online.Updater.Compare(lastVersion, AppInfo.Version) < 0 || args.Contains("--whatsnew"))
                        form.BeginInvoke(new Action(() => form.ShowWhatsNew(Corenook.Online.Updater.NewSince(args.Contains("--whatsnew") ? "0.0" : lastVersion))));
                    Settings.Current.Save();
                    UpdateCheck.Schedule(); PrivacyWatch.Schedule();
                    var crash = CrashReport.Pending;
                    if (crash != null) form.BeginInvoke(new Action(() => OfferCrashReport(form, crash)));
                    if (Environment.GetEnvironmentVariable("CORENOOK_CRASH_TEST") == "1")
                    {
                        var t = new System.Windows.Forms.Timer { Interval = 1500 };
                        t.Tick += (o2, e2) => { t.Stop(); throw new InvalidOperationException("Absturztest (CORENOOK_CRASH_TEST)"); };
                        t.Start();
                    }
                };
                if (tray) { Overlay.Apply(); Settings.Current.Save(); UpdateCheck.Schedule(); PrivacyWatch.Schedule(); }
                Application.Run(form);
                Corenook.Tools.PhoneServer.Current?.Stop();
                App.Hub.Dispose();
                Log.Write("--- Corenook beendet ---");
            }
            return 0;
        }

        /// <summary>Nach einem Absturz beim letzten Mal fragen, ob der Bericht an den Entwickler gehen darf.</summary>
        static async void OfferCrashReport(Form owner, string report)
        {
            CrashReport.Clear();
            if (TDialog.Ask(owner, "Corenook ist abgestürzt", "Beim letzten Mal ist in Corenook ein Fehler aufgetreten. Darf Corenook einen Fehlerbericht an den Entwickler schicken? Er enthält nur die technische Fehlermeldung, die Corenook-Version und deine Hardware – keine persönlichen Daten.", "Bericht senden", "Nicht senden") != DialogResult.OK) return;
            try
            {
                var f = new Corenook.Online.FeedbackForm { Category = "Absturz", Subject = FirstLine(report), Message = report.Length > 9000 ? report.Substring(0, 9000) + "\n…" : report };
                await Corenook.Online.Feedback.SendAsync(f, CancellationToken.None);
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
