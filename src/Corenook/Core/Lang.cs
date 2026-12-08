using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace Corenook.Core
{
    /// <summary>
    /// Sprache der Oberfläche. Die App ist auf Deutsch geschrieben; für Englisch übersetzt diese Klasse
    /// beim Zeichnen: erst der ganze Text (exakt), sonst bekannte Textbausteine darin (z. B. bei „3 Punkte brauchen …“).
    /// </summary>
    public static class Lang
    {
        public static bool En { get; private set; }
        static readonly Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly HashSet<string> outs = new HashSet<string>(StringComparer.Ordinal);
        static readonly ConcurrentDictionary<string, string> cache = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        sealed class Node { public Dictionary<char, Node> Next; public string Key; }
        static readonly Node root = new Node();

        /// <summary>Beim Start aufrufen ("de" oder "en").</summary>
        public static void Init(string code)
        {
            En = string.Equals(code, "en", StringComparison.OrdinalIgnoreCase);
            if (!En) return;
            try { Load(); }
            catch { En = false; }
        }

        /// <summary>Sprache der Windows-Oberfläche, falls noch nichts eingestellt ist.</summary>
        public static string SystemDefault()
        {
            try { return System.Globalization.CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en"; } catch { return "de"; }
        }

        static void Load()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("en.tsv"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                for (string line; (line = r.ReadLine()) != null;)
                {
                    int t = line.IndexOf('\t');
                    if (t <= 0 || line.StartsWith("#")) continue;
                    var rest = line.Substring(t + 1);
                    int t2 = rest.IndexOf('\t');
                    bool exactOnly = t2 >= 0 && rest.Substring(t2 + 1).Trim() == "x";
                    if (t2 >= 0) rest = rest.Substring(0, t2);
                    var de = Unesc(line.Substring(0, t)); var en = Unesc(rest);
                    if (de.Length == 0 || de == en) continue;
                    map[de] = en;
                    if (en.Trim().Length > 0) { outs.Add(en); foreach (var p in en.Split('\n')) outs.Add(p); }
                    if (!exactOnly && de.Trim().Length >= 3) Add(de);
                }
        }

        static void Add(string key)
        {
            var n = root;
            foreach (var c in key)
            {
                if (n.Next == null) n.Next = new Dictionary<char, Node>();
                if (!n.Next.TryGetValue(c, out var nx)) n.Next[c] = nx = new Node();
                n = nx;
            }
            n.Key = key;
        }

        static string Unesc(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[++i];
                    sb.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        /// <summary>Text in die eingestellte Sprache übersetzen (Deutsch: unverändert).</summary>
        public static string Tr(string s)
        {
            if (!En || string.IsNullOrEmpty(s)) return s;
            if (cache.TryGetValue(s, out var r)) return r;
            r = Translate(s);
            if (missLog != null && (r.IndexOfAny(Umlaute) >= 0 || (object)r == (object)s && !outs.Contains(s))) try { File.AppendAllText(missLog, r.Replace("\n", "\\n") + "\n"); } catch { }
            if (cache.Count > 40000) cache.Clear();
            cache[s] = r;
            return r;
        }

        // Nur zur Pflege der Übersetzung: CORENOOK_LANG_MISSING=datei schreibt Texte mit, die nicht (vollständig) übersetzt wurden.
        static readonly string missLog = Environment.GetEnvironmentVariable("CORENOOK_LANG_MISSING");
        static readonly char[] Umlaute = { 'ä', 'ö', 'ü', 'Ä', 'Ö', 'Ü', 'ß' };
        /// <summary>Längster bekannter Baustein ab Position i (nur an Wortgrenzen).</summary>
        static string Longest(string s, int i)
        {
            if (!(i == 0 || !Letter(s[i - 1]) || !Letter(s[i]))) return null;
            string hit = null; var n = root;
            for (int j = i; j < s.Length; j++)
            {
                if (n.Next == null || !n.Next.TryGetValue(s[j], out var nx)) break;
                n = nx;
                if (n.Key != null && (j + 1 == s.Length || !Letter(s[j]) || !Letter(s[j + 1]))) hit = n.Key;
            }
            return hit;
        }
        static bool Letter(char c) => char.IsLetterOrDigit(c);

        static string Translate(string s)
        {
            if (map.TryGetValue(s, out var v)) return v;
            if (outs.Contains(s)) return s;
            // führende/folgende Leerzeichen erhalten
            var t = s.Trim();
            if (t.Length != s.Length && t.Length > 0 && map.TryGetValue(t, out v)) return s.Substring(0, s.IndexOf(t[0])) + v + s.Substring(s.IndexOf(t[0]) + t.Length);
            if (s.IndexOf(":\\", StringComparison.Ordinal) >= 0) return s; // Pfade nicht anfassen
            // Bausteine ersetzen (längster Treffer zuerst, nur an Wortgrenzen)
            StringBuilder sb = null; int last = 0;
            for (int i = 0; i < s.Length;)
            {
                string hit = Longest(s, i);
                // Beginnt der Treffer mit einem Leerzeichen, könnte ab dem nächsten Zeichen ein längerer Satz passen
                if (hit != null && char.IsWhiteSpace(s[i]) && i + 1 < s.Length)
                {
                    var h2 = Longest(s, i + 1);
                    if (h2 != null && h2.Length >= hit.Length) { i++; hit = h2; }
                }
                if (hit != null)
                {
                    if (sb == null) sb = new StringBuilder(s.Length + 16);
                    sb.Append(s, last, i - last).Append(map[hit]);
                    i += hit.Length; last = i;
                }
                else i++;
            }
            if (sb == null) return s;
            sb.Append(s, last, s.Length - last);
            return sb.ToString();
        }
    }
}
