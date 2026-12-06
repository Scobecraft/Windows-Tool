using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Corenook.Tools
{
    /// <summary>
    /// Kleiner QR-Code-Erzeuger (Byte-Modus, Fehlerkorrektur M, Version 1–10) für kurze Adressen.
    /// Nach dem Verfahren aus ISO/IEC 18004.
    /// </summary>
    public sealed class Qr
    {
        public readonly int Size;
        readonly bool[,] mod, fn;   // [y, x]
        public bool this[int x, int y] => mod[y, x];

        static readonly int[] EccPerBlock = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        static readonly int[] Blocks = { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };

        public static Qr Encode(string text)
        {
            var data = Encoding.UTF8.GetBytes(text);
            for (int v = 1; v <= 10; v++)
            {
                int cap = DataCodewords(v) * 8, cc = v < 10 ? 8 : 16;
                if (4 + cc + data.Length * 8 <= cap) return new Qr(v, data);
            }
            throw new ArgumentException("Text zu lang für den QR-Code");
        }

        static int RawModules(int v)
        {
            int r = (16 * v + 128) * v + 64;
            if (v >= 2) { int na = v / 7 + 2; r -= (25 * na - 10) * na - 55; if (v >= 7) r -= 36; }
            return r;
        }
        static int DataCodewords(int v) => RawModules(v) / 8 - EccPerBlock[v] * Blocks[v];

        Qr(int ver, byte[] data)
        {
            Size = ver * 4 + 17; mod = new bool[Size, Size]; fn = new bool[Size, Size];
            // Bitstrom
            var bits = new List<bool>();
            void Add(int val, int len) { for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0); }
            Add(4, 4); Add(data.Length, ver < 10 ? 8 : 16);
            foreach (var b in data) Add(b, 8);
            int cap = DataCodewords(ver) * 8;
            Add(0, Math.Min(4, cap - bits.Count));
            Add(0, (8 - bits.Count % 8) % 8);
            for (int pad = 0xEC; bits.Count < cap; pad ^= 0xEC ^ 0x11) Add(pad, 8);
            var dataCw = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) dataCw[i >> 3] |= (byte)(1 << (7 - (i & 7)));

            DrawFunctionPatterns(ver);
            DrawCodewords(Interleave(ver, dataCw));
            int best = 0; long minPen = long.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                ApplyMask(m); DrawFormat(m);
                long p = Penalty(); if (p < minPen) { minPen = p; best = m; }
                ApplyMask(m);
            }
            ApplyMask(best); DrawFormat(best);
        }

        void Set(int x, int y, bool dark) { mod[y, x] = dark; fn[y, x] = true; }

        void DrawFunctionPatterns(int ver)
        {
            for (int i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            Finder(3, 3); Finder(Size - 4, 3); Finder(3, Size - 4);
            var pos = AlignPositions(ver); int n = pos.Count;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if (i == 0 && j == 0 || i == 0 && j == n - 1 || i == n - 1 && j == 0) continue;
                    for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) Set(pos[i] + dx, pos[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            DrawFormat(0);
            if (ver >= 7)
            {
                int rem = ver; for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = ver << 12 | rem;
                for (int i = 0; i < 18; i++) { bool b = ((bits >> i) & 1) != 0; int a = Size - 11 + i % 3, c = i / 3; Set(a, c, b); Set(c, a, b); }
            }
        }
        void Finder(int x, int y)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy)), xx = x + dx, yy = y + dy;
                    if (xx >= 0 && xx < Size && yy >= 0 && yy < Size) Set(xx, yy, d != 2 && d != 4);
                }
        }
        List<int> AlignPositions(int ver)
        {
            if (ver == 1) return new List<int>();
            int na = ver / 7 + 2, step = (ver * 4 + na * 2 + 1) / (na * 2 - 2) * 2;
            var r = new List<int> { 6 };
            for (int p = Size - 7; r.Count < na; p -= step) r.Insert(1, p);
            return r;
        }
        void DrawFormat(int mask)
        {
            int data = 0 << 3 | mask; // Fehlerkorrektur M = 00
            int rem = data; for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;
            bool B(int i) => ((bits >> i) & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(8, i, B(i));
            Set(8, 7, B(6)); Set(8, 8, B(7)); Set(7, 8, B(8));
            for (int i = 9; i < 15; i++) Set(14 - i, 8, B(i));
            for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, B(i));
            for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, B(i));
            Set(8, Size - 8, true);
        }

        static int Mul(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; }
            return z;
        }
        static byte[] Divisor(int deg)
        {
            var r = new byte[deg]; r[deg - 1] = 1; int root = 1;
            for (int i = 0; i < deg; i++)
            {
                for (int j = 0; j < deg; j++) { r[j] = (byte)Mul(r[j], root); if (j + 1 < deg) r[j] ^= r[j + 1]; }
                root = Mul(root, 2);
            }
            return r;
        }
        static byte[] Remainder(byte[] data, byte[] div)
        {
            var r = new byte[div.Length];
            foreach (var b in data)
            {
                int f = b ^ r[0];
                Array.Copy(r, 1, r, 0, r.Length - 1); r[r.Length - 1] = 0;
                for (int i = 0; i < r.Length; i++) r[i] ^= (byte)Mul(div[i], f);
            }
            return r;
        }
        static byte[] Interleave(int ver, byte[] data)
        {
            int nb = Blocks[ver], ecc = EccPerBlock[ver], raw = RawModules(ver) / 8;
            int nShort = nb - raw % nb, shortLen = raw / nb;
            var blocks = new List<byte[]>(); var div = Divisor(ecc);
            for (int i = 0, k = 0; i < nb; i++)
            {
                int len = shortLen - ecc + (i < nShort ? 0 : 1);
                var dat = data.Skip(k).Take(len).ToArray(); k += len;
                var e = Remainder(dat, div);
                var blk = new List<byte>(dat); if (i < nShort) blk.Add(0); blk.AddRange(e);
                blocks.Add(blk.ToArray());
            }
            var res = new List<byte>();
            for (int i = 0; i < blocks[0].Length; i++)
                for (int j = 0; j < blocks.Count; j++)
                    if (i != shortLen - ecc || j >= nShort) res.Add(blocks[j][i]);
            return res.ToArray();
        }
        void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j; bool up = ((right + 1) & 2) == 0; int y = up ? Size - 1 - vert : vert;
                        if (!fn[y, x] && i < data.Length * 8) { mod[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0; i++; }
                    }
            }
        }
        void ApplyMask(int m)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (fn[y, x]) continue;
                    bool inv;
                    switch (m)
                    {
                        case 0: inv = (x + y) % 2 == 0; break;
                        case 1: inv = y % 2 == 0; break;
                        case 2: inv = x % 3 == 0; break;
                        case 3: inv = (x + y) % 3 == 0; break;
                        case 4: inv = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: inv = x * y % 2 + x * y % 3 == 0; break;
                        case 6: inv = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: inv = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (inv) mod[y, x] = !mod[y, x];
                }
        }
        /// <summary>Vereinfachte Bewertung (Reihen gleicher Farbe, 2×2-Blöcke, Hell/Dunkel-Verhältnis).</summary>
        long Penalty()
        {
            long p = 0; int dark = 0;
            for (int a = 0; a < Size; a++)
            {
                int runH = 1, runV = 1;
                for (int b = 1; b < Size; b++)
                {
                    if (mod[a, b] == mod[a, b - 1]) { runH++; if (runH == 5) p += 3; else if (runH > 5) p++; } else runH = 1;
                    if (mod[b, a] == mod[b - 1, a]) { runV++; if (runV == 5) p += 3; else if (runV > 5) p++; } else runV = 1;
                }
            }
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (mod[y, x]) dark++;
                    if (x < Size - 1 && y < Size - 1 && mod[y, x] == mod[y, x + 1] && mod[y, x] == mod[y + 1, x] && mod[y, x] == mod[y + 1, x + 1]) p += 3;
                }
            int total = Size * Size; int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            return p + Math.Max(0, k) * 10;
        }
    }
}
