using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Corenook.Core;
using Corenook.Online;

namespace Corenook.UI.Pages
{
    /// <summary>Eigene Seite „Updates“: nach Updates suchen, installieren, Kanal und alle Neuerungen.</summary>
    public class UpdatesPage : StackPage
    {
        readonly BoxCard box;
        readonly ChangelogCard log;
        bool autoChecked;

        public UpdatesPage() : base("Updates", "Corenook aktuell halten – neue Funktionen und Fehlerbehebungen")
        {
            box = new BoxCard();
            Body.Add(box);
            Body.Add(new TextCard("So funktionieren Updates",
                (Settings.Current.AutoUpdateCheck ? "Corenook sucht beim Start und danach regelmäßig selbst nach Updates und meldet sich, wenn eines da ist." : "Die automatische Suche ist in den Einstellungen ausgeschaltet – hier kannst du jederzeit selbst suchen.")
                + "\n\nUpdate-Kanal: " + (Settings.Current.UpdateChannel == 1 ? "Beta (neue Funktionen früher, eventuell mit Fehlern)" : "Stabil (empfohlen)") + ". Ändern kannst du ihn unter Einstellungen → Updates."
                + (AppInfo.IsWindows ? "\n\nBeim Installieren lädt Corenook das neue Setup, prüft die Prüfsumme und startet danach neu. Einstellungen und Langzeittests bleiben erhalten." : "\n\nAuf " + AppInfo.OsName + " öffnet „Herunterladen“ die Download-Seite mit dem neuen Paket.")));
            log = new ChangelogCard();
            Body.Add(log);
            UpdateCheck.Changed += OnChanged;
        }
        protected override void Dispose(bool disposing) { if (disposing) UpdateCheck.Changed -= OnChanged; base.Dispose(disposing); }
        void OnChanged() { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Relayout)); }

        public override void OnShown()
        {
            base.OnShown();
            // Beim ersten Öffnen gleich nachsehen, wenn die letzte Suche länger her ist
            if (!autoChecked && !UpdateCheck.Busy && UpdateCheck.Available == null && (DateTime.Now - Settings.Current.LastUpdateCheck).TotalMinutes > 10)
            { autoChecked = true; UpdateCheck.Check(false); }
        }

        /// <summary>Karte mit dem Update-Bereich (Suchen, Installieren, Fortschritt).</summary>
        class BoxCard : Card, IFlow
        {
            readonly UpdateBox box = new UpdateBox();
            public BoxCard() : base("Corenook " + AppInfo.Version, "Installierte Version · " + AppInfo.OsName) { Pad = 22; Controls.Add(box); }
            public int MeasureHeight(int width) => (int)(S(Pad) * 2 + HeaderHeight + S(14) + box.MeasureHeight(width - (int)(2 * S(Pad) + S(8))));
            protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); var c = ContentBounds; box.SetBounds(c.X, c.Y + (int)S(12), c.Width, c.Height - (int)S(12)); box.PerformLayout(); }
            protected override void Draw(Graphics g) { }
        }

        /// <summary>Alle Versionen aus dem Änderungsprotokoll.</summary>
        class ChangelogCard : Card, IFlow
        {
            readonly List<Updater.ChangelogEntry> entries = Updater.Changelog();
            public ChangelogCard() : base("Was ist neu?", "Alle Versionen von Corenook") { Pad = 22; }
            float ItemW(float w) => w - S(22);
            public int MeasureHeight(int width)
            {
                float w = width - 2 * S(Pad) - S(8), h = S(Pad) * 2 + HeaderHeight + S(8);
                foreach (var e in entries) { h += S(34); foreach (var it in e.Items) h += Theme.WrapHeight(it, Theme.Font(13), ItemW(w)) + S(6); h += S(10); }
                return (int)h;
            }
            protected override void Draw(Graphics g)
            {
                var c = Content; float y = c.Y + S(8);
                foreach (var e in entries)
                {
                    bool cur = e.Version == AppInfo.Version;
                    float bw = Badge.Draw(g, "Version " + e.Version, cur ? Theme.Accent : Theme.Text3, c.X, y + S(13));
                    string date = DateTime.TryParse(e.Date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.ToString("d. MMMM yyyy", AppInfo.De) : e.Date;
                    string when = (cur ? "installiert" : "") + (cur && date != "" ? " · " : "") + date;
                    Theme.DrawText(g, when, Theme.Font(12.5f), Theme.Text3, new RectangleF(c.X + bw + S(10), y, c.Width, S(26)));
                    y += S(34);
                    foreach (var it in e.Items)
                    {
                        float h = Theme.WrapHeight(it, Theme.Font(13), ItemW(c.Width));
                        using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, c.X + S(4), y + S(7), S(6), S(6));
                        Theme.Wrap(g, it, Theme.Font(13), Theme.Text2, new RectangleF(c.X + S(20), y, ItemW(c.Width), h + S(4)));
                        y += h + S(6);
                    }
                    y += S(10);
                }
            }
        }
    }
}
