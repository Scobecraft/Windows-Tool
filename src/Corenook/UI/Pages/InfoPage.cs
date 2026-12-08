using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Info;
using Corenook.Recording;

namespace Corenook.UI.Pages
{
    public class InfoPage : StackPage
    {
        readonly ChipGroup tabs = new ChipGroup("Komponenten", "Wert & Preise", "Upgrade-Berater");
        /// <summary>Eigene Seite „Akku“ in der Seitenleiste (statt Reiter in PC-Info).</summary>
        readonly bool batteryOnly;
        readonly System.Windows.Forms.Timer battTimer = new System.Windows.Forms.Timer { Interval = 10000 };
        Inventory inv; bool loading;
        List<Bench.CoolingResult> cooling;
        // KI-Zustand bleibt beim Tab-Wechsel erhalten
        string aiAnswer = ""; string aiQuestion = ""; List<string> models; bool aiChecked; CancellationTokenSource aiCts;

        public InfoPage() : this(false) { }
        public InfoPage(bool battery) : base(battery ? "Akku" : "PC-Info", battery ? "Zustand, Kapazität und Ladezyklen deines Akkus" : "Was in deinem PC steckt – und was es wert ist")
        {
            batteryOnly = battery;
            if (battery)
            {
                // Akku-Werte alle 10 s auffrischen, solange die Seite sichtbar ist
                battTimer.Tick += async (s, e) =>
                {
                    if (!Visible || inv == null || loading) return;
                    bool demo0 = App.Hub.IsDemo;
                    var b = await Task.Run(() => Inventory.ReadBatteryOnly(demo0));
                    inv.Battery = b; inv.IsLaptop = b != null; int y = Host.ScrollY; Build(); Host.ScrollTo(y);
                };
                VisibleChanged += (s, e) => battTimer.Enabled = Visible;
                App.ViewModeChanged += () => { if (inv != null) Build(); };
                return;
            }
            Body.SetTopBar(tabs);
            tabs.SelectedChanged += i => Build();
            App.ViewModeChanged += () => { if (inv != null) Build(); };
        }

        public override void OnShown()
        {
            if (inv == null && !loading) Load(); else Build();
        }

        async void Load()
        {
            loading = true;
            Body.Clear(); Body.Add(new TextCard("Hardware wird gelesen …", "Corenook fragt Windows nach den verbauten Komponenten. Das dauert einen Moment."));
            Relayout();
            bool demo = App.Hub.IsDemo;
            if (batteryOnly)
            {
                var b = await Task.Run(() => Inventory.ReadBatteryOnly(demo));
                inv = new Inventory { Battery = b, IsLaptop = b != null };
                loading = false; Build(); return;
            }
            inv = await Task.Run(() => Inventory.Read(demo));
            try
            {
                var lastBench = TestSession.All().FirstOrDefault(s => s.IsBenchmark);
                if (lastBench != null) { lastBench.EnsureLoaded(); cooling = Bench.BenchmarkRunner.AnalyzeCooling(lastBench); }
            }
            catch (Exception ex) { Log.Write("Kühlung für Berater: " + ex.Message); }
            loading = false;
            Build();
        }

        void Build()
        {
            if (inv == null) return;
            Body.Clear();
            if (batteryOnly) BuildBattery();
            else switch (tabs.Selected)
            {
                case 0: BuildParts(); break;
                case 1: BuildValue(); break;
                default: BuildAdvisor(); break;
            }
            Host.ScrollTo(0);
            Relayout();
        }

        static Action<Graphics, RectangleF, Color> IconFor(PartKind k) => k switch
        {
            PartKind.Cpu => Icons.Chip, PartKind.Gpu => Icons.Speed, PartKind.Ram => Icons.Sensors, PartKind.Storage => Icons.Download,
            PartKind.Battery => Icons.Battery, PartKind.Os => Icons.Shield, _ => Icons.Info,
        };
        static Color ColorFor(PartKind k) => k switch { PartKind.Cpu => Theme.SeriesCpu, PartKind.Gpu => Theme.SeriesGpu, PartKind.Board => Theme.SeriesBoard, PartKind.Storage => Theme.SeriesDisk, PartKind.Ram => Theme.SeriesDisk, _ => Theme.Accent };

        // ---------- Komponenten ----------
        void BuildParts()
        {
            var k = new KpiCard();
            k.Items.Add(("COMPUTER", inv.Computer, inv.IsLaptop ? "Laptop" : "Desktop-PC", null));
            k.Items.Add(("SYSTEM", inv.Os.Replace("Microsoft ", ""), "", null));
            k.Items.Add(("ARBEITSSPEICHER", inv.RamGb.ToString("0", AppInfo.De) + " GB", (inv.RamType + " · " + (inv.RamConfiguredSpeed > 0 ? inv.RamConfiguredSpeed + " MT/s" : "") + (inv.RamModules > 0 ? " · " + inv.RamModules + " Riegel" : "")).Trim(' ', '·'), null));
            Body.Add(k);
            if (inv.Simulated) Body.Add(new TextCard("Demo-Daten", "Auf diesem System kann Corenook Windows nicht abfragen. Angezeigt wird ein Beispiel-PC."));
            foreach (var p in inv.Parts) Body.Add(new PartCard(p, ColorFor(p.Kind), IconFor(p.Kind)));
            if (AppInfo.IsWindows || App.Hub.IsDemo) Body.Add(LicenseCard());
        }

        LicenseInfo lic; bool showKey;
        Control LicenseCard()
        {
            if (lic == null) lic = WindowsKey.Read(App.Hub.IsDemo);
            var card = new ListCard("Windows-Lizenz", "Produktschlüssel dieses PCs – nicht weitergeben") { RowH = 56, ValueWidth = 330 };
            string Mask(string k) => string.IsNullOrEmpty(k) ? "–" : showKey ? k : "•••••-•••••-•••••-•••••-" + k.Substring(Math.Max(0, k.Length - 5));
            var rows = new List<ListRow>
            {
                new ListRow { Icon = Icons.Shield, Title = "Edition", Value = string.IsNullOrEmpty(lic.Edition) ? "–" : lic.Edition },
                new ListRow { Icon = lic.Activated ? (Action<Graphics, RectangleF, Color>)Icons.Ok : Icons.Warning, IconColor = lic.Activated ? Theme.Good : Theme.Serious, Title = "Aktivierung", Value = string.IsNullOrEmpty(lic.Status) ? "unbekannt" : lic.Status, ValueSub = lic.Channel },
            };
            void KeyRow(string title, string sub, string key)
            {
                if (string.IsNullOrEmpty(key)) return;
                var r = new ListRow { Icon = Icons.Chip, Title = title, Sub = sub, Value = Mask(key) };
                var copy = new TButton("Kopieren", ButtonKind.Ghost) { FontSize = 12.5f };
                copy.Click += (s, e) => { try { Clipboard.SetText(key); copy.Text = "Kopiert"; } catch { } };
                r.Right.Add(copy); rows.Add(r);
            }
            KeyRow("Schlüssel im UEFI/BIOS", "Vom Hersteller fest im Mainboard hinterlegt (OEM)", lic.FirmwareKey);
            if (!string.IsNullOrEmpty(lic.PartialKey))
                rows.Add(new ListRow { Icon = Icons.Info, Title = "Installierter Schlüssel", Sub = lic.IsGeneric ? "Allgemeiner Microsoft-Schlüssel – deine Lizenz ist digital an dein Microsoft-Konto/die Hardware gebunden" : "Windows nennt nur die letzten 5 Zeichen", Value = "…-" + lic.PartialKey });
            else if (string.IsNullOrEmpty(lic.FirmwareKey))
                rows.Add(new ListRow { Icon = Icons.Info, Title = "Kein Schlüssel lesbar", Sub = "Windows gibt keinen Schlüssel preis", Value = "–" });
            var toggle = new TButton(showKey ? "Verbergen" : "Anzeigen", ButtonKind.Secondary) { FontSize = 13 };
            toggle.Click += (s, e) => { showKey = !showKey; int off = Host.Offset; Build(); Host.ScrollTo(off); };
            rows[0].Right.Add(toggle); card.SetRows(rows);
            return card;
        }

        class PartCard : Card, IFlow
        {
            readonly Part p; readonly Color col; readonly Action<Graphics, RectangleF, Color> icon;
            public PartCard(Part p, Color col, Action<Graphics, RectangleF, Color> icon) : base() { this.p = p; this.col = col; this.icon = icon; Pad = 20; }
            List<(string k, string v)> Props => !App.Advanced ? p.Props.Take(3).ToList() : p.Props;
            int Cols(int width) => width > S(900) ? 3 : 2;
            public int MeasureHeight(int width)
            {
                int rows = (int)Math.Ceiling(Props.Count / (double)Cols(width));
                return (int)(S(Pad) * 2 + S(64) + (rows > 0 ? S(14) + rows * S(44) : 0) + S(6));
            }
            protected override void Draw(Graphics g)
            {
                var r = CardRect; float pd = S(Pad);
                var ir = new RectangleF(r.X + pd, r.Y + pd, S(46), S(46));
                Theme.FillRound(g, ir, S(13), Theme.Alpha(col, Theme.Dark ? 45 : 30));
                icon(g, RectangleF.Inflate(ir, -S(11), -S(11)), Theme.Dark ? Theme.Mix(col, Color.White, 0.25f) : Theme.Mix(col, Color.Black, 0.1f));
                float x = ir.Right + S(16);
                float rightW = 0;
                if (p.Db != null)
                {
                    var rel = "Erschienen " + p.Db.Release.ToString("MMMM yyyy", AppInfo.De);
                    var price = "UVP damals ≈ " + HardwareDb.LaunchEur(p.Db).ToString("#,0", AppInfo.De) + " €";
                    rightW = Math.Max(Theme.Measure(g, rel, Theme.Font(13, true)).Width, Theme.Measure(g, price, Theme.Font(12.5f)).Width) + S(8);
                    Theme.DrawText(g, rel, Theme.Font(13, true), Theme.Text, new RectangleF(r.Right - pd - rightW, ir.Y, rightW, S(22)), StringAlignment.Far);
                    Theme.DrawText(g, price, Theme.Font(12.5f), Theme.Text2, new RectangleF(r.Right - pd - rightW, ir.Y + S(24), rightW, S(20)), StringAlignment.Far);
                }
                Theme.DrawText(g, Core.Lang.Tr(p.Title).ToUpperInvariant(), Theme.Font(11.5f, true), Theme.Text3, new RectangleF(x, ir.Y - S(1), r.Right - x - pd - rightW, S(18)));
                Theme.DrawText(g, p.Name, Theme.Font(18, true), Theme.Text, new RectangleF(x, ir.Y + S(16), r.Right - x - pd - rightW - S(10), S(30)));
                var props = Props; if (props.Count == 0) return;
                int cols = Cols(Width); float cw = (r.Width - 2 * pd) / cols; float y0 = ir.Bottom + S(18);
                using (var pen = new Pen(Theme.Grid)) g.DrawLine(pen, r.X + pd, y0 - S(8), r.Right - pd, y0 - S(8));
                for (int i = 0; i < props.Count; i++)
                {
                    float px = r.X + pd + (i % cols) * cw, py = y0 + (i / cols) * S(44);
                    Theme.DrawText(g, props[i].k, Theme.Font(12), Theme.Text3, new RectangleF(px, py, cw - S(12), S(18)));
                    Theme.DrawText(g, props[i].v, Theme.Font(14, true), Theme.Text, new RectangleF(px, py + S(18), cw - S(12), S(22)));
                }
            }
        }

        // ---------- Akku ----------
        void BuildBattery()
        {
            var b = inv.Battery;
            if (b == null)
            {
                Body.Add(new TextCard("Kein Akku gefunden", (AppInfo.IsWindows ? "Windows" : AppInfo.OsName) + " meldet keinen Akku. Bei einem Desktop-PC ist das normal. Bei einem Laptop ist der Akku eventuell ausgebaut oder der Akku-Treiber fehlt" + (AppInfo.IsWindows ? " (Geräte-Manager → Akkus)" : "") + ". Auf Laptops zeigt Corenook hier Zustand, Ladezyklen und Kapazität."));
                return;
            }
            double h = b.HealthPct;
            var lvl = double.IsNaN(h) ? Theme.Text3 : h >= 80 ? Theme.Good : h >= 60 ? Theme.Warn : Theme.Critical;
            var card = new ActionCard
            {
                Heading = double.IsNaN(h) ? "Akkuzustand unbekannt" : "Akkuzustand: " + h.ToString("0") + " %",
                Icon = Icons.Battery, IconColor = lvl,
                Text2 = double.IsNaN(h) ? "Windows liefert keine Kapazitätswerte für diesen Akku." :
                    h >= 80 ? "Der Akku ist in gutem Zustand und hält noch fast so lange wie neu." :
                    h >= 60 ? "Der Akku hat merklich nachgelassen. Die Laufzeit ist kürzer als im Neuzustand – noch kein Grund zum Tausch." :
                    "Der Akku ist stark abgenutzt. Ein Ersatzakku bringt die ursprüngliche Laufzeit zurück.",
            };
            if (!double.IsNaN(h)) card.SetExtra(new HealthBar { Value = (float)h / 100f, Col = lvl }, 22);
            Body.Add(card);
            var k1 = new KpiCard("Kapazität");
            k1.Items.Add(("NEU (HERSTELLER)", Wh(b.DesignWh), "Design-Kapazität", null));
            k1.Items.Add(("HEUTE VOLL GELADEN", Wh(b.FullWh), "", lvl));
            k1.Items.Add(("AKTUELL", b.ChargePct >= 0 ? b.ChargePct + " %" : Wh(b.RemainingWh), Wh(b.RemainingWh), null));
            k1.Items.Add(("LADEZYKLEN", b.Cycles >= 0 ? b.Cycles.ToString("#,0", AppInfo.De) : "–", b.Cycles >= 0 ? (b.Cycles < 300 ? "wenig genutzt" : b.Cycles < 800 ? "normal genutzt" : "viel genutzt") : "nicht gemeldet", null));
            Body.Add(k1);
            var rows = new List<ListRow>
            {
                new ListRow { Title = "Status", Value = b.Charging ? "Wird geladen" : b.OnAc ? "Am Netzteil" : "Akkubetrieb" },
                new ListRow { Title = "Lade-/Entladeleistung", Value = double.IsNaN(b.RateW) ? "–" : b.RateW.ToString("0.0", AppInfo.De) + " W" },
                new ListRow { Title = "Geschätzte Restlaufzeit", Value = b.RuntimeMin > 0 && !b.OnAc ? Fmt.Duration(TimeSpan.FromMinutes(b.RuntimeMin)) : "–" },
                new ListRow { Title = "Spannung", Value = double.IsNaN(b.VoltageV) ? "–" : b.VoltageV.ToString("0.00", AppInfo.De) + " V" },
                new ListRow { Title = "Bezeichnung", Value = string.IsNullOrEmpty(b.Name) ? "–" : b.Name },
                new ListRow { Title = "Hersteller", Value = string.IsNullOrEmpty(b.Maker) ? "–" : b.Maker },
                new ListRow { Title = "Zellchemie", Value = string.IsNullOrEmpty(b.Chemistry) ? "–" : b.Chemistry },
            };
            var lc = new ListCard("Details") { RowH = 46, ValueWidth = 320 };
            lc.SetRows(!App.Advanced ? rows.Take(3) : rows);
            Body.Add(lc);
            if (App.Advanced) Body.Add(new TextCard("Akku schonen", "Lithium-Akkus altern am langsamsten zwischen 20 und 80 % Ladung und bei niedrigen Temperaturen. Viele Hersteller (Samsung Settings „Akku schützen“, Lenovo Vantage, ASUS Armoury Crate, Dell Power Manager …) bieten eine Ladegrenze von 80–85 % an – das verlängert die Lebensdauer deutlich, wenn der Laptop meist am Netzteil hängt."));
        }
        static string Wh(double v) => double.IsNaN(v) ? "–" : v.ToString("0.0", AppInfo.De) + " Wh";

        class HealthBar : TControl
        {
            public float Value; public Color Col;
            protected override void Draw(Graphics g)
            {
                var r = new RectangleF(0, (Height - S(10)) / 2, Width, S(10));
                Theme.FillRound(g, r, S(5), Theme.Surface3);
                Theme.FillRound(g, new RectangleF(r.X, r.Y, Math.Max(S(10), r.Width * Math.Min(1, Value)), r.Height), S(5), Col);
            }
        }

        // ---------- Wert ----------
        void BuildValue()
        {
            var vals = Advisor.Value(inv);
            double then = vals.Where(v => !double.IsNaN(v.ThenEur)).Sum(v => v.ThenEur), now = vals.Where(v => !double.IsNaN(v.NowEur)).Sum(v => v.NowEur);
            bool desktop = !inv.IsLaptop;
            double restThen = desktop ? 220 : 0, restNow = desktop ? 90 : 0;
            then += restThen; now += restNow;
            var k = new KpiCard();
            k.Items.Add(("DAMALS NEU", "≈ " + then.ToString("#,0", AppInfo.De) + " €", "Summe der Marktstart-Preise", null));
            k.Items.Add(("HEUTE GEBRAUCHT", "≈ " + now.ToString("#,0", AppInfo.De) + " €", "geschätzter Verkaufswert", Theme.Accent));
            k.Items.Add(("WERTVERLUST", then > 0 ? (100 - now / then * 100).ToString("0") + " %" : "–", then > 0 ? "−" + (then - now).ToString("#,0", AppInfo.De) + " €" : "", null));
            Body.Add(k);
            if (inv.IsLaptop) Body.Add(new TextCard("Laptop", "Bei Laptops werden die Teile nicht einzeln verkauft – nimm die Summe nur als groben Richtwert. Vergleiche besser mit gebrauchten Angeboten desselben Modells."));
            var lc = new ListCard("Einzelteile", "Preise zum Marktstart (UVP) und geschätzter Gebrauchtpreis heute") { RowH = 66, ValueWidth = 190 };
            var rows = new List<ListRow>();
            foreach (var v in vals)
            {
                var row = new ListRow
                {
                    Icon = IconFor(v.Part.Kind), IconColor = ColorFor(v.Part.Kind),
                    Title = v.Part.Name,
                    Sub = v.Part.Title + (v.Release != DateTime.MinValue ? " · erschienen " + v.Release.ToString("MM/yyyy") : "") + (string.IsNullOrEmpty(v.Basis) ? "" : " · " + v.Basis),
                    Value = (double.IsNaN(v.ThenEur) ? "?" : v.ThenEur.ToString("#,0", AppInfo.De) + " €") + "  →  " + (double.IsNaN(v.NowEur) ? "?" : v.NowEur.ToString("#,0", AppInfo.De) + " €"),
                    ValueSub = v.NowIsUser ? "heute: dein Preis" : "damals → heute (Schätzung)",
                };
                if (App.Advanced)
                {
                    var q = v.Part.Name;
                    var ebay = new TButton("eBay", ButtonKind.Ghost) { FontSize = 12.5f, Icon = Icons.External }; ebay.Click += (s, e) => Ui.Open(HardwareDb.EbaySoldUrl(q));
                    var gh = new TButton("Geizhals", ButtonKind.Ghost) { FontSize = 12.5f, Icon = Icons.External }; gh.Click += (s, e) => Ui.Open(HardwareDb.GeizhalsUrl(q));
                    var set = new TButton("Preis", ButtonKind.Secondary) { FontSize = 12.5f, Icon = Icons.Euro };
                    var part = v.Part;
                    set.Click += (s, e) =>
                    {
                        var cur = Advisor.UserPrice(part);
                        var res = PriceDialog.Ask(App.Main, part.Name, double.IsNaN(cur) ? "" : cur.ToString("0", AppInfo.De));
                        if (res == null) return;
                        Advisor.SetUserPrice(part, res.Value); Build();
                    };
                    row.Right.Add(set); row.Right.Add(gh); row.Right.Add(ebay);
                }
                rows.Add(row);
            }
            if (desktop) rows.Add(new ListRow { Icon = Icons.Power, IconColor = Theme.Text3, Title = "Netzteil, Gehäuse, Kühler", Sub = "Pauschale Schätzung", Value = restThen + " €  →  " + restNow + " €", ValueSub = "damals → heute (Schätzung)" });
            lc.SetRows(rows);
            lc.Footer = "So rechnet Corenook: Marktstart-Preise stammen aus der eingebauten Datenbank (US-UVP, umgerechnet mit MwSt.). Der heutige Wert ist eine Schätzung nach typischem Wertverlust pro Jahr. " +
                        "Für echte Online-Preise öffnen „Geizhals“ den aktuellen Neupreis und „eBay“ bereits verkaufte gebrauchte Angebote. Trage über „Preis“ einen gefundenen Wert ein – Corenook rechnet dann damit.";
            Body.Add(lc);
        }

        // ---------- Berater ----------
        void BuildAdvisor()
        {
            var findings = Advisor.Analyze(inv, cooling?.ToArray());
            var fc = new ListCard("Engpässe und Auffälligkeiten", cooling != null ? "Inklusive Ergebnis deines letzten Benchmarks" : "Tipp: Mache einen Benchmark – dann bewertet Corenook auch die Kühlung") { RowH = 74 };
            fc.SetRows(findings.Select(f => new ListRow
            {
                Icon = f.Impact >= Impact.Medium ? (Action<Graphics, RectangleF, Color>)Icons.Warning : f.Impact == Impact.Info ? Icons.Ok : Icons.Info,
                IconColor = f.Impact == Impact.Large ? Theme.Critical : f.Impact == Impact.Medium ? Theme.Serious : f.Impact == Impact.Small ? Theme.Warn : Theme.Good,
                Title = f.Title, Sub = f.Text,
                Badge = f.Impact == Impact.Large ? "Großer Effekt" : f.Impact == Impact.Medium ? "Mittel" : f.Impact == Impact.Small ? "Gering" : null,
                BadgeColor = f.Impact == Impact.Large ? Theme.Critical : f.Impact == Impact.Medium ? Theme.Serious : Theme.Warn,
            }));
            fc.EmptyText = "Keine Engpässe gefunden – dein PC ist ausgewogen.";
            Body.Add(fc);
            if (App.Advanced || findings.Count == 0) { }
            var sug = Advisor.Suggest(inv);
            var sc = new ListCard("Upgrade-Vorschläge", "Sortiert nach Komponente – Preise sind Richtwerte zum Marktstart") { RowH = 74, ValueWidth = 130 };
            sc.SetRows(sug.Select(s =>
            {
                var r = new ListRow
                {
                    Icon = s.Component == "Grafikkarte" ? (Action<Graphics, RectangleF, Color>)Icons.Speed : s.Component == "Laufwerk" ? Icons.Download : s.Component == "Arbeitsspeicher" ? Icons.Sensors : Icons.Chip,
                    Title = s.Component + ": " + s.Title, Sub = s.Text,
                    Value = double.IsNaN(s.CostEur) ? "" : "≈ " + s.CostEur.ToString("#,0", AppInfo.De) + " €", ValueSub = s.GainPct > 0 ? "+" + s.GainPct + " % Leistung" : "",
                };
                if (!string.IsNullOrEmpty(s.Search)) { var b = new TButton("Preise", ButtonKind.Ghost) { FontSize = 12.5f, Icon = Icons.External }; var q = s.Search; b.Click += (o, e) => Ui.Open(HardwareDb.GeizhalsUrl(q)); r.Right.Add(b); }
                return r;
            }));
            sc.EmptyText = inv.IsLaptop && inv.Battery != null ? "Bei Laptops lassen sich meist nur Arbeitsspeicher und SSD tauschen – hier ist beides schon gut ausgestattet." : "Für deine Hardware hat Corenook keine sinnvollen Upgrades gefunden.";
            Body.Add(sc);
            BuildAi(findings);
        }

        void BuildAi(List<Finding> findings)
        {
            var card = new ActionCard { Heading = "Lokale KI fragen", Icon = Icons.Bulb };
            var answer = new TextCard("Antwort der KI", aiAnswer) { Visible = aiAnswer.Length > 0 };
            Body.Add(card); Body.Add(answer);
            if (!aiChecked)
            {
                card.Text2 = "Prüfe, ob Ollama auf diesem PC läuft …";
                card.Progress.Visible = true; card.Progress.Value = -1;
                aiChecked = true;
                Advisor.OllamaModels().ContinueWith(t => BeginInvoke(new Action(() => { models = t.Result; Build(); })));
                return;
            }
            if (models == null || models.Count == 0)
            {
                card.Text2 = models == null
                    ? "Für persönliche Beratung kann Corenook eine KI nutzen, die komplett auf deinem PC läuft – ohne Cloud. Dafür brauchst du das kostenlose Programm Ollama und ein Sprachmodell (z. B. „ollama pull llama3.2“ in der Eingabeaufforderung)."
                    : "Ollama läuft, aber es ist noch kein Modell installiert. Öffne die Eingabeaufforderung und tippe: ollama pull llama3.2";
                var open = card.AddButton("Ollama herunterladen", ButtonKind.Secondary, Icons.External); open.Click += (s, e) => Ui.Open("https://ollama.com/download");
                var again = card.AddButton("Erneut prüfen", ButtonKind.Ghost, Icons.Refresh); again.Click += (s, e) => { aiChecked = false; Build(); };
                return;
            }
            var model = models.FirstOrDefault(m => m.StartsWith("llama3") || m.StartsWith("qwen") || m.StartsWith("gemma") || m.StartsWith("mistral")) ?? models[0];
            card.Text2 = "Ollama ist bereit (Modell: " + model + "). Stell eine Frage zu deinem PC – Corenook gibt der KI deine Hardware und die Analyse mit. Alles bleibt auf deinem PC.";
            var box = new TTextBox { Text = aiQuestion };
            card.SetExtra(box, 44);
            var ask = card.AddButton(aiCts != null ? "Stopp" : "Fragen", aiCts != null ? ButtonKind.Danger : ButtonKind.Primary, Icons.Chat);
            ask.Click += async (s, e) =>
            {
                if (aiCts != null) { aiCts.Cancel(); return; }
                aiQuestion = box.Text; aiAnswer = "";
                aiCts = new CancellationTokenSource();
                ask.Text = "Stopp"; ask.Kind = ButtonKind.Danger; answer.Visible = true; answer.Body = "Denkt nach …"; Relayout();
                var prompt = Advisor.BuildPrompt(inv, findings, aiQuestion);
                var last = DateTime.MinValue;
                try
                {
                    await Advisor.Ask(model, prompt, chunk => BeginInvoke(new Action(() =>
                    {
                        aiAnswer += chunk; answer.Body = aiAnswer;
                        if ((DateTime.Now - last).TotalMilliseconds > 150) { last = DateTime.Now; Relayout(); }
                    })), aiCts.Token);
                }
                catch (Exception ex) { if (!aiCts.IsCancellationRequested) aiAnswer += (aiAnswer.Length > 0 ? "\n\n" : "") + "Fehler: " + ex.Message; }
                aiCts = null; answer.Body = aiAnswer.Trim(); Build();
            };
        }
    }

    /// <summary>Kleiner Dialog zur Eingabe eines Preises.</summary>
    public class PriceDialog : BorderlessForm
    {
        readonly TTextBox box = new TTextBox();
        readonly string part;
        public double? Result;
        public static double? Ask(IWin32Window owner, string part, string current)
        {
            using (var d = new PriceDialog(part, current)) { d.ShowDialog(owner); return d.Result; }
        }
        PriceDialog(string part, string current)
        {
            this.part = part; Resizable = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Surface;
            ClientSize = new Size((int)Theme.S(440), (int)Theme.S(250));
            box.Text = current; Controls.Add(box);
            box.SetBounds((int)Theme.S(24), (int)Theme.S(112), (int)Theme.S(200), (int)Theme.S(44));
            var ok = new TButton("Speichern"); var clear = new TButton("Zurücksetzen", ButtonKind.Ghost); var cancel = new TButton("Abbrechen", ButtonKind.Secondary);
            Controls.AddRange(new Control[] { ok, clear, cancel });
            int y = ClientSize.Height - (int)Theme.S(64), h = (int)Theme.S(40);
            ok.SetBounds(ClientSize.Width - (int)Theme.S(24) - ok.PreferredWidth() - 8, y, ok.PreferredWidth() + 8, h);
            cancel.SetBounds(ok.Left - (int)Theme.S(10) - cancel.PreferredWidth(), y, cancel.PreferredWidth(), h);
            clear.SetBounds((int)Theme.S(16), y, clear.PreferredWidth(), h);
            ok.Click += (s, e) =>
            {
                var t = box.Text.Replace("€", "").Trim();
                if (double.TryParse(t, System.Globalization.NumberStyles.Number, AppInfo.De, out var v) && v >= 0) { Result = v; Close(); }
                else { box.Error = true; box.Invalidate(); }
            };
            clear.Click += (s, e) => { Result = double.NaN; Close(); };
            cancel.Click += (s, e) => Close();
            box.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) ok.PerformClick2(); };
            MouseDown += (s, e) => BeginDrag();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Prepare(g); g.Clear(Theme.Surface);
            float p = Theme.S(24);
            Theme.DrawText(g, "Heutigen Preis eintragen", Theme.Font(18, true), Theme.Text, new RectangleF(p, p, Width - 2 * p, Theme.S(28)));
            Theme.DrawText(g, part, Theme.Font(13.5f), Theme.Text2, new RectangleF(p, p + Theme.S(32), Width - 2 * p, Theme.S(22)));
            Theme.DrawText(g, "Preis in Euro, z. B. von eBay oder Kleinanzeigen", Theme.Font(12.5f), Theme.Text3, new RectangleF(p, Theme.S(84), Width - 2 * p, Theme.S(20)));
            Theme.DrawText(g, "€", Theme.Font(16, true), Theme.Text2, new RectangleF(Theme.S(234), Theme.S(112), Theme.S(30), Theme.S(44)));
            using (var pen = new Pen(Theme.BorderStrong)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
