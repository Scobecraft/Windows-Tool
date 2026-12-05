using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Tempy.UI;

namespace TempySetup
{
    static class Program
    {
        /// <summary>
        /// TempySetup.exe            – Installation mit Oberfläche
        /// TempySetup.exe --update   – Update aus Tempy heraus: beendet Tempy, installiert, startet Tempy neu
        /// TempySetup.exe --uninstall [--silent] – Entfernen (auch über „Apps &amp; Features“)
        /// TempySetup.exe --silent   – Installation ohne Rückfragen
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            bool Has(string a) => args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase) || x.Equals("/" + a.TrimStart('-'), StringComparison.OrdinalIgnoreCase));
            var mode = Has("--uninstall") ? Mode.Uninstall : Has("--update") ? Mode.Update : Mode.Install;
            bool silent = Has("--silent");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = Math.Max(1f, g.DpiX / 96f);
            if (float.TryParse(Environment.GetEnvironmentVariable("TEMPY_SCALE"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sc)) Theme.Scale = sc;
            ApplyTempyLook();

            Installer.Log("--- Setup " + Installer.Version + " (" + mode + (silent ? ", still" : "") + ") ---");
            using (var f = new SetupForm(mode, silent))
            {
                if (silent && mode != Mode.Update) { f.Opacity = 0; f.ShowInTaskbar = false; }
                Application.Run(f);
            }
            Installer.RunPendingCleanup();
            return Environment.ExitCode;
        }

        /// <summary>Übernimmt Modus und Theme aus den Tempy-Einstellungen, damit das Setup genauso aussieht.</summary>
        static void ApplyTempyLook()
        {
            try
            {
                var f = Path.Combine(Installer.DataDir, "settings.ini");
                if (!File.Exists(f)) return;
                foreach (var line in File.ReadAllLines(f))
                {
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim().ToLowerInvariant(), v = line.Substring(i + 1).Trim();
                    if (k == "dark") Theme.Dark = !v.Equals("false", StringComparison.OrdinalIgnoreCase) && v != "0";
                    else if (k == "theme" && int.TryParse(v, out var p) && p >= 0 && p < Theme.Palettes.Length) Theme.PaletteIndex = p;
                    else if (k == "accent" && int.TryParse(v, out var a) && a < Theme.Accents.Length) Theme.AccentOverride = a;
                }
            }
            catch { }
        }
    }
}
