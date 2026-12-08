using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Corenook.Core;
using Microsoft.Win32;

namespace Corenook.Tools
{
    public sealed class SellAccount { public string Name, Hint, Url; }
    public sealed class SellFolder { public string Name, Path; public long Bytes; }

    /// <summary>PC-verkaufen-Assistent: Daten sichern, Konten abmelden, BitLocker-Schlüssel, Zurücksetzen.</summary>
    public static class SellPc
    {
        public static List<SellFolder> Folders()
        {
            if (AppInfo.Fake) return new List<SellFolder>
            {
                new SellFolder { Name = "Bilder", Bytes = 38L << 30 }, new SellFolder { Name = "Dokumente", Bytes = 6L << 30 },
                new SellFolder { Name = "Videos", Bytes = 21L << 30 }, new SellFolder { Name = "Desktop", Bytes = 2L << 30 },
                new SellFolder { Name = "Downloads", Bytes = 14L << 30 }, new SellFolder { Name = "Musik", Bytes = 3L << 30 },
            };
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var list = new List<SellFolder>
            {
                new SellFolder { Name = "Bilder", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) },
                new SellFolder { Name = "Dokumente", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
                new SellFolder { Name = "Videos", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) },
                new SellFolder { Name = "Desktop", Path = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) },
                new SellFolder { Name = "Downloads", Path = System.IO.Path.Combine(home, "Downloads") },
                new SellFolder { Name = "Musik", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) },
            };
            foreach (var f in list) f.Bytes = Size(f.Path, DateTime.Now.AddSeconds(8));
            return list.Where(f => f.Bytes > 0).OrderByDescending(f => f.Bytes).ToList();
        }

        static long Size(string dir, DateTime until)
        {
            long sum = 0;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
            var stack = new Stack<string>(); stack.Push(dir);
            while (stack.Count > 0 && DateTime.Now < until)
            {
                var d = stack.Pop();
                try
                {
                    var di = new DirectoryInfo(d);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0 && d != dir) continue;
                    foreach (var f in di.EnumerateFiles()) try { sum += f.Length; } catch { }
                    foreach (var s in di.EnumerateDirectories()) stack.Push(s.FullName);
                }
                catch { }
            }
            return sum;
        }

        /// <summary>Konten und Lizenzen, von denen man sich vor dem Verkauf abmelden sollte.</summary>
        public static List<SellAccount> Accounts()
        {
            var res = new List<SellAccount>
            {
                new SellAccount { Name = "Microsoft-Konto", Hint = "In Windows abmelden und das Gerät unter account.microsoft.com/devices entfernen.", Url = "https://account.microsoft.com/devices" },
            };
            if (AppInfo.Fake)
            {
                res.Add(Known["steam"]); res.Add(Known["epic"]); res.Add(Known["office"]); res.Add(Known["browser"]);
                return res;
            }
            if (Key(Registry.CurrentUser, @"Software\Valve\Steam")) res.Add(Known["steam"]);
            if (Key(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Epic Games") || Key(Registry.CurrentUser, @"Software\Epic Games")) res.Add(Known["epic"]);
            if (Key(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Blizzard Entertainment") || Directory.Exists(@"C:\Program Files (x86)\Battle.net")) res.Add(Known["bnet"]);
            if (Key(Registry.LocalMachine, @"SOFTWARE\Electronic Arts") || Key(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Electronic Arts")) res.Add(Known["ea"]);
            if (Key(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft")) res.Add(Known["ubi"]);
            if (Key(Registry.LocalMachine, @"SOFTWARE\Microsoft\Office\ClickToRun")) res.Add(Known["office"]);
            if (Key(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Adobe\Adobe Desktop Common") || Key(Registry.LocalMachine, @"SOFTWARE\Adobe\Adobe Desktop Common")) res.Add(Known["adobe"]);
            if (Key(Registry.LocalMachine, @"SOFTWARE\Apple Computer, Inc.\iTunes") || Key(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Apple Computer, Inc.\iTunes")) res.Add(Known["itunes"]);
            res.Add(Known["browser"]);
            return res;
        }

        static readonly Dictionary<string, SellAccount> Known = new Dictionary<string, SellAccount>
        {
            ["steam"] = new SellAccount { Name = "Steam", Hint = "Im Steam-Client abmelden. Unter „Steam Guard“ → „Alle anderen Geräte abmelden“ geht das auch später noch." },
            ["epic"] = new SellAccount { Name = "Epic Games", Hint = "Im Launcher abmelden – gespeicherte Zahlungsdaten bleiben sonst am Gerät angemeldet." },
            ["bnet"] = new SellAccount { Name = "Battle.net", Hint = "In der Battle.net-App abmelden." },
            ["ea"] = new SellAccount { Name = "EA app", Hint = "In der EA app abmelden." },
            ["ubi"] = new SellAccount { Name = "Ubisoft Connect", Hint = "In Ubisoft Connect abmelden." },
            ["office"] = new SellAccount { Name = "Microsoft Office", Hint = "Lizenz freigeben: Unter account.microsoft.com/services das Gerät abmelden, damit die Installation woanders frei wird.", Url = "https://account.microsoft.com/services" },
            ["adobe"] = new SellAccount { Name = "Adobe Creative Cloud", Hint = "In der Creative-Cloud-App abmelden – nur auf 2 Geräten gleichzeitig nutzbar." },
            ["itunes"] = new SellAccount { Name = "iTunes", Hint = "Konto → Autorisierungen → „Diesen Computer deautorisieren“." },
            ["browser"] = new SellAccount { Name = "Browser (Chrome, Edge, Firefox)", Hint = "Synchronisierung prüfen (Passwörter, Lesezeichen), dann abmelden. Beim Zurücksetzen mit „Alles entfernen“ ist danach alles weg." },
        };

        static bool Key(RegistryKey root, string path)
        {
            try { using (var k = root.OpenSubKey(path)) return k != null; } catch { return false; }
        }

        /// <summary>BitLocker-Wiederherstellungsschlüssel des Systemlaufwerks (oder null).</summary>
        public static string BitLockerKey(out bool encrypted)
        {
            encrypted = false;
            if (AppInfo.Fake) { encrypted = true; return "123456-234567-345678-456789-567890-678901-789012-890123"; }
            var sys = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
            var r = Shell.Run("manage-bde.exe", "-protectors -get " + sys, 20000);
            var m = Regex.Match(r.Output ?? "", @"\b\d{6}(-\d{6}){7}\b");
            encrypted = m.Success || Regex.IsMatch(r.Output ?? "", @"\{[0-9A-F-]{36}\}", RegexOptions.IgnoreCase);
            return m.Success ? m.Value : null;
        }
    }
}
