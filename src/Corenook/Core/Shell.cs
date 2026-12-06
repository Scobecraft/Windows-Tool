using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace Corenook.Core
{
    /// <summary>Startet Konsolenprogramme (winget, sfc, netsh, PowerShell …) unsichtbar und liest ihre Ausgabe.</summary>
    public static class Shell
    {
        public sealed class Result
        {
            public int Exit = -1; public string Output = ""; public bool TimedOut, Cancelled; public string Error;
            public bool Ok => Exit == 0 && Error == null && !TimedOut && !Cancelled;
        }

        /// <summary>OEM-Codepage der Konsole (für Umlaute in netsh, sfc …).</summary>
        static Encoding Oem
        {
            get { try { return Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch { return Encoding.Default; } }
        }

        public static Result Run(string exe, string args, int timeoutMs = 120000, Action<string> line = null, CancellationToken ct = default, Encoding enc = null)
        {
            var res = new Result();
            if (!AppInfo.IsWindows) { res.Error = "Nur unter Windows verfügbar"; return res; }
            var sb = new StringBuilder();
            try
            {
                var psi = new ProcessStartInfo(Platform.SystemExe(exe), args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = enc ?? Oem, StandardErrorEncoding = enc ?? Oem,
                };
                using (var p = new Process { StartInfo = psi })
                {
                    DataReceivedEventHandler h = (s, e) =>
                    {
                        if (e.Data == null) return;
                        var t = e.Data.Replace("\0", "").TrimEnd('\r');
                        lock (sb) sb.AppendLine(t);
                        if (line != null && t.Trim().Length > 0) try { line(t); } catch { }
                    };
                    p.OutputDataReceived += h; p.ErrorDataReceived += h;
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    var sw = Stopwatch.StartNew();
                    while (!p.WaitForExit(200))
                    {
                        if (ct.IsCancellationRequested) { res.Cancelled = true; Kill(p); break; }
                        if (sw.ElapsedMilliseconds > timeoutMs) { res.TimedOut = true; Kill(p); break; }
                    }
                    if (!res.Cancelled && !res.TimedOut) { p.WaitForExit(); res.Exit = p.ExitCode; }
                }
            }
            catch (Exception ex) { res.Error = ex.Message; Log.Write("Shell " + exe + ": " + ex.Message); }
            lock (sb) res.Output = sb.ToString();
            return res;
        }

        static void Kill(Process p) { try { p.Kill(); } catch { } }

        /// <summary>PowerShell-Skript ausführen (Ausgabe als UTF-8).</summary>
        public static Result PowerShell(string script, int timeoutMs = 120000, Action<string> line = null, CancellationToken ct = default)
        {
            var full = "$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" + script;
            // Klartext statt -EncodedCommand/-ExecutionPolicy Bypass: verschlüsselte, versteckte PowerShell-Aufrufe
            // sind ein typisches Schadsoftware-Muster und lösen Virenscanner (z. B. Bitdefender) aus.
            // Die Ausführungsrichtlinie gilt nur für Skriptdateien, nicht für -Command.
            return Run("powershell.exe", "-NoProfile -NonInteractive -Command " + Arg(full), timeoutMs, line, ct, new UTF8Encoding(false));
        }

        /// <summary>Ein Argument nach den Windows-Regeln (CommandLineToArgvW) in Anführungszeichen setzen.</summary>
        public static string Arg(string s)
        {
            var sb = new StringBuilder("\"");
            int bs = 0;
            foreach (char c in s)
            {
                if (c == '\\') { bs++; continue; }
                if (c == '"') { sb.Append('\\', bs * 2 + 1); sb.Append('"'); }
                else { sb.Append('\\', bs); sb.Append(c); }
                bs = 0;
            }
            sb.Append('\\', bs * 2).Append('"');
            return sb.ToString();
        }

        /// <summary>Text für PowerShell in einfache Anführungszeichen setzen.</summary>
        public static string Q(string s) => "'" + (s ?? "").Replace("'", "''") + "'";

        /// <summary>Programm sichtbar/mit Shell öffnen (z. B. mdsched, rstrui).</summary>
        public static bool Start(string exe, string args = "")
        {
            try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }); return true; }
            catch (Exception ex) { Log.Write("Start " + exe + ": " + ex.Message); return false; }
        }

        public static string Size(long b) => b < 0 ? "–" : b >= 1_000_000_000_000 ? (b / 1e12).ToString("0.0", AppInfo.De) + " TB" : b >= 1_000_000_000 ? (b / 1e9).ToString("0.0", AppInfo.De) + " GB" : b >= 1_000_000 ? (b / 1e6).ToString("0", AppInfo.De) + " MB" : b >= 1000 ? (b / 1000).ToString("0", AppInfo.De) + " KB" : b + " B";
    }
}
