using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Corenook.Info
{
    /// <summary>Eintrag der eingebauten Datenbank. Leistungswerte sind grobe Richtwerte (GPU: RTX 4090 = 100, CPU: Ryzen 9 9950X = 100).</summary>
    public sealed class DbEntry
    {
        public PartKind Kind; public string Name, Pattern, Socket = "", Mem = "";
        public DateTime Release; public int MsrpUsd;
        public int Perf;          // GPU: Spieleleistung; CPU: Mehrkern
        public int Single;        // CPU: Einzelkern
        public int Game;          // CPU: Spieleleistung (X3D-Cache berücksichtigt)
        public int Vram, Cores, Threads;
        public double AgeYears => (DateTime.Now - Release).TotalDays / 365.25;
    }

    public static class HardwareDb
    {
        public static readonly List<DbEntry> All = new List<DbEntry>();

        static void G(string name, string date, int usd, int perf, int vram)
        {
            All.Add(new DbEntry { Kind = PartKind.Gpu, Name = name, Pattern = Norm(name), Release = DateTime.ParseExact(date, "yyyy-MM", CultureInfo.InvariantCulture), MsrpUsd = usd, Perf = perf, Vram = vram });
        }
        static void C(string name, string date, int usd, int single, int multi, int cores, int threads, string socket, string mem, int gameBonus = 0)
        {
            All.Add(new DbEntry
            {
                Kind = PartKind.Cpu, Name = name, Pattern = Norm(name), Release = DateTime.ParseExact(date, "yyyy-MM", CultureInfo.InvariantCulture), MsrpUsd = usd,
                Single = single, Perf = multi, Game = Math.Min(115, single + gameBonus), Cores = cores, Threads = threads, Socket = socket, Mem = mem
            });
        }

        static HardwareDb()
        {
            // ---------- NVIDIA ----------
            G("GeForce GTX 1050 Ti", "2016-10", 139, 9, 4); G("GeForce GTX 1060", "2016-07", 249, 14, 6); G("GeForce GTX 1070", "2016-06", 379, 19, 8);
            G("GeForce GTX 1070 Ti", "2017-11", 449, 21, 8); G("GeForce GTX 1080", "2016-05", 599, 22, 8); G("GeForce GTX 1080 Ti", "2017-03", 699, 28, 11);
            G("GeForce GTX 1650", "2019-04", 149, 10, 4); G("GeForce GTX 1650 SUPER", "2019-11", 159, 13, 4); G("GeForce GTX 1660", "2019-03", 219, 15, 6);
            G("GeForce GTX 1660 SUPER", "2019-10", 229, 17, 6); G("GeForce GTX 1660 Ti", "2019-02", 279, 17, 6);
            G("GeForce RTX 2060", "2019-01", 349, 21, 6); G("GeForce RTX 2060 SUPER", "2019-07", 399, 24, 8); G("GeForce RTX 2070", "2018-10", 499, 25, 8);
            G("GeForce RTX 2070 SUPER", "2019-07", 499, 28, 8); G("GeForce RTX 2080", "2018-09", 699, 31, 8); G("GeForce RTX 2080 SUPER", "2019-07", 699, 33, 8);
            G("GeForce RTX 2080 Ti", "2018-09", 999, 38, 11);
            G("GeForce RTX 3050", "2022-01", 249, 18, 8); G("GeForce RTX 3060", "2021-02", 329, 25, 12); G("GeForce RTX 3060 Ti", "2020-12", 399, 32, 8);
            G("GeForce RTX 3070", "2020-10", 499, 37, 8); G("GeForce RTX 3070 Ti", "2021-06", 599, 39, 8); G("GeForce RTX 3080", "2020-09", 699, 46, 10);
            G("GeForce RTX 3080 Ti", "2021-06", 1199, 51, 12); G("GeForce RTX 3090", "2020-09", 1499, 53, 24); G("GeForce RTX 3090 Ti", "2022-03", 1999, 58, 24);
            G("GeForce RTX 4060", "2023-06", 299, 29, 8); G("GeForce RTX 4060 Ti", "2023-05", 399, 35, 8); G("GeForce RTX 4070", "2023-04", 599, 46, 12);
            G("GeForce RTX 4070 SUPER", "2024-01", 599, 53, 12); G("GeForce RTX 4070 Ti", "2023-01", 799, 57, 12); G("GeForce RTX 4070 Ti SUPER", "2024-01", 799, 62, 16);
            G("GeForce RTX 4080", "2022-11", 1199, 75, 16); G("GeForce RTX 4080 SUPER", "2024-01", 999, 76, 16); G("GeForce RTX 4090", "2022-10", 1599, 100, 24);
            G("GeForce RTX 5060", "2025-05", 299, 35, 8); G("GeForce RTX 5060 Ti", "2025-04", 429, 42, 16); G("GeForce RTX 5070", "2025-03", 549, 56, 12);
            G("GeForce RTX 5070 Ti", "2025-02", 749, 70, 16); G("GeForce RTX 5080", "2025-01", 999, 82, 16); G("GeForce RTX 5090", "2025-01", 1999, 128, 32);
            // ---------- AMD ----------
            G("Radeon RX 570", "2017-04", 169, 12, 8); G("Radeon RX 580", "2017-04", 229, 14, 8); G("Radeon RX 5500 XT", "2019-12", 169, 15, 8);
            G("Radeon RX 5600 XT", "2020-01", 279, 22, 6); G("Radeon RX 5700", "2019-07", 349, 25, 8); G("Radeon RX 5700 XT", "2019-07", 399, 28, 8);
            G("Radeon RX 6500 XT", "2022-01", 199, 11, 4); G("Radeon RX 6600", "2021-10", 329, 24, 8); G("Radeon RX 6600 XT", "2021-08", 379, 28, 8);
            G("Radeon RX 6650 XT", "2022-05", 399, 30, 8); G("Radeon RX 6700 XT", "2021-03", 479, 36, 12); G("Radeon RX 6750 XT", "2022-05", 549, 39, 12);
            G("Radeon RX 6800", "2020-11", 579, 44, 16); G("Radeon RX 6800 XT", "2020-11", 649, 51, 16); G("Radeon RX 6900 XT", "2020-12", 999, 55, 16);
            G("Radeon RX 6950 XT", "2022-05", 1099, 58, 16); G("Radeon RX 7600", "2023-05", 269, 27, 8); G("Radeon RX 7600 XT", "2024-01", 329, 29, 16);
            G("Radeon RX 7700 XT", "2023-09", 449, 42, 12); G("Radeon RX 7800 XT", "2023-09", 499, 50, 16); G("Radeon RX 7900 GRE", "2024-02", 549, 56, 16);
            G("Radeon RX 7900 XT", "2022-12", 899, 66, 20); G("Radeon RX 7900 XTX", "2022-12", 999, 77, 24);
            G("Radeon RX 9060 XT", "2025-06", 349, 40, 16); G("Radeon RX 9070", "2025-03", 549, 62, 16); G("Radeon RX 9070 XT", "2025-03", 599, 69, 16);
            // ---------- Intel Arc ----------
            G("Arc A750", "2022-10", 289, 26, 8); G("Arc A770", "2022-10", 329, 28, 16); G("Arc B570", "2025-01", 219, 29, 10); G("Arc B580", "2024-12", 249, 33, 12);

            // ---------- Intel CPUs ----------
            C("Core i3-8100", "2017-10", 117, 45, 12, 4, 4, "LGA1151", "DDR4"); C("Core i5-8400", "2017-10", 182, 50, 18, 6, 6, "LGA1151", "DDR4");
            C("Core i7-8700K", "2017-10", 359, 57, 25, 6, 12, "LGA1151", "DDR4"); C("Core i5-9600K", "2018-10", 262, 57, 21, 6, 6, "LGA1151", "DDR4");
            C("Core i7-9700K", "2018-10", 374, 60, 27, 8, 8, "LGA1151", "DDR4"); C("Core i9-9900K", "2018-10", 488, 61, 32, 8, 16, "LGA1151", "DDR4");
            C("Core i5-10400", "2020-04", 182, 52, 22, 6, 12, "LGA1200", "DDR4"); C("Core i5-10600K", "2020-05", 262, 58, 26, 6, 12, "LGA1200", "DDR4");
            C("Core i7-10700K", "2020-05", 374, 61, 33, 8, 16, "LGA1200", "DDR4"); C("Core i9-10900K", "2020-05", 488, 63, 40, 10, 20, "LGA1200", "DDR4");
            C("Core i5-11400", "2021-03", 182, 62, 27, 6, 12, "LGA1200", "DDR4"); C("Core i5-11600K", "2021-03", 262, 68, 30, 6, 12, "LGA1200", "DDR4");
            C("Core i7-11700K", "2021-03", 399, 70, 38, 8, 16, "LGA1200", "DDR4"); C("Core i9-11900K", "2021-03", 539, 72, 39, 8, 16, "LGA1200", "DDR4");
            C("Core i3-12100", "2022-01", 122, 71, 20, 4, 8, "LGA1700", "DDR4/DDR5"); C("Core i5-12400", "2022-01", 192, 73, 32, 6, 12, "LGA1700", "DDR4/DDR5");
            C("Core i5-12600K", "2021-11", 289, 79, 46, 10, 16, "LGA1700", "DDR4/DDR5"); C("Core i7-12700K", "2021-11", 409, 82, 59, 12, 20, "LGA1700", "DDR4/DDR5");
            C("Core i9-12900K", "2021-11", 589, 85, 66, 16, 24, "LGA1700", "DDR4/DDR5"); C("Core i5-13400", "2023-01", 221, 75, 42, 10, 16, "LGA1700", "DDR4/DDR5");
            C("Core i5-13600K", "2022-10", 319, 86, 64, 14, 20, "LGA1700", "DDR4/DDR5"); C("Core i7-13700K", "2022-10", 409, 89, 80, 16, 24, "LGA1700", "DDR4/DDR5");
            C("Core i9-13900K", "2022-10", 589, 94, 92, 24, 32, "LGA1700", "DDR4/DDR5"); C("Core i5-14400", "2024-01", 221, 77, 44, 10, 16, "LGA1700", "DDR4/DDR5");
            C("Core i5-14600K", "2023-10", 319, 88, 67, 14, 20, "LGA1700", "DDR4/DDR5"); C("Core i7-14700K", "2023-10", 409, 92, 88, 20, 28, "LGA1700", "DDR4/DDR5");
            C("Core i9-14900K", "2023-10", 589, 96, 95, 24, 32, "LGA1700", "DDR4/DDR5");
            C("Core Ultra 5 245K", "2024-10", 309, 90, 70, 14, 14, "LGA1851", "DDR5", -6); C("Core Ultra 7 265K", "2024-10", 394, 94, 90, 20, 20, "LGA1851", "DDR5", -6);
            C("Core Ultra 9 285K", "2024-10", 589, 97, 100, 24, 24, "LGA1851", "DDR5", -6);
            // ---------- AMD CPUs ----------
            C("Ryzen 5 1600", "2017-04", 219, 40, 18, 6, 12, "AM4", "DDR4"); C("Ryzen 7 1700", "2017-03", 329, 40, 23, 8, 16, "AM4", "DDR4");
            C("Ryzen 5 2600", "2018-04", 199, 44, 20, 6, 12, "AM4", "DDR4"); C("Ryzen 7 2700X", "2018-04", 329, 47, 27, 8, 16, "AM4", "DDR4");
            C("Ryzen 5 3600", "2019-07", 199, 52, 25, 6, 12, "AM4", "DDR4"); C("Ryzen 7 3700X", "2019-07", 329, 54, 33, 8, 16, "AM4", "DDR4");
            C("Ryzen 9 3900X", "2019-07", 499, 56, 47, 12, 24, "AM4", "DDR4"); C("Ryzen 5 5600", "2022-04", 199, 64, 30, 6, 12, "AM4", "DDR4");
            C("Ryzen 5 5600X", "2020-11", 299, 66, 31, 6, 12, "AM4", "DDR4"); C("Ryzen 7 5700X", "2022-04", 299, 64, 39, 8, 16, "AM4", "DDR4");
            C("Ryzen 7 5700X3D", "2024-01", 249, 60, 37, 8, 16, "AM4", "DDR4", 14); C("Ryzen 7 5800X", "2020-11", 449, 67, 41, 8, 16, "AM4", "DDR4");
            C("Ryzen 7 5800X3D", "2022-04", 449, 62, 38, 8, 16, "AM4", "DDR4", 15); C("Ryzen 9 5900X", "2020-11", 549, 68, 56, 12, 24, "AM4", "DDR4");
            C("Ryzen 9 5950X", "2020-11", 799, 69, 68, 16, 32, "AM4", "DDR4");
            C("Ryzen 5 7600", "2023-01", 229, 82, 42, 6, 12, "AM5", "DDR5"); C("Ryzen 5 7600X", "2022-09", 299, 85, 44, 6, 12, "AM5", "DDR5");
            C("Ryzen 7 7700", "2023-01", 329, 83, 55, 8, 16, "AM5", "DDR5"); C("Ryzen 7 7700X", "2022-09", 399, 86, 57, 8, 16, "AM5", "DDR5");
            C("Ryzen 7 7800X3D", "2023-04", 449, 78, 52, 8, 16, "AM5", "DDR5", 20); C("Ryzen 9 7900X", "2022-09", 549, 88, 76, 12, 24, "AM5", "DDR5");
            C("Ryzen 9 7950X", "2022-09", 699, 89, 95, 16, 32, "AM5", "DDR5"); C("Ryzen 9 7950X3D", "2023-02", 699, 88, 92, 16, 32, "AM5", "DDR5", 14);
            C("Ryzen 5 9600X", "2024-08", 279, 95, 47, 6, 12, "AM5", "DDR5"); C("Ryzen 7 9700X", "2024-08", 359, 96, 60, 8, 16, "AM5", "DDR5");
            C("Ryzen 7 9800X3D", "2024-11", 479, 90, 62, 8, 16, "AM5", "DDR5", 22); C("Ryzen 9 9900X", "2024-08", 499, 98, 82, 12, 24, "AM5", "DDR5");
            C("Ryzen 9 9950X", "2024-08", 649, 100, 100, 16, 32, "AM5", "DDR5"); C("Ryzen 9 9950X3D", "2025-03", 699, 99, 100, 16, 32, "AM5", "DDR5", 16);
        }

        public static string Norm(string s)
        {
            s = (s ?? "").ToUpperInvariant();
            foreach (var w in new[] { "NVIDIA", "GEFORCE", "AMD", "RADEON", "INTEL", "(R)", "(TM)", "CORE", "LAPTOP GPU", "GRAPHICS" }) s = s.Replace(w, " ");
            s = Regex.Replace(s, @"[^A-Z0-9]+", " ");
            return " " + Regex.Replace(s, @"\s+", " ").Trim() + " ";
        }

        /// <summary>Längster passender Name gewinnt (z. B. „RTX 4070 Ti SUPER“ vor „RTX 4070“).</summary>
        public static DbEntry Match(Part p)
        {
            if (p.Kind != PartKind.Cpu && p.Kind != PartKind.Gpu) return null;
            var n = Norm(p.Name);
            var k = p.Kind;
            // „KF“/„F“-Varianten (ohne Grafik) auf das Grundmodell abbilden
            n = Regex.Replace(n, @"(\d{4,5})(KF|KS|F)\b", m => m.Groups[1].Value + (m.Groups[2].Value.StartsWith("K") ? "K" : ""));
            return All.Where(e => e.Kind == k && n.Contains(e.Pattern)).OrderByDescending(e => e.Pattern.Length).FirstOrDefault();
        }

        public static double UsdToEur = 0.92;
        /// <summary>Grobe Umrechnung der US-UVP (ohne Steuer) in einen deutschen Ladenpreis mit MwSt.</summary>
        public static double LaunchEur(DbEntry e) => Math.Round(e.MsrpUsd * UsdToEur * 1.19 / 10) * 10;

        /// <summary>Geschätzter Gebrauchtwert heute (Richtwert): Wertverlust je Jahr, mit Untergrenze.</summary>
        public static double UsedValueEur(PartKind kind, double launchEur, double ageYears)
        {
            double perYear = kind == PartKind.Gpu ? 0.78 : kind == PartKind.Cpu ? 0.75 : kind == PartKind.Board ? 0.72 : 0.7;
            double v = launchEur * 0.85 * Math.Pow(perYear, Math.Max(0, ageYears));
            return Math.Max(launchEur * 0.06, Math.Round(v / 5) * 5);
        }

        public static string GeizhalsUrl(string q) => "https://geizhals.de/?fs=" + Uri.EscapeDataString(q);
        public static string IdealoUrl(string q) => "https://www.idealo.de/preisvergleich/MainSearchProductCategory.html?q=" + Uri.EscapeDataString(q);
        public static string EbaySoldUrl(string q) => "https://www.ebay.de/sch/i.html?_nkw=" + Uri.EscapeDataString(q) + "&LH_Sold=1&LH_Complete=1";
    }
}
