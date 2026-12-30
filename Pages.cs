using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Taktwerk
{
    internal sealed partial class Dashboard
    {
        private string[][] hardware;
        private const string FortnitePerformance = "-d3d12 -FeatureLevelEs31";


        private void RenderContextRail(string area)
        {
            foreach (Control control in contextRail.Controls.Cast<Control>().ToArray()) control.Dispose();
            contextRail.Visible = area == "Tweaks" || area == "Werkzeuge";
            if (area != "Tweaks" && area != "Werkzeuge") return;
            Place(contextRail, LabelOf(area == "Tweaks" ? "Kategorien" : "Werkzeuge", strong, Blue), 15, 27, 149, 26);
            int y = 62;
            if (area == "Werkzeuge")
            {
                foreach (string view in new[] { "Leistungscheck", "Bibliothek", "Presets", "Reparatur", "Toolbox", "Verlauf", "Einstellungen" })
                {
                    AddContextLink(view, view, 0, y);
                    y += 37;
                }
                return;
            }

            AddContextLink("Tweaks", "Alle Tweaks", 0, y);
            AddContextLink("Gaming","Gaming",0,y+=38);
            AddContextLink("Hintergrund","Hintergrund",0,y+=38);
            AddContextLink("Ethernet","Netzwerk · LAN",0,y+=38);
            AddContextLink("System","System",0,y+=38);
            AddContextLink("CPU","CPU & Energie",0,y+=38);
            AddContextLink("Experimentell","Experimentell",0,y+=38);
            if(section=="Hintergrund" || section=="Ethernet") return;
            var batch=ButtonOf(section=="Gaming" ? "Gaming anwenden" : "Alle Tweaks aktivieren",section=="Gaming" ? (Action)ActivateGaming : ActivateAll,true);
            batch.Font=tiny;
            Place(contextRail,batch,9,y+55,156,42);
        }

        private void AddContextLink(string view, string caption, int indent, int y)
        {
            bool selected = view == section;
            var button = ButtonOf(caption, () => Navigate(view), selected);
            button.Selected = selected;
            button.Font = selected ? strong : body;
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.BackColor = selected ? Accent : contextRail.BackColor;
            button.FlatAppearance.BorderColor = button.BackColor;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(215, 237, 255);
            button.AccessibleName = caption;
            Place(contextRail, button, 10 + indent, y, 154 - indent, 29);
        }

        private void RenderOverview()
        {
            if (hardware == null) hardware = SystemInfo.ReadHardware();
            var top = new TableLayoutPanel { Width = cardWidth, Height = 447, RowCount = 1, ColumnCount = 2 };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            var systemStack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 14, 0) };
            systemStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 279));
            systemStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var profile = InformationPanel("Geräteprofil", hardware.Take(4));
            profile.Margin = new Padding(0, 0, 0, 10);
            var firmware = InformationPanel("Firmware", hardware.Skip(4));
            firmware.Margin = Padding.Empty;
            systemStack.Controls.Add(profile, 0, 0);
            systemStack.Controls.Add(firmware, 0, 1);
            top.Controls.Add(systemStack, 0, 0);
            top.Controls.Add(StatusPanel(), 1, 0);
            AddRow(top);
            AddCard("Gaming-Profil", "Windows-Spielmodus, Hintergrundaufnahme und Fortnite-Grafik gemeinsam anpassen. Für die Spieloptionen Fortnite schließen.",
                Tweaks.Count(e=>e.Gaming)+" direkte Optionen · Vorschau vor dem Anwenden", "Anwenden", ActivateGaming);
            AddCard("Windows-System", "Windows-Bedienung und Explorer direkt anpassen.",
                Tweaks.Count(entry => entry.IsSystem) + " Tweaks", "System", () => Navigate("System"));
            AddCard("Fortnite", "Den offiziellen Performance-Modus und die passende Grafik-Konfiguration finden.",
                "Epic Games", "Fortnite", () => Navigate("Fortnite"));
        }

        private Panel InformationPanel(string headingText, IEnumerable<string[]> lines)
        {
            var surface = new RoundedSurface { Dock = DockStyle.Fill };
            Place(surface, LabelOf(headingText, heroHeading, Ink), 20, 15, 270, 37);
            int y = 62;
            foreach (string[] line in lines)
            {
                var name = LabelOf(line[0], tiny, Blue);
                var value = LabelOf(line[1], strong, Ink);
                var sub = LabelOf(line[2], tiny, Subtle);
                value.AutoEllipsis = true;
                Place(surface, name, 23, y + 3, 92, 24);
                Place(surface, value, 117, y, 300, 23);
                Place(surface, sub, 117, y + 23, 300, 20);
                surface.Resize += (sender, e) => { value.Width = Math.Max(30, surface.Width - 137); sub.Width = value.Width; };
                y += 52;
            }
            return surface;
        }

        private Panel StatusPanel()
        {
            int active = ResourceProbe.MemoryUsed();
            int direct = Tweaks.Count();
            var surface = new RoundedSurface { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var headingLabel = LabelOf("Arbeitsspeicher", strong, Blue);
            var number = LabelOf(active < 0 ? "–" : active.ToString(), statFont, Ink);
            var caption = LabelOf("% belegt", tiny, Subtle);
            foreach (Label label in new[] { headingLabel, number, caption }) label.TextAlign = ContentAlignment.MiddleCenter;
            var stats = LabelOf(ResourceProbe.Space() + "\n" + snapshot.Count(t=>t.Active) + " von " + direct + " Tweaks aktiv", body, Ink);
            stats.TextAlign = ContentAlignment.MiddleCenter;
            var apply = ButtonOf("Alle Tweaks aktivieren", ActivateAll, true);
            var check = ButtonOf("Leistungscheck öffnen", () => Navigate("Leistungscheck"), false);
            var open = ButtonOf("Verlauf öffnen", () => Navigate("Verlauf"), false);
            surface.Paint += (sender, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var ring = new Rectangle(surface.Width / 2 - 61, 78, 122, 122);
                using (var pale = new Pen(Rail, 9)) e.Graphics.DrawEllipse(pale, ring);
                if (active > 0)
                    using (var progress = new Pen(Blue, 9))
                    {
                        progress.StartCap = progress.EndCap = LineCap.Round;
                        e.Graphics.DrawArc(progress, ring, -90, Math.Min(360f, 360f * active / 100));
                    }
            };
            Action layout = () =>
            {
                int width = Math.Max(100, surface.Width - 20);
                Place(surface, headingLabel, 10, 30, width, 27);
                Place(surface, number, 10, 104, width, 46);
                Place(surface, caption, 8, 151, width + 4, 25);
                Place(surface, stats, 10, 210, width, 62);
                Place(surface, apply, 14, 277, width - 8, 46);
                Place(surface, check, 14, 332, width - 8, 37);
                Place(surface, open, 14, 378, width - 8, 37);
                surface.Invalidate();
            };
            surface.Resize += (sender, e) => layout();
            layout();
            return surface;
        }

        private void RenderFortnite()
        {
            AddCard("Gaming-Profil anwenden","Reduziert Grafikdetails in Fortnite und passt die Windows-Spieloptionen an. Vor der Bestätigung siehst du alle betroffenen Werte. Schließe das Spiel zuerst.","Nur Gaming · Mit Rücknahme","Anwenden",ActivateGaming);
            AddLogCard();
            AddCard("Bubble Builds · Grafikprofil testen",
                "Setzt bei geschlossenem Fortnite DX12-Performance und die niedrige Mesh-Stufe in deinem lokalen Renderprofil. Eine Sicherung ermöglicht die Rücknahme. Die sichtbare Bauoptik bestimmt die installierte Fortnite-Version.",
                "Optik und Bildzeiten vergleichen · Mit Sicherung", "Anwenden", () => ChangeFortniteProfile(false));
            AddCard("DX12-Performance als Startoption",
                "Falls Fortnite den Rendering-Modus nicht speichert, empfiehlt Epic diese Startoption. Epic Games Launcher → Bibliothek → Fortnite → Verwalten → Startoptionen. Alte widersprüchliche Render-Argumente dort entfernen und anschließend einfügen.",
                FortnitePerformance, "Kopieren", () =>
                {
                    try { Clipboard.SetText(FortnitePerformance); note.Text = "Offizielle Performance-Startoption kopiert."; }
                    catch (Exception ex) { ShowError(ex); }
                });
            AddCard("Lokal gespeichertes Renderprofil", FortniteProfile.Describe(),
                "Dateistand · den aktiven Spielmodus zeigt Fortnite im Spiel", "Aktualisieren", Render);
            if (File.Exists(FortniteProfile.BackupFile))
                AddCard("Vorheriges Fortnite-Renderprofil wiederherstellen",
                    "Stellt nur die von itsNico bearbeiteten Grafikeinträge aus der Sicherung wieder her.",
                    "Lokale Fortnite-Sicherung", "Rückgängig", () => ChangeFortniteProfile(true));
            AddCard("Fortnite für stabile Bildzeiten abstimmen",
                "Teste FPS-Limit, Auflösung und Eingabeverzögerung auf derselben Kreativ-Insel. Simple Build und Simple Edit ändern die Bedienung beim Bauen und Editieren.",
                "Epic-Einstellungen für PC", "Tipps öffnen",
                () => OpenGuide("https://store.epicgames.com/news/fortnite-on-pc-best-settings-for-competitive-play-in-2026?lang=en-US"));
        }

        private void ChangeFortniteProfile(bool restore)
        {
            string caption = restore ? "Fortnite-Renderprofil zurücknehmen" : "Bubble Builds anwenden";
            string text = restore ? "Die vorherigen Grafikeinträge wiederherstellen?" :
                "Fortnite muss geschlossen sein. itsNico sichert die Datei und setzt das Renderprofil auf DX12-Performance mit niedrigen Meshes. Änderung anwenden?";
            if (MessageBox.Show(this, text, caption, MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            try
            {
                bool changed = true;
                if (restore) FortniteProfile.Restore();
                else changed = FortniteProfile.Apply();
                Render();
                note.Text = restore ? "Vorheriges Fortnite-Renderprofil wiederhergestellt."
                    : changed ? "Renderprofil gespeichert. Starte Fortnite und prüfe die Optik im Spiel."
                    : "Diese Renderwerte sind bereits gespeichert.";
            }
            catch (FileNotFoundException)
            {
                ShowError(new InvalidOperationException("Fortnite hat noch keine lokale Einstellungsdatei angelegt. Starte es einmal und schließe es anschließend."));
            }
            catch (DirectoryNotFoundException)
            {
                ShowError(new InvalidOperationException("Der lokale Fortnite-Konfigurationsordner fehlt. Starte Fortnite einmal und schließe es anschließend."));
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void OpenGuide(string url)
        {
            try { WindowsSettings.Open(new Entry("Wartung|guide|Anleitung| |guide|" + url)); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void OpenTikTok()
        {
            try { Process.Start(new ProcessStartInfo("https://www.tiktok.com/@itsnicoxfn") { UseShellExecute = true }); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void RenderRepair()
        {
            AddCard("Änderungen kontrollieren",
                "Vergleicht die zuletzt von itsNico gesetzten Werte mit dem aktuellen Windows-Zustand. Abweichungen erscheinen im Bericht.",
                "Lesender Vergleich · " + history.Active.Select(change => change.Group).Distinct().Count() + " gespeicherte Einstellungen",
                "Prüfen", CheckRepairs);
            AddCard("Gespeicherte Änderung zurücknehmen",
                "Im Verlauf kannst du den gespeicherten vorherigen Wert wiederherstellen.",
                "itsNico", "Verlauf öffnen", () => Navigate("Verlauf"));
            AddEntry(entries.Single(entry => entry.Id == "troubleshoot"));
            AddEntry(entries.Single(entry => entry.Id == "driver-restore"));
            AddCard("Windows-Systemdateien prüfen",
                "Microsoft beschreibt die Reparatur von Windows-Systemdateien mit DISM und Systemdatei-Überprüfung.",
                "Windows-Wiederherstellung", "Anleitung", () => OpenGuide("https://support.microsoft.com/en-us/windows/experience/backup-recovery/using-system-file-checker-in-windows"));
        }

        private async void CheckRepairs()
        {
            if (toolBusy) return;
            toolBusy = true;
            note.Text = "itsNico gleicht gespeicherte Werte ab.";
            var latest = history.Active.GroupBy(change => change.Group).Select(group => group.First()).ToList();
            try
            {
                string text = await Task.Run(() =>
                {
                    if (latest.Count == 0) return "Im lokalen Verlauf sind keine Änderungen zum Prüfen gespeichert.";
                    var windows = new WindowsSettings();
                    var report = new List<string>();
                    foreach (Change change in latest)
                    {
                        Entry entry = entries.FirstOrDefault(item => item.Id == change.EntryId);
                        if (entry == null) continue;
                        try
                        {
                            string current = windows.Read(entry.WithScheme(change.Scheme));
                            report.Add((current == change.After ? "Stimmt überein   " : "Weicht ab        ") + entry.Title);
                        }
                        catch (Exception ex) { report.Add(entry.Title + " · Prüfung nicht möglich: " + ex.Message); }
                    }
                    return String.Join(Environment.NewLine, report);
                });
                if (!IsDisposed) { note.Text = "Prüfung abgeschlossen."; ShowReport("Gespeicherte Änderungen prüfen", text); }
            }
            finally { toolBusy = false; }
        }

        private void RenderSettings()
        {
            AddEntry(entries.Single(entry => entry.Id == "installed"));
            AddCard("Kernisolierung", "Windows-Sicherheit zeigt dir die Speicherintegrität. Für FPS-Tests bleiben die Schutzfunktionen unverändert.", "Windows-Sicherheit", "Öffnen", () =>
            {
                try { Process.Start(new ProcessStartInfo("windowsdefender://coreisolation") { UseShellExecute=true }); }
                catch(Exception ex) { ShowError(ex); }
            });
            AddEntry(entries.Single(entry => entry.Id == "updates"));
            AddEntry(entries.Single(entry => entry.Id == "system"));
            AddCard("itsNico-Datenordner", "Enthält den lokalen Verlauf und Sicherungen.",
                "Lokale Daten", "Öffnen", () =>
                {
                    try
                    {
                        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Taktwerk");
                        Directory.CreateDirectory(folder);
                        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
                    }
                    catch (Exception ex) { ShowError(ex); }
                });
        }
    }

    internal sealed class RoundedSurface : Panel
    {
        public RoundedSurface()
        {
            BackColor = Color.White;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var bounds = new Rectangle(0, 0, Math.Max(2, Width - 1), Math.Max(2, Height - 1));
            int diameter = Math.Min(22, Math.Min(bounds.Width, bounds.Height));
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(242, 248, 254));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            {
                path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
                path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
                path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
                path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
                path.CloseFigure();
                using (var fill = new SolidBrush(BackColor)) e.Graphics.FillPath(fill, path);
                using (var outline = new Pen(Color.FromArgb(207, 226, 242))) e.Graphics.DrawPath(outline, path);
            }
        }
    }
}
