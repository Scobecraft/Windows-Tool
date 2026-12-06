using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Corenook.Core;
using Microsoft.Win32;

namespace Corenook.Tools
{
    public class MemResult { public DateTime Time; public bool Ok; public string Text; }

    /// <summary>Windows-Speicherdiagnose (mdsched) starten und Ergebnisse aus dem Ereignisprotokoll lesen.</summary>
    public static class MemTest
    {
        public static string Start()
        {
            if (AppInfo.Fake) return null;
            try { Shell.Start("mdsched.exe"); return null; }
            catch (Exception ex) { return "Die Windows-Speicherdiagnose ließ sich nicht starten: " + ex.Message; }
        }

        public static List<MemResult> Results(out string error)
        {
            error = null;
            if (AppInfo.Fake)
                return new List<MemResult> { new MemResult { Time = DateTime.Now.AddDays(-12).AddHours(-3), Ok = true, Text = "Die Windows-Speicherdiagnose hat keine Fehler gefunden." } };
            try { return Read(); }
            catch (Exception ex) { error = ex.Message; return new List<MemResult>(); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<MemResult> Read()
        {
            var res = new List<MemResult>();
            var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results']]]") { ReverseDirection = true };
            using (var rd = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                for (var ev = rd.ReadEvent(); ev != null && res.Count < 10; ev = rd.ReadEvent())
                    using (ev)
                    {
                        string msg = null; try { msg = ev.FormatDescription(); } catch { }
                        // 1101/1201 = keine Fehler, 1102/1202 = Fehler gefunden
                        bool ok = ev.Id == 1101 || ev.Id == 1201;
                        if (ev.Id != 1101 && ev.Id != 1201 && ev.Id != 1102 && ev.Id != 1202 && msg != null) ok = msg.IndexOf("keine", StringComparison.OrdinalIgnoreCase) >= 0 || msg.IndexOf("no errors", StringComparison.OrdinalIgnoreCase) >= 0;
                        res.Add(new MemResult { Time = ev.TimeCreated ?? DateTime.MinValue, Ok = ok, Text = ok ? "Die Windows-Speicherdiagnose hat keine Fehler gefunden." : "Die Windows-Speicherdiagnose hat Fehler im Arbeitsspeicher gefunden." });
                    }
            return res;
        }
    }

    /// <summary>Testtöne für Lautsprecher (links/rechts) als WAV im Speicher.</summary>
    public static class Tone
    {
        /// <param name="channel">-1 links, 1 rechts, 0 beide</param>
        public static MemoryStream Wav(int channel, double freq = 440, double seconds = 1.2)
        {
            const int rate = 44100; int n = (int)(rate * seconds);
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            int data = n * 4;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + data); w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(data);
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / rate;
                double env = Math.Min(1, Math.Min(t / 0.03, (seconds - t) / 0.08)); // weich ein-/ausblenden, kein Knacken
                short v = (short)(Math.Sin(2 * Math.PI * freq * t) * 0.35 * env * short.MaxValue);
                w.Write(channel <= 0 ? v : (short)0); w.Write(channel >= 0 ? v : (short)0);
            }
            w.Flush(); ms.Position = 0; return ms;
        }
        public static void Play(int channel)
        {
            if (!AppInfo.IsWindows) return;
            try { using (var ms = Wav(channel)) new System.Media.SoundPlayer(ms).Play(); }
            catch (Exception ex) { Log.Write("Testton: " + ex.Message); }
        }
    }

    /// <summary>Mikrofonpegel über die klassische winmm-Aufnahme (ohne Zusatzbibliothek).</summary>
    public sealed class MicMeter : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct WaveFormat { public short Tag, Channels; public int Rate, AvgBytes; public short Align, Bits, Size; }
        [StructLayout(LayoutKind.Sequential)]
        struct WaveHdr { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
        [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int dev, ref WaveFormat f, IntPtr cb, IntPtr inst, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

        const int Bufs = 4, Samples = 2205; // 4 × 50 ms
        IntPtr dev; readonly IntPtr[] hdrs = new IntPtr[Bufs], datas = new IntPtr[Bufs];
        static readonly int HdrSize = Marshal.SizeOf(typeof(WaveHdr));
        static readonly int FlagsOff = (int)Marshal.OffsetOf(typeof(WaveHdr), "Flags"), RecOff = (int)Marshal.OffsetOf(typeof(WaveHdr), "Recorded");
        readonly bool fake; readonly Random rnd = new Random(); double ft;
        public float Level { get; private set; }   // 0..1 (Spitze der letzten 50 ms)

        public static int Devices() { if (AppInfo.Fake) return 1; try { return waveInGetNumDevs(); } catch { return 0; } }

        public MicMeter() { fake = AppInfo.Fake; }

        /// <summary>Aufnahme starten. Gibt null oder eine Fehlermeldung zurück.</summary>
        public string Start()
        {
            if (fake) return null;
            if (Devices() == 0) return "Kein Mikrofon gefunden.";
            var f = new WaveFormat { Tag = 1, Channels = 1, Rate = 44100, Bits = 16, Align = 2, AvgBytes = 88200 };
            int r = waveInOpen(out dev, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0);
            if (r != 0) return r == 4 ? "Das Mikrofon wird gerade von einem anderen Programm exklusiv genutzt." : "Mikrofon konnte nicht geöffnet werden (Fehler " + r + "). Prüfe unter Einstellungen → Datenschutz → Mikrofon, ob Desktop-Apps zugreifen dürfen.";
            for (int i = 0; i < Bufs; i++)
            {
                datas[i] = Marshal.AllocHGlobal(Samples * 2);
                hdrs[i] = Marshal.AllocHGlobal(HdrSize);
                Marshal.StructureToPtr(new WaveHdr { Data = datas[i], Length = Samples * 2 }, hdrs[i], false);
                waveInPrepareHeader(dev, hdrs[i], HdrSize); waveInAddBuffer(dev, hdrs[i], HdrSize);
            }
            waveInStart(dev);
            return null;
        }

        /// <summary>Fertige Puffer auswerten und neu einreihen (regelmäßig vom UI-Timer aufrufen).</summary>
        public void Poll()
        {
            if (fake)
            {
                ft += 0.05; double speech = Math.Max(0, Math.Sin(ft * 2.1)) * Math.Max(0, Math.Sin(ft * 7.3));
                Level = (float)Math.Min(1, 0.02 + speech * 0.7 + rnd.NextDouble() * 0.05); return;
            }
            if (dev == IntPtr.Zero) return;
            float peak = -1;
            for (int i = 0; i < Bufs; i++)
            {
                if ((Marshal.ReadInt32(hdrs[i], FlagsOff) & 1) == 0) continue; // WHDR_DONE
                int rec = Marshal.ReadInt32(hdrs[i], RecOff); int max = 0;
                for (int k = 0; k + 1 < rec; k += 2) { int v = Math.Abs((int)Marshal.ReadInt16(datas[i], k)); if (v > max) max = v; }
                peak = Math.Max(peak, max / 32768f);
                waveInUnprepareHeader(dev, hdrs[i], HdrSize);
                Marshal.StructureToPtr(new WaveHdr { Data = datas[i], Length = Samples * 2 }, hdrs[i], false);
                waveInPrepareHeader(dev, hdrs[i], HdrSize); waveInAddBuffer(dev, hdrs[i], HdrSize);
            }
            if (peak >= 0) Level = peak;
        }

        public void Dispose()
        {
            if (dev == IntPtr.Zero) return;
            try
            {
                waveInReset(dev);
                for (int i = 0; i < Bufs; i++) { waveInUnprepareHeader(dev, hdrs[i], HdrSize); Marshal.FreeHGlobal(hdrs[i]); Marshal.FreeHGlobal(datas[i]); }
                waveInClose(dev);
            }
            catch (Exception ex) { Log.Write("Mikrofon schließen: " + ex.Message); }
            dev = IntPtr.Zero;
        }
    }

    /// <summary>Kameras und Mikrofon-/Kamera-Zugriff in den Windows-Datenschutzeinstellungen.</summary>
    public static class Devices
    {
        public static List<string> Cameras()
        {
            if (AppInfo.Fake) return new List<string> { "Logitech C920 HD Pro Webcam" };
            var res = new List<string>();
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Name, PNPClass, Status FROM Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='Image'"))
                    foreach (var o in s.Get()) { var n = o["Name"] as string; if (!string.IsNullOrEmpty(n) && !res.Contains(n)) res.Add(n); }
            }
            catch (Exception ex) { Log.Write("Kameras: " + ex.Message); }
            return res;
        }
        /// <summary>true, wenn Windows den Zugriff (für Desktop-Apps oder ganz) gesperrt hat.</summary>
        public static bool Blocked(string what)
        {
            if (AppInfo.Fake) return false;
            try
            {
                foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
                    using (var k = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + what))
                    {
                        if (k?.GetValue("Value") as string == "Deny") return true;
                        using (var np = k?.OpenSubKey("NonPackaged")) if (np?.GetValue("Value") as string == "Deny") return true;
                    }
            }
            catch { }
            return false;
        }
    }
}
