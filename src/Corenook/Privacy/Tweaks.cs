using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using Corenook.Core;

namespace Corenook.Privacy
{
    /// <summary>0 = empfohlen, 1 = mit Einschränkungen, 2 = nicht empfohlen (kann Funktionen abschalten).</summary>
    public enum Level { Recommended, Limited, NotRecommended }

    public sealed class RegVal
    {
        public RegistryHive Hive; public string Path, Name; public object On; public RegistryValueKind Kind = RegistryValueKind.DWord;
        public string Key => (Hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU") + "\\" + Path + "|" + Name;
    }

    public sealed class Tweak
    {
        public string Id, Category, Title, Desc;
        public Level Level;
        public bool Win11Only, Win10Only;
        public readonly List<RegVal> Values = new List<RegVal>();
        public bool Applies => !(Win11Only && !Tweaks.IsWin11) && !(Win10Only && Tweaks.IsWin11);
    }

    /// <summary>Datenschutz- und KI-Einstellungen für Windows 10/11 über dokumentierte Richtlinien und Registry-Werte.</summary>
    public static class Tweaks
    {
        public static bool Demo;
        static readonly HashSet<string> demoOn = new HashSet<string> { "copilot", "recall", "adid" };
        public static bool IsWin11 => Demo || Environment.OSVersion.Version.Build >= 22000;
        public static readonly List<Tweak> All = new List<Tweak>();
        static string BackupFile => System.IO.Path.Combine(Paths.DataDir, "datenschutz-sicherung.ini");

        const RegistryHive LM = RegistryHive.LocalMachine, CU = RegistryHive.CurrentUser;
        const string Pol = @"SOFTWARE\Policies\Microsoft\Windows\";
        const string CDM = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        const string Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

        static Tweak T(string cat, string id, Level lvl, string title, string desc, params (RegistryHive h, string path, string name, object on)[] vals)
        {
            var t = new Tweak { Id = id, Category = cat, Level = lvl, Title = title, Desc = desc };
            foreach (var v in vals) t.Values.Add(new RegVal { Hive = v.h, Path = v.path, Name = v.name, On = v.on, Kind = v.on is string ? RegistryValueKind.String : RegistryValueKind.DWord });
            All.Add(t);
            return t;
        }

        public static readonly string[] Categories =
        {
            "KI & Copilot", "Telemetrie & Diagnose", "Werbung & Vorschläge", "Suche & Startmenü", "Aktivitäten & Zwischenablage",
            "App-Berechtigungen", "Microsoft Edge", "Windows Update & System", "Sonstiges",
        };

        static Tweaks()
        {
            const Level R = Level.Recommended, L = Level.Limited, N = Level.NotRecommended;
            // ---------------- KI & Copilot ----------------
            string c = "KI & Copilot";
            T(c, "copilot", R, "Windows Copilot ausschalten", "Deaktiviert den Copilot-Assistenten in Windows.",
                (CU, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1), (LM, Pol + "WindowsCopilot", "TurnOffWindowsCopilot", 1));
            T(c, "copilotbtn", R, "Copilot-Schaltfläche in der Taskleiste ausblenden", "Entfernt das Copilot-Symbol aus der Taskleiste.",
                (CU, Adv, "ShowCopilotButton", 0));
            T(c, "recall", R, "Recall (Momentaufnahmen) ausschalten", "Windows speichert keine Bildschirm-Schnappschüsse für die KI-Suche.",
                (LM, Pol + "WindowsAI", "DisableAIDataAnalysis", 1), (CU, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1), (LM, Pol + "WindowsAI", "AllowRecallEnablement", 0)).Win11Only = true;
            T(c, "clicktodo", R, "Click to Do ausschalten", "Keine KI-Aktionen auf Bildschirminhalten.",
                (LM, Pol + "WindowsAI", "DisableClickToDo", 1), (CU, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo", 1)).Win11Only = true;
            T(c, "paintai", R, "KI-Funktionen in Paint ausschalten", "Cocreator, generatives Füllen und Bildgenerierung in Paint werden deaktiviert.",
                (LM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableCocreator", 1), (LM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeFill", 1), (LM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableImageCreator", 1)).Win11Only = true;
            T(c, "notepadai", R, "KI-Funktionen im Editor ausschalten", "Umschreiben und Zusammenfassen mit KI im Windows-Editor werden deaktiviert.",
                (LM, @"SOFTWARE\Policies\WindowsNotepad", "DisableAIFeatures", 1)).Win11Only = true;
            T(c, "edgecopilot", R, "Copilot-Seitenleiste in Edge ausschalten", "Blendet die Copilot-/Hub-Seitenleiste im Browser Edge aus.",
                (LM, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0), (LM, @"SOFTWARE\Policies\Microsoft\Edge", "CopilotPageContext", 0), (LM, @"SOFTWARE\Policies\Microsoft\Edge", "CopilotCDPPageContext", 0));
            T(c, "voiceonline", R, "Online-Spracherkennung ausschalten", "Sprache wird nicht zur Erkennung an Microsoft gesendet.",
                (CU, @"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0), (LM, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization", 0));
            T(c, "inkdata", R, "Freihand- und Eingabedaten nicht auswerten", "Windows lernt nicht aus Tipp- und Handschrift-Eingaben.",
                (CU, @"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1), (CU, @"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1),
                (CU, @"Software\Microsoft\Input\TIPC", "Enabled", 0), (LM, Pol + "TabletPC", "PreventHandwritingDataSharing", 1));

            // ---------------- Telemetrie ----------------
            c = "Telemetrie & Diagnose";
            T(c, "telemetry", R, "Telemetrie auf das Minimum setzen", "Nur noch erforderliche Diagnosedaten werden gesendet.",
                (LM, Pol + "DataCollection", "AllowTelemetry", 0), (LM, Pol + "DataCollection", "MaxTelemetryAllowed", 1));
            T(c, "diagtrack", R, "Telemetrie-Dienst (DiagTrack) deaktivieren", "Der Dienst „Benutzererfahrung und Telemetrie im verbundenen Modus“ startet nicht mehr.",
                (LM, @"SYSTEM\CurrentControlSet\Services\DiagTrack", "Start", 4));
            T(c, "wappush", L, "Dienst für Gerätenachrichten (dmwappushservice) deaktivieren", "Wird für Telemetrie-Routing genutzt. Selten auch für Geräteverwaltung.",
                (LM, @"SYSTEM\CurrentControlSet\Services\dmwappushservice", "Start", 4));
            T(c, "tailored", R, "Angepasste Erfahrungen mit Diagnosedaten aus", "Keine personalisierten Tipps und Angebote auf Basis deiner Diagnosedaten.",
                (CU, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0), (CU, @"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1));
            T(c, "feedback", R, "Feedback-Anfragen ausschalten", "Windows fragt nicht mehr nach deiner Meinung.",
                (CU, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0), (LM, Pol + "DataCollection", "DoNotShowFeedbackNotifications", 1));
            T(c, "adid", R, "Werbe-ID deaktivieren", "Apps können dich nicht über eine Werbe-ID wiedererkennen.",
                (CU, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0), (LM, Pol + "AdvertisingInfo", "DisabledByGroupPolicy", 1));
            T(c, "langlist", R, "Websites keinen Zugriff auf die Sprachliste geben", "Websites sehen nicht, welche Sprachen du eingestellt hast.",
                (CU, @"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", 1));
            T(c, "apptrack", R, "App-Start-Verfolgung ausschalten", "Windows merkt sich nicht, welche Apps du startest.",
                (CU, Adv, "Start_TrackProgs", 0));
            T(c, "inventory", R, "Programm-Inventar und Kompatibilitäts-Telemetrie aus", "Keine Liste installierter Programme an Microsoft.",
                (LM, Pol + "AppCompat", "AITEnable", 0), (LM, Pol + "AppCompat", "DisableInventory", 1));
            T(c, "ceip", R, "Programm zur Verbesserung der Benutzerfreundlichkeit aus", "Beendet die Teilnahme am CEIP.",
                (LM, @"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", 0));
            T(c, "steps", R, "Schrittaufzeichnung deaktivieren", "Die Problemaufzeichnung zeichnet keine Schritte mehr auf.",
                (LM, Pol + "AppCompat", "DisableUAR", 1));
            T(c, "wer", L, "Windows-Fehlerberichterstattung ausschalten", "Abstürze werden nicht mehr an Microsoft gemeldet. Lösungsvorschläge entfallen.",
                (LM, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1));

            // ---------------- Werbung ----------------
            c = "Werbung & Vorschläge";
            T(c, "silentapps", R, "Automatische Installation vorgeschlagener Apps verhindern", "Windows installiert keine Werbe-Apps (z. B. Spiele) im Hintergrund.",
                (CU, CDM, "SilentInstalledAppsEnabled", 0), (CU, CDM, "PreInstalledAppsEnabled", 0), (CU, CDM, "OemPreInstalledAppsEnabled", 0), (LM, Pol + "CloudContent", "DisableWindowsConsumerFeatures", 1));
            T(c, "tips", R, "Tipps, Tricks und Vorschläge ausschalten", "Keine Werbe-Benachrichtigungen mehr.",
                (CU, CDM, "SubscribedContent-338389Enabled", 0), (CU, CDM, "SoftLandingEnabled", 0));
            T(c, "settingsads", R, "Vorschläge in der Einstellungen-App ausblenden", "Keine empfohlenen Inhalte in den Einstellungen.",
                (CU, CDM, "SubscribedContent-338393Enabled", 0), (CU, CDM, "SubscribedContent-353694Enabled", 0), (CU, CDM, "SubscribedContent-353696Enabled", 0));
            T(c, "startads", R, "Vorschläge im Startmenü ausblenden", "Keine App-Empfehlungen im Startmenü.",
                (CU, CDM, "SystemPaneSuggestionsEnabled", 0), (CU, CDM, "SubscribedContent-338388Enabled", 0), (CU, Adv, "Start_IrisRecommendations", 0));
            T(c, "lockads", R, "Werbung und Fakten auf dem Sperrbildschirm aus", "Keine Hinweise und Werbung auf dem Sperrbildschirm.",
                (CU, CDM, "RotatingLockScreenOverlayEnabled", 0), (CU, CDM, "SubscribedContent-338387Enabled", 0));
            T(c, "welcome", R, "Willkommensseite nach Updates ausschalten", "Kein „Neues in Windows“ nach Updates.",
                (CU, CDM, "SubscribedContent-310093Enabled", 0));
            T(c, "scoobe", R, "„Gerät fertig einrichten“-Hinweise ausschalten", "Keine Aufforderungen, Microsoft-Dienste einzurichten.",
                (CU, @"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0));
            T(c, "accountnotif", R, "Konto-Hinweise im Startmenü ausblenden", "Keine Microsoft-Konto-Werbung im Startmenü.",
                (CU, Adv, "Start_AccountNotifications", 0)).Win11Only = true;
            T(c, "syncads", R, "OneDrive-Werbung im Explorer ausblenden", "Keine Hinweise von Synchronisierungsanbietern im Explorer.",
                (CU, Adv, "ShowSyncProviderNotifications", 0));
            T(c, "widgets", R, "Widgets und Nachrichten ausschalten", "Entfernt Widgets (Windows 11) bzw. „Neuigkeiten und interessante Themen“ (Windows 10).",
                (LM, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0), (LM, Pol + "Windows Feeds", "EnableFeeds", 0));

            // ---------------- Suche ----------------
            c = "Suche & Startmenü";
            T(c, "websearch", R, "Websuche (Bing) in der Windows-Suche ausschalten", "Die Startmenü-Suche durchsucht nur noch deinen PC.",
                (CU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1), (LM, Pol + "Windows Search", "DisableWebSearch", 1), (LM, Pol + "Windows Search", "ConnectedSearchUseWeb", 0));
            T(c, "cortana", R, "Cortana ausschalten", "Deaktiviert den Sprachassistenten Cortana.",
                (LM, Pol + "Windows Search", "AllowCortana", 0));
            T(c, "highlights", R, "Suchhighlights ausschalten", "Keine Tagesthemen und Bilder im Suchfeld.",
                (LM, Pol + "Windows Search", "EnableDynamicContentInWSB", 0));
            T(c, "cloudsearch", L, "Cloud-Inhalte nicht durchsuchen", "Die Suche zeigt keine Ergebnisse aus OneDrive/Outlook.",
                (LM, Pol + "Windows Search", "AllowCloudSearch", 0));
            T(c, "recentdocs", L, "Zuletzt verwendete Dateien nicht anzeigen", "Startmenü und Sprunglisten zeigen keine zuletzt geöffneten Dateien.",
                (CU, Adv, "Start_TrackDocs", 0));

            // ---------------- Aktivitäten ----------------
            c = "Aktivitäten & Zwischenablage";
            T(c, "activity", R, "Aktivitätsverlauf ausschalten", "Windows sammelt und sendet keinen Aktivitätsverlauf.",
                (LM, Pol + "System", "EnableActivityFeed", 0), (LM, Pol + "System", "PublishUserActivities", 0), (LM, Pol + "System", "UploadUserActivities", 0));
            T(c, "clipsync", R, "Zwischenablage nicht zwischen Geräten synchronisieren", "Kopiertes bleibt auf diesem PC.",
                (LM, Pol + "System", "AllowCrossDeviceClipboard", 0));
            T(c, "cliphist", N, "Zwischenablage-Verlauf ausschalten", "Win + V zeigt keinen Verlauf mehr an.",
                (LM, Pol + "System", "AllowClipboardHistory", 0));
            T(c, "settingsync", L, "Einstellungen nicht mit dem Microsoft-Konto synchronisieren", "Design, Kennwörter und Spracheinstellungen werden nicht übertragen.",
                (LM, Pol + "SettingSync", "DisableSettingSync", 2), (LM, Pol + "SettingSync", "DisableSettingSyncUserOverride", 1));

            // ---------------- App-Berechtigungen ----------------
            c = "App-Berechtigungen";
            void P(string id, Level lvl, string what, string name) => T(c, id, lvl, "Apps den Zugriff auf " + what + " verweigern", "Gilt für Apps aus dem Microsoft Store und Windows-Apps.", (LM, Pol + "AppPrivacy", name, 2));
            P("app_diag", R, "Diagnoseinfos anderer Apps", "LetAppsGetDiagnosticInfo");
            P("app_account", R, "Kontoinformationen", "LetAppsAccessAccountInfo");
            P("app_calls", R, "die Anrufliste", "LetAppsAccessCallHistory");
            P("app_messaging", R, "Nachrichten (SMS/MMS)", "LetAppsAccessMessaging");
            P("app_email", L, "E-Mails", "LetAppsAccessEmail");
            P("app_contacts", L, "Kontakte", "LetAppsAccessContacts");
            P("app_calendar", L, "den Kalender", "LetAppsAccessCalendar");
            P("app_tasks", L, "Aufgaben", "LetAppsAccessTasks");
            P("app_notif", L, "Benachrichtigungen", "LetAppsAccessNotifications");
            P("app_motion", R, "Bewegungsdaten", "LetAppsAccessMotion");
            P("app_radios", L, "Funkempfänger (z. B. Bluetooth)", "LetAppsAccessRadios");
            P("app_voice", L, "die Sprachaktivierung", "LetAppsActivateWithVoice");
            P("app_location", L, "den Standort", "LetAppsAccessLocation");
            P("app_camera", N, "die Kamera", "LetAppsAccessCamera");
            P("app_mic", N, "das Mikrofon", "LetAppsAccessMicrophone");
            T(c, "app_background", L, "Apps nicht im Hintergrund laufen lassen", "Store-Apps laufen nur, wenn sie geöffnet sind. Benachrichtigungen können später kommen.",
                (LM, Pol + "AppPrivacy", "LetAppsRunInBackground", 2));
            T(c, "location", L, "Ortungsdienste komplett ausschalten", "Windows und Apps können deinen Standort nicht mehr bestimmen.",
                (LM, Pol + "LocationAndSensors", "DisableLocation", 1));
            T(c, "findmydevice", L, "„Mein Gerät suchen“ ausschalten", "Der Standort des Geräts wird nicht mehr gespeichert.",
                (LM, @"SOFTWARE\Policies\Microsoft\FindMyDevice", "AllowFindMyDevice", 0));

            // ---------------- Edge ----------------
            c = "Microsoft Edge";
            const string Edge = @"SOFTWARE\Policies\Microsoft\Edge";
            T(c, "edge_diag", R, "Edge-Diagnosedaten nicht senden", "Edge sendet keine optionalen Nutzungsdaten.", (LM, Edge, "DiagnosticData", 0));
            T(c, "edge_personal", R, "Personalisierte Werbung in Edge aus", "Browserdaten werden nicht für Werbung genutzt.", (LM, Edge, "PersonalizationReportingEnabled", 0));
            T(c, "edge_shopping", R, "Shopping-Assistent ausschalten", "Keine Preisvergleich- und Gutschein-Einblendungen.", (LM, Edge, "EdgeShoppingAssistantEnabled", 0));
            T(c, "edge_rewards", R, "Microsoft Rewards in Edge ausblenden", "Keine Rewards-Hinweise im Browser.", (LM, Edge, "ShowMicrosoftRewards", 0));
            T(c, "edge_feed", R, "Nachrichten auf der neuen Tab-Seite ausschalten", "Die Startseite zeigt keinen MSN-Feed mehr.", (LM, Edge, "NewTabPageContentEnabled", 0));
            T(c, "edge_background", R, "Edge nicht im Hintergrund laufen lassen", "Spart Arbeitsspeicher: kein Vorstart und kein Hintergrundmodus.", (LM, Edge, "BackgroundModeEnabled", 0), (LM, Edge, "StartupBoostEnabled", 0));
            T(c, "edge_suggest", L, "Suchvorschläge in der Adressleiste aus", "Eingaben werden nicht während des Tippens an die Suchmaschine geschickt.", (LM, Edge, "SearchSuggestEnabled", 0));

            // ---------------- Update & System ----------------
            c = "Windows Update & System";
            T(c, "p2p", R, "Updates nicht an andere PCs im Internet verteilen", "Übermittlungsoptimierung lädt nur direkt von Microsoft.", (LM, Pol + "DeliveryOptimization", "DODownloadMode", 0));
            T(c, "noreboot", R, "Kein automatischer Neustart, solange du angemeldet bist", "Updates warten, bis du selbst neu startest.", (LM, Pol + @"WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1));
            T(c, "remoteassist", R, "Remoteunterstützung ausschalten", "Niemand kann per Remoteunterstützung auf deinen PC zugreifen.", (LM, @"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0));
            T(c, "mapsupdate", R, "Automatische Kartenupdates aus", "Offline-Karten werden nicht im Hintergrund geladen.", (LM, Pol + "Maps", "AutoDownloadAndUpdateMapData", 0), (LM, Pol + "Maps", "AllowUntriggeredNetworkTrafficOnSettingsPage", 0));
            T(c, "wifisense", R, "Nicht automatisch mit vorgeschlagenen Hotspots verbinden", "Kein Verbinden mit offenen Hotspots, die Microsoft vorschlägt.", (LM, @"SOFTWARE\Microsoft\WcmSvc\wifinetworkmanager\config", "AutoConnectAllowedOEM", 0));
            T(c, "gamedvr", L, "Hintergrundaufnahme der Spieleleiste aus", "Spart Leistung in Spielen. Clips lassen sich dann nicht nachträglich speichern.", (LM, Pol + "GameDVR", "AllowGameDVR", 0), (CU, @"System\GameConfigStore", "GameDVR_Enabled", 0));
            T(c, "wudrivers", N, "Keine Treiber über Windows Update installieren", "Treiber musst du dann selbst aktuell halten.", (LM, Pol + "WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1));
            T(c, "onedrive", N, "OneDrive deaktivieren", "OneDrive synchronisiert keine Dateien mehr.", (LM, Pol + "OneDrive", "DisableFileSyncNGSC", 1));

            // ---------------- Sonstiges ----------------
            c = "Sonstiges";
            T(c, "pwreveal", L, "Schaltfläche „Kennwort anzeigen“ ausblenden", "Das Auge-Symbol in Kennwortfeldern wird entfernt.", (LM, Pol + "CredUI", "DisablePasswordReveal", 1));
            T(c, "biometrics", N, "Biometrie (Windows Hello Gesicht/Finger) ausschalten", "Anmelden per Gesicht oder Fingerabdruck geht dann nicht mehr.", (LM, @"SOFTWARE\Policies\Microsoft\Biometrics", "Enabled", 0));
            T(c, "lockcamera", L, "Kamera auf dem Sperrbildschirm ausschalten", "Die Kamera lässt sich nicht vom Sperrbildschirm aus starten.", (LM, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreenCamera", 1));
        }

        public static IEnumerable<Tweak> Visible => All.Where(t => t.Applies);

        /// <summary>Hat Corenook an dieser Einstellung etwas verändert (auch nur teilweise)?</summary>
        public static bool Touched(Tweak t)
        {
            if (Demo) return demoOn.Contains(t.Id);
            if (IsOn(t)) return true;
            var backup = Ini.Load(BackupFile);
            return t.Values.Any(v => backup.Get(v.Key, null) != null);
        }

        static bool restorePointDone;
        /// <summary>Einmal pro Sitzung vor der ersten Änderung einen Wiederherstellungspunkt anlegen.</summary>
        public static bool EnsureRestorePoint(out string message)
        {
            if (restorePointDone) { message = null; return true; }
            bool ok = CreateRestorePoint(out message);
            if (ok) restorePointDone = true;
            return ok;
        }

        static RegistryKey Base(RegistryHive h) => RegistryKey.OpenBaseKey(h, RegistryView.Registry64);

        static object Read(RegVal v)
        {
            try { using (var k = Base(v.Hive).OpenSubKey(v.Path)) return k?.GetValue(v.Name); }
            catch { return null; }
        }

        public static bool IsOn(Tweak t)
        {
            if (Demo) return demoOn.Contains(t.Id);
            foreach (var v in t.Values)
            {
                var cur = Read(v);
                if (cur == null || !Equals(Convert.ToString(cur), Convert.ToString(v.On))) return false;
            }
            return true;
        }

        /// <summary>Schaltet eine Einstellung ein (setzt Werte) oder aus (stellt den gesicherten Originalzustand wieder her).</summary>
        public static bool Set(Tweak t, bool on)
        {
            if (Demo) { if (on) demoOn.Add(t.Id); else demoOn.Remove(t.Id); return true; }
            var backup = Ini.Load(BackupFile);
            bool ok = true;
            foreach (var v in t.Values)
            {
                try
                {
                    if (on)
                    {
                        if (backup.Get(v.Key, null) == null)
                        {
                            var cur = Read(v);
                            backup.Set(v.Key, cur == null ? "absent" : (cur is int || cur is long ? "dword:" : "string:") + Convert.ToString(cur));
                        }
                        using (var k = Base(v.Hive).CreateSubKey(v.Path))
                            k.SetValue(v.Name, v.On, v.Kind);
                    }
                    else
                    {
                        var b = backup.Get(v.Key, "absent");
                        using (var k = Base(v.Hive).CreateSubKey(v.Path))
                        {
                            if (b == "absent") k.DeleteValue(v.Name, false);
                            else if (b.StartsWith("dword:")) k.SetValue(v.Name, int.Parse(b.Substring(6)), RegistryValueKind.DWord);
                            else if (b.StartsWith("string:")) k.SetValue(v.Name, b.Substring(7), RegistryValueKind.String);
                            else if (v.Path.StartsWith(@"SYSTEM\CurrentControlSet\Services")) k.SetValue(v.Name, 3, RegistryValueKind.DWord);
                        }
                        backup.Remove(v.Key); // Originalzustand ist wiederhergestellt – beim nächsten Einschalten neu sichern
                    }
                }
                catch (Exception ex) { ok = false; Log.Write("Datenschutz " + t.Id + ": " + ex.Message); }
            }
            try { backup.Save(BackupFile); } catch { }
            Log.Write("Datenschutz: " + t.Title + " → " + (on ? "an" : "aus") + (ok ? "" : " (teilweise fehlgeschlagen)"));
            return ok;
        }

        /// <summary>Wiederherstellungspunkt über WMI (SystemRestore) anlegen.</summary>
        public static bool CreateRestorePoint(out string message, string description = "Corenook – vor Datenschutz-Änderungen")
        {
            if (Demo) { message = "Demo: Es wurde kein echter Wiederherstellungspunkt erstellt."; return true; }
            try
            {
                using (var cls = new System.Management.ManagementClass(@"\\.\root\default", "SystemRestore", null))
                {
                    var p = cls.GetMethodParameters("CreateRestorePoint");
                    p["Description"] = description;
                    p["RestorePointType"] = 12; p["EventType"] = 100;
                    var r = cls.InvokeMethod("CreateRestorePoint", p, null);
                    int code = Convert.ToInt32(r["ReturnValue"]);
                    message = code == 0 ? "Wiederherstellungspunkt wurde erstellt." : "Windows hat den Wiederherstellungspunkt abgelehnt (Code " + code + "). Ist der Computerschutz für Laufwerk C: eingeschaltet?";
                    return code == 0;
                }
            }
            catch (Exception ex) { message = "Wiederherstellungspunkt nicht möglich: " + ex.Message; return false; }
        }
    }
}
