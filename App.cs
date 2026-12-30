using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace Taktwerk
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
#if TEST_BUILD
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
#endif
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
#if TEST_BUILD
            string mode = args.FirstOrDefault();
            if (mode == "--license-check")
            {
                try
                {
                    LicenseClient.Verify(new Uri(args[1]), args[2], args[3]);
                    File.WriteAllText(args[4], "OK");
                }
                catch (Exception ex) { File.WriteAllText(args[4], ex.Message); Environment.ExitCode = 1; }
                return;
            }
            if (mode == "--activation-preview")
            {
                using (var gate = new LicenseDialog())
                {
                    gate.ShowInTaskbar = false;
                    gate.Show();
                    Application.DoEvents();
                    using (var image = new Bitmap(gate.Width, gate.Height))
                    {
                        gate.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
                        image.Save(args[1]);
                    }
                }
                return;
            }
            var entries = Entry.Load();
            if (mode == "--test") { Checks.Run(entries, args[1]); return; }
            if (mode == "--preview")
            {
                using (var preview = new Dashboard(entries, new History(args[1] + ".xml", new WindowsSettings())))
                {
                    preview.ShowInTaskbar = false;
                    preview.Show();
                    Application.DoEvents();
                    if (args.Length > 2 && args[2]!="Batch" && args[2]!="GameBatch") preview.Navigate(args[2]);
                    if (args.Length>2 && (args[2]=="Batch" || args[2]=="GameBatch")) { try { preview.PreviewBatch(args[1],args[2]=="GameBatch"); } catch(Exception ex) { File.WriteAllText(args[1]+".err",ex.ToString()); } return; }
                    Application.DoEvents();
                    using (var image = new Bitmap(preview.Width, preview.Height))
                    {
                        preview.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
                        image.Save(args[1]);
                    }
                }
                return;
            }
#endif

            string user = WindowsIdentity.GetCurrent().User.Value;
            bool first;
            using (var mutex = new Mutex(true, @"Local\Taktwerk-" + user, out first))
            {
                if (!first)
                {
                    MessageBox.Show("itsNico ist in dieser Sitzung bereits geöffnet.", "itsNico");
                    return;
                }
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Taktwerk", "aenderungen.xml");
                try
                {
                    using (var gate = new LicenseDialog())
                        if (gate.ShowDialog() != DialogResult.OK) return;
                    Application.Run(new Dashboard(Entry.Load(), new History(data, new WindowsSettings())));
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "itsNico", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }
    }

    internal sealed class LiveScrollPanel : FlowLayoutPanel
    {
        protected override void WndProc(ref Message m)
        {
            const int WM_VSCROLL = 0x115, SB_THUMBTRACK = 5;
            // WinForms can defer thumb tracking when Windows disables full-window dragging.
            // All paginated views fit in the 16-bit pixel range of WM_VSCROLL.
            if (m.Msg == WM_VSCROLL && m.LParam == IntPtr.Zero
                && (m.WParam.ToInt64() & 0xffff) == SB_THUMBTRACK
                && VerticalScroll.Visible && VerticalScroll.Maximum <= ushort.MaxValue)
            {
                int y = (int)((m.WParam.ToInt64() >> 16) & 0xffff);
                if (-AutoScrollPosition.Y != y)
                {
                    AutoScrollPosition = new Point(-AutoScrollPosition.X, y);
                    Update();
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }
    }

    internal sealed partial class Dashboard : Form
    {
        private static readonly Color Ink = Color.FromArgb(21, 42, 69);
        private static readonly Color Subtle = Color.FromArgb(71, 96, 123);
        private static readonly Color Paper = Color.FromArgb(242, 248, 254);
        private static readonly Color Night = Color.FromArgb(17, 47, 82);
        private static readonly Color SideText = Color.FromArgb(67, 94, 122);
        private static readonly Color Accent = Color.FromArgb(183, 223, 251);
        private static readonly Color Blue = Color.FromArgb(29, 100, 160);
        private static readonly Color Line = Color.FromArgb(207, 226, 242);
        private static readonly Color Rail = Color.FromArgb(230, 242, 253);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, string text);

        private readonly List<Entry> entries;
        private readonly History history;
        private readonly Panel sidebar, page, contextRail;
        private readonly FlowLayoutPanel rows;
        private readonly Label title, subtitle, note, count, breadcrumb;
        private readonly Button previousPage, nextPage;
        private readonly Panel filters;
        private readonly TextBox search;
        private readonly ComboBox category, mode;
        private readonly HashSet<string> detected;
        private readonly Dictionary<string, string> searchBySection = new Dictionary<string, string>();
        private readonly bool hasHybridCpu;
        private readonly Dictionary<string, Button> nav = new Dictionary<string, Button>();
        private string section = "Übersicht";
        private int cardWidth;
        private const int PageSize = 32;
        private int resultPage;
        private bool building, toolBusy;
        private readonly Font strong = new Font("Segoe UI", 10f, FontStyle.Bold);
        private readonly Font body = new Font("Segoe UI", 10f);
        private readonly Font tiny = new Font("Segoe UI", 9f);
        private readonly Font heading = new Font("Segoe UI Semibold", 27f);
        private readonly Font heroHeading = new Font("Segoe UI Semibold", 20f);
        private readonly Font brandFont = new Font("Segoe UI Semibold", 17f);
        private readonly Font statFont = new Font("Segoe UI Semibold", 23f);

        public Dashboard(List<Entry> entries, History history)
        {
            this.entries = entries; this.history = history;
            hasHybridCpu = ProcessorSettings.HasDifferentEfficiencyClasses();
            Text = "itsNico · Utility 1.0";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1350, 850);
            MinimumSize = new Size(1050, 690);
            AutoScaleMode = AutoScaleMode.None;
            Font = body;
            BackColor = Paper;
            KeyPreview = true;
            KeyDown += (sender, e) =>
            {
                if (e.Control && e.KeyCode == Keys.F)
                {
                    if (!IsCatalog) Navigate("Tweaks");
                    search.Focus(); search.SelectAll(); e.SuppressKeyPress = true;
                }
            };

            page = new Panel { Dock = DockStyle.Fill, BackColor = Paper };
            sidebar = new Panel { Dock = DockStyle.Left, Width = 244, BackColor = Rail };
            contextRail = new Panel { Dock = DockStyle.Left, Width = 174, BackColor = Color.FromArgb(235, 246, 255), Visible = false };
            Controls.Add(page);
            Controls.Add(contextRail);
            Controls.Add(sidebar);
            AddSidebar();

            title = LabelOf("", heading, Ink);
            subtitle = LabelOf("", body, Subtle);
            note = LabelOf("", tiny, Subtle);
            count = LabelOf("", tiny, Subtle);
            breadcrumb = LabelOf("", tiny, Blue);
            previousPage = ButtonOf("‹ Zurück", () => { resultPage--; Render(); }, false);
            nextPage = ButtonOf("Weiter ›", () => { resultPage++; Render(); }, false);
            page.Controls.AddRange(new Control[] { title, subtitle, note, count, breadcrumb, previousPage, nextPage });

            filters = new Panel { BackColor = Paper };
            search = new TextBox { Font = body, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Tweaks suchen" };
            search.HandleCreated += (sender, e) => SendMessage(search.Handle, 0x1501, IntPtr.Zero, "Tweaks suchen");
            category = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Kategorie" };
            category.Items.Add("Alle Kategorien");
            category.SelectedIndex = 0;
            mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Aktionstyp" };
            mode.Items.AddRange(new object[] { "Alle", "Noch offen", "Bereits aktiv", "Von itsNico gesetzt", "Leistung prüfen" });
            mode.SelectedIndex = 0;
            detected = GraphicsAdapters.DetectVendors();
            filters.Controls.AddRange(new Control[] { search, category, mode });
            page.Controls.Add(filters);
            search.TextChanged += (sender, e) => FilterChanged();
            category.SelectedIndexChanged += (sender, e) => FilterChanged();
            mode.SelectedIndexChanged += (sender, e) => FilterChanged();

            rows = new LiveScrollPanel
            {
                AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Paper,
                Padding = new Padding(0, 0, 11, 0), TabStop = false
            };
            page.Controls.Add(rows);
            page.Resize += (sender, e) => LayoutPage();
            Navigate("Übersicht");
        }

        private void AddSidebar()
        {
            var mark = new Panel { Location = new Point(17, 27), Size = new Size(38, 38), BackColor = Rail };
            mark.Paint += (sender, e) =>
            {
                if (Icon != null) e.Graphics.DrawIcon(Icon, mark.ClientRectangle);
            };
            sidebar.Controls.Add(mark);
            sidebar.Controls.Add(new IceMark(this, sidebar));
            Place(sidebar, LabelOf("itsNico", brandFont, Ink), 59, 24, 120, 30);
            Place(sidebar, LabelOf("Utility 1.0", tiny, SideText), 61, 55, 110, 22);
            var border = new Panel { BackColor = Line };
            Place(sidebar, border, 16, 111, 212, 1);
            string[] names = { "Übersicht", "Tweaks", "Fortnite", "Werkzeuge" };
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                var button = ButtonOf(name, () => Navigate(name), false);
                button.Section = name;
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.AccessibleName = name;
                Place(sidebar, button, 12, 129 + i * 48, 220, 40);
                nav.Add(name, button);
            }

            var system = LabelOf("Windows " + (Environment.OSVersion.Version.Build >= 22000 ? "11" : "10") +
                "  ·  Build " + Environment.OSVersion.Version.Build, tiny, SideText);
            var tiktok = ButtonOf("♪   TikTok · @itsnicoxfn", OpenTikTok, false);
            tiktok.Font = tiny;
            tiktok.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            Place(sidebar, tiktok, 13, ClientSize.Height - 92, 218, 35);
            system.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            Place(sidebar, system, 17, ClientSize.Height - 46, 212, 28);
        }

        public void Navigate(string view)
        {
            if (view == "Werkzeuge") view = "Reparatur";
            bool changed = view != section;
            if (changed)
            {
                if (IsCatalog) searchBySection[section] = search.Text;
                string text;
                building = true;
                search.Text = searchBySection.TryGetValue(view, out text) ? text : "";
                building = false;
            }
            section = view;
            resultPage = 0;
            snapshot=TweakState.Scan(entries,new WindowsSettings());
            string activeArea = IsToolView ? "Werkzeuge" : (IsCatalog || section=="Hintergrund" || section=="Ethernet") ? "Tweaks" : section;
            foreach (var item in nav)
            {
                bool active = item.Key == activeArea;
                ((RoundedButton)item.Value).Selected = active;
                item.Value.BackColor = Rail;
                item.Value.Invalidate();
                item.Value.ForeColor = active ? Night : Ink;
                item.Value.FlatAppearance.BorderColor = item.Value.BackColor;
                item.Value.FlatAppearance.MouseOverBackColor = active ? Accent : Color.FromArgb(213, 235, 252);
            }
            RenderContextRail(activeArea);
            string label = section == "Apps" ? "Debloat" : section;
            breadcrumb.Text = activeArea == section ? "itsNico  /  " + label : activeArea + "  /  " + label;
            title.Text = section == "Übersicht" ? "Dein PC im Überblick" : label;
            subtitle.Text = section == "Übersicht" ? "Hardware, BIOS und deine Windows-Änderungen."
                : section == "Tweaks" ? "Direkt anwendbare Einstellungen. Einzelne Änderungen kannst du im Verlauf zurücknehmen."
                : section == "Bibliothek" ? "Windows-Verknüpfungen, Anleitungen, Diagnosen und Vergleichswerte."
                : section == "System" ? "Windows-Bedienung, Explorer und Anzeige."
                : section == "Ethernet" ? "Treiberoptionen einzeln testen. Änderungen unterbrechen kurz das LAN und bleiben nach Neustarts erhalten."
                : section == "Hintergrund" ? "Wähle eine laufende App. Die Änderung gilt nur bis zum Beenden von itsNico oder der App."
                : section == "Gaming" ? "Windows und Fortnite direkt anpassen. Schließe Fortnite vor Änderungen am Spielprofil."
                : section == "CPU" ? "Energieoptionen im aktuellen Plan für den Netzbetrieb."
                : section == "Experimentell" ? "Eingabe und Darstellung einzeln anpassen."
                : section == "Presets" ? "Wechsle zwischen verfügbaren Windows-Energiesparplänen."
                : section == "Fortnite" ? "Build-Optik, Latenz und Bildrate mit den aktuellen Epic-Optionen abstimmen."
                : section == "Leistungscheck" ? "Miss dieselbe Szene vor und nach genau einer Änderung."
                : section == "Reparatur" ? "Prüfe gespeicherte Änderungen oder öffne die Windows-Wiederherstellung."
                : section == "Toolbox" ? "Öffne Windows-Verwaltung und Diagnose direkt aus itsNico."
                : section == "Einstellungen" ? "Windows-Updates und die lokalen itsNico-Daten."
                : "Sieh nach, welche Änderungen itsNico gespeichert hat, und nimm sie einzeln zurück.";
            filters.Visible = IsCatalog;
            category.Visible = section == "Tweaks" || section=="Bibliothek";
            mode.Visible = HasModeFilter;
            if(changed)
            {
                building=true;
                category.Items.Clear();
                category.Items.Add("Alle Kategorien");
                var options=section=="Bibliothek" ? entries.Where(x=>!x.Editable) : Tweaks;
                category.Items.AddRange(options.Select(x=>x.Category).Distinct().Cast<object>().ToArray());
                category.SelectedIndex=0;
                mode.Items.Clear();
                mode.Items.AddRange(section=="Bibliothek" ? new object[]{"Alle","Leistung prüfen"} : new object[]{"Alle","Noch offen","Bereits aktiv","Von itsNico gesetzt"});
                mode.SelectedIndex=0;
                building=false;
            }
            note.Text = "";
            LayoutPage();
            Render();
        }

        private bool IsCatalog { get { return section=="Bibliothek" || section=="Tweaks" || section=="System" || section=="Gaming" || section=="CPU" || section=="Experimentell"; } }
        private bool IsToolView { get { return section=="Bibliothek" || section=="Presets" || section=="Leistungscheck" || section=="Reparatur" || section=="Toolbox" || section=="Verlauf" || section=="Einstellungen"; } }
        private bool HasModeFilter { get { return IsCatalog; } }

        private void FilterChanged()
        {
            if (building) return;
            resultPage = 0;
            Render();
        }

        private void LayoutPage()
        {
            if (rows == null || page.Width < 360) return;
            int width = Math.Min(1100, page.ClientSize.Width - 60);
            int left = (page.ClientSize.Width - width) / 2;
            Place(page, breadcrumb, left + 2, 20, width, 23);
            Place(page, title, left, 45, width, 55);
            Place(page, subtitle, left + 2, 103, width, 27);
            Place(page, filters, left + 2, 144, width, 35);
            bool grouped=section=="Tweaks" || section=="Bibliothek";
            int searchWidth = width - (grouped ? 398 : 225);
            Place(filters, search, 0, 3, searchWidth, 27);
            Place(filters, category, searchWidth + 12, 3, 184, 27);
            Place(filters, mode, searchWidth + (grouped ? 208 : 12), 3, 176, 27);

            int top = IsCatalog ? 222 : 145;
            count.Visible = IsCatalog;
            Place(page, count, left + 2, 188, width - 190, 26);
            Place(page, previousPage, left + width - 180, 181, 85, 29);
            Place(page, nextPage, left + width - 89, 181, 85, 29);
            Place(page, rows, left, top, width + 12, Math.Max(20, page.Height - top - 45));
            Place(page, note, left + 2, page.Height - 36, width, 30);

            int newWidth = rows.ClientSize.Width - 27;
            if (newWidth != cardWidth)
            {
                cardWidth = newWidth;
                foreach (Control row in rows.Controls) row.Width = cardWidth;
            }
        }

        private void Render()
        {
            if (rows == null || building) return;
            building = true;
            var tweakButton=(RoundedButton)nav["Tweaks"];
            if(section=="Übersicht" || (IsCatalog && section!="Bibliothek")) snapshot=TweakState.Scan(entries,new WindowsSettings());
            tweakButton.Badge=snapshot.Count(s=>s.Active)+"/"+Tweaks.Count();
            tweakButton.AccessibleDescription="Aktive / verfügbare Tweaks · "+tweakButton.Badge;
            tweakButton.Invalidate();
            rows.SuspendLayout();
            try
            {
                foreach (Control row in rows.Controls.Cast<Control>().ToArray()) row.Dispose();
                previousPage.Visible = nextPage.Visible = false;
                if (section == "Übersicht") RenderOverview();
                else if (section == "Hintergrund") RenderSession();
                else if (section == "Ethernet") RenderEthernet();
                else if (section == "Verlauf") RenderHistory();
                else if (section == "Fortnite") RenderFortnite();
                else if (section == "Leistungscheck") RenderPerformance();
                else if (section == "Reparatur") RenderRepair();
                else if (section == "Einstellungen") RenderSettings();
                else
                {
                    var entriesInView = section == "Presets" ? entries.Where(entry => entry.Kind == "power")
                        : section == "Toolbox" ? entries.Where(entry => entry.Kind == "tool" || entry.Category == "Wartung")
                        : section == "Bibliothek" ? entries.Where(entry=>!entry.Editable)
                        : section == "Gaming" ? Tweaks.Where(entry=>entry.Gaming)
                        : section == "CPU" ? Tweaks.Where(entry=>entry.Category=="CPU & Energie" || entry.LimitFix)
                        : section == "System" ? Tweaks.Where(entry=>entry.IsSystem)
                        : section == "Experimentell" ? Tweaks.Where(entry=>entry.Category==section)
                        : Tweaks;
                    if(IsCatalog && section!="Bibliothek") entriesInView=entriesInView.OrderByDescending(e=>snapshot.Any(t=>t.Item.Id==e.Id && t.Pending)).ThenByDescending(e=>e.Gaming);
                    var list = (IsCatalog ? entriesInView.Where(Matches) : entriesInView).ToList();
                    count.Text = list.Count + " von " + entriesInView.Count() + " Einträgen";
                    if (list.Count == 0) AddCard("Keine Treffer", "Ändere den Suchbegriff oder setze die Filter zurück.",
                        null, "Filter zurücksetzen", ResetFilters);
                    int pageCount = Math.Max(1, (list.Count + PageSize - 1) / PageSize);
                    resultPage = Math.Max(0, Math.Min(pageCount - 1, resultPage));
                    if (pageCount > 1)
                    {
                        count.Text += "  ·  Seite " + (resultPage + 1) + "/" + pageCount;
                        previousPage.Visible = nextPage.Visible = IsCatalog;
                        previousPage.Enabled = resultPage > 0;
                        nextPage.Enabled = resultPage + 1 < pageCount;
                    }
                    foreach (Entry entry in IsCatalog ? list.Skip(resultPage * PageSize).Take(PageSize) : list) AddEntry(entry);
                }
            }
            finally
            {
                rows.ResumeLayout(true);
                rows.AutoScrollPosition = new Point(0, 0);
                building = false;
            }
        }

        internal void CheckNavigation()
        {
#if TEST_BUILD
            ShowInTaskbar = false;
            Opacity = 0;
            Show();
#endif
            Navigate("Leistungscheck");
            if (rows.Controls.Count < 4) throw new InvalidOperationException("Leistungscheck fehlt.");
            Navigate("Tweaks");
            if (rows.Controls.Count != Math.Min(PageSize,Tweaks.Count()) || Tweaks.Any(e=>!e.Editable || e.Kind=="power") || rows.Controls.Cast<Control>().Any(r=>r.Controls.OfType<Button>().Any(b=>b.Text=="Öffnen")))
                throw new InvalidOperationException("Vollständiger Katalog fehlt.");
#if TEST_BUILD
            int initial = rows.Controls[0].Top;
            foreach (int y in new[] { 70, 510, 150, 0 })
            {
                SendMessage(rows.Handle, 0x115, new IntPtr((y << 16) | 5), null);
                if (rows.AutoScrollPosition.Y != -y || rows.Controls[0].Top != initial - y)
                    throw new InvalidOperationException("Live-Scroll fehlgeschlagen bei " + y);
            }
            SendMessage(rows.Handle, 0x115, new IntPtr(8), null);
#endif
            search.Text="Mikrofonzugriff";
            if(!count.Text.StartsWith("0 von ")) throw new InvalidOperationException("Manuelle Einträge in Tweaks.");
            ResetFilters();
            mode.SelectedIndex=1;
            if(!count.Text.StartsWith(snapshot.Count(t=>t.Pending)+" von ")) throw new InvalidOperationException("Offene Tweaks");
            Navigate("Hintergrund");
            if(rows.Controls.Count<1) throw new InvalidOperationException("Sitzungsoptionen fehlen.");
            Navigate("Ethernet");
            if(rows.Controls.Count<1) throw new InvalidOperationException("LAN-Ansicht fehlt.");
            Navigate("Gaming");
            if(!count.Text.StartsWith(Tweaks.Count(e=>e.Gaming)+" von ")) throw new InvalidOperationException("Gaming-Filter");
            Navigate("System");
            if(!count.Text.StartsWith(Tweaks.Count(e=>e.IsSystem)+" von ")) throw new InvalidOperationException("Systemfilter");
            Navigate("Experimentell");
            if(Tweaks.Count(t=>t.Category=="Experimentell")!=rows.Controls.Count) throw new InvalidOperationException("Experimentell");
            Navigate("Bibliothek");
            if(!count.Text.StartsWith(entries.Count(e=>!e.Editable)+" von ")) throw new InvalidOperationException("Bibliothek");
            mode.SelectedIndex=1;
            if(!count.Text.StartsWith(entries.Count(e=>!e.Editable && PerformanceCandidate(e))+" von ")) throw new InvalidOperationException("Leistungsfilter");
            Navigate("Presets");
            if(rows.Controls.Count!=3) throw new InvalidOperationException("Pläne");
            Navigate("Fortnite");
            if (rows.Controls.Count != (File.Exists(FortniteProfile.BackupFile) ? 7 : 6)) throw new InvalidOperationException("Fortnite-Bereich unvollständig.");
            Navigate("Werkzeuge");
            if (section != "Reparatur" || rows.Controls.Count < 4) throw new InvalidOperationException("Werkzeuge unvollständig.");
            Navigate("Verlauf");
            if (rows.Controls.Count != 1) throw new InvalidOperationException("Leerer Verlauf fehlerhaft.");
        }

        private bool PerformanceCandidate(Entry entry)
        {
            if (entry.LimitFix) return true;
            if (!entry.TestCandidate) return false;
            if (entry.Id=="windowed" && Environment.OSVersion.Version.Build<22000) return false;
            if (entry.Id=="graphics" && detected.Count==1) return false;
            foreach(string brand in new[] {"NVIDIA","AMD","Intel"})
                if (entry.Vendor==brand || entry.Id.StartsWith("ov-"+brand.ToLowerInvariant()+"-"))
                    return detected.Count==0 || detected.Contains(brand);
            return true;
        }

        private bool Matches(Entry entry)
        {
            if ((section=="Tweaks" || section=="Bibliothek") && category.SelectedIndex>0 && entry.Category!=(string)category.SelectedItem) return false;
            if(section=="Bibliothek") { if(mode.SelectedIndex==1 && !PerformanceCandidate(entry)) return false; }
            else
            {
                var state=snapshot.Single(t=>t.Item.Id==entry.Id);
                if(mode.SelectedIndex==1 && !state.Pending) return false;
                if(mode.SelectedIndex==2 && !state.Active) return false;
                if(mode.SelectedIndex==3 && !history.Active.Any(c=>c.EntryId==entry.Id && c.Group==entry.Group && c.After==state.Before)) return false;
            }
            return search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(term =>
                (entry.Title + " " + entry.Description + " " + entry.Category + " " + entry.Vendor + " " + entry.Topic)
                    .IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0);
        }

        private void ResetFilters()
        {
            building = true;
            search.Clear();
            category.SelectedIndex = 0;
            mode.SelectedIndex = 0;
            building = false;
            resultPage = 0;
            Render();
            search.Focus();
        }

        private void RenderHistory()
        {
            var active = history.Active.ToList();
            if (active.Count == 0)
                AddCard("Verlauf ist leer", "Hier erscheinen Änderungen, die du direkt in itsNico angewendet hast.", null,
                    "Tweaks öffnen", () => Navigate("Tweaks"));
            foreach (Change change in active)
            {
                Entry entry = entries.FirstOrDefault(item => item.Id == change.EntryId);
                if (entry == null) continue;
                bool latest = active.First(item => item.Group == change.Group) == change;
                string plan = entry.IsPlanValue ? ProcessorSettings.PlanName(change.Scheme) + "  ·  Netzbetrieb  ·  " : "";
                string detail = change.At.ToString("g") + "  ·  " + plan + ValueLabel(entry, change.Before) + " → " + ValueLabel(entry, change.After);
                AddCard(entry.Title, detail, latest ? "Rücknahme verfügbar" : "Älterer Schritt",
                    latest ? "Rückgängig" : null, () => Undo(entry, change));
            }
        }

        internal static string ValueLabel(Entry entry, string value)
        {
            if(entry.Kind=="fortnite")
            {
                if(entry.IsScale) return value+" %";
                if(value=="True" || value=="False") return value=="True" ? "An" : "Aus";
                return "Stufe "+value;
            }
            if (entry.Unit == "menu-fade") return value == "0" ? "Schieben" : "Überblenden";
            if (entry.Unit == "keyboard-delay") return (250 * (Int32.Parse(value) + 1)) + " ms (ca.)";
            if (entry.Unit == "wheel-routing")
                return value == "2" ? "Fenster unter dem Mauszeiger" : value == "1" ? "Gemischt" : "Aktives Fenster";
            if (entry.Unit == "s" && value == "0") return "Nie";
            int seconds;
            if (entry.Unit=="s" && Int32.TryParse(value,out seconds) && seconds%60==0) return (seconds/60)+" min";
            if (entry.Unit=="Stufe") return "Stufe "+value;
            if (entry.Id == "exp-cpu-frequency" && value == "0") return "Kein MHz-Limit";
            if (entry.Id.StartsWith("exp-cpu-") && entry.Id.EndsWith("-time")) return value + " Intervalle";
            if (entry.Unit.Length > 0) return value + " " + entry.Unit;
            if (entry.Kind == "processor")
            {
                if (entry.Id.StartsWith("cpu-boost-")) return value == "0" ? "Boost aus" : value == "1" ? "Boost aktiviert" : "Boost-Stufe " + value;
                if (ProcessorSettings.IsHybridOnly(entry))
                    return value == "5" ? "Automatisch" : value == "2" ? "Leistung bevorzugt"
                        : value == "4" ? "Effizienz bevorzugt" : "Scheduler-Modus " + value;
                return value + " %";
            }
            if (entry.Kind == "power")
            {
                switch (value)
                {
                    case "381b4222-f694-41f0-9685-ff5bb260df2e": return "Ausbalanciert";
                    case "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c": return "Höchstleistung";
                    case "a1841308-3541-4fab-bc81-f71556f20b4a": return "Energiesparmodus";
                    default: return "Anderer Windows-Plan";
                }
            }
            if (entry.Id == "wheel") return value == "-1" ? "Eine Seite" : value + " Zeilen";
            if (entry.Id == "mouse-trails") return value == "0" || value == "1" ? "Aus" : value;
            return value == "0" ? "Aus" : "An";
        }

        private void AddEntry(Entry entry)
        {
            bool unsupported = ProcessorSettings.IsHybridOnly(entry) && !hasHybridCpu;
            bool report = entry.Kind == "diagnostic" || entry.Kind == "service-report" || entry.Kind == "system-report";
            Change applied = !entry.Direct ? null : history.Active.FirstOrDefault(change => change.EntryId == entry.Id
                && history.Active.First(other => other.Group == change.Group) == change);
            var state=IsCatalog && entry.Editable ? snapshot.Find(t=>t.Item.Id==entry.Id) : null;
            if(state!=null && applied!=null && (applied.Group!=entry.Group || applied.After!=state.Before)) applied=null;
            bool already=state!=null && state.Active && applied==null;
            string action = already ? null : applied != null ? "Rückgängig" : unsupported ? null : entry.Locked ? "Wert prüfen" : entry.Direct ? "Anwenden" : entry.Kind == "guide" ? "Anleitung"
                : report ? "Prüfen" : entry.Kind == "maintenance" ? "Leeren"
                : entry.Kind == "driver-backup" ? "Sichern" : "Öffnen";
            string type = unsupported ? "Hybrid-CPU erforderlich" : entry.Locked ? "Vergleichswert" : entry.IsPlanValue ? "Netzbetrieb · Direkt änderbar"
                : entry.Direct ? "Direkt änderbar" : entry.Kind == "tool" ? "Windows-Werkzeug"
                : entry.Kind == "guide" ? "Offizielle Anleitung" : report ? "Lokale Diagnose"
                : entry.Kind == "maintenance" ? "Windows-Reparatur" : entry.Kind == "driver-backup" ? "Lokale Sicherung" : "Windows-Einstellungen";
            AddCard(entry.Title, entry.Description + (entry.TestCandidate ? " " + entry.TestHint : ""), (entry.TestCandidate && entry.Vendor != "Windows" ? entry.Vendor+" · " : "") + entry.Purpose + "  ·  " + (already ? "Bereits aktiv" : applied != null ? "Von itsNico gesetzt" : type), action,
                () => { if (applied != null) Undo(entry, applied); else if (entry.Locked) ShowEntryDetails(entry); else RunEntry(entry); },
                entry.Editable ? (Action)(() => ShowEntryDetails(entry)) : null);
        }

        private void ShowEntryDetails(Entry entry)
        {
            try
            {
                var windows = new WindowsSettings();
                var bound = windows.Bind(entry);
                string text = entry.Description + "\n\nAktuell: " + ValueLabel(entry, windows.Read(bound))
                    + (entry.Locked ? "\nNur zum Vergleich: " : "\nZielwert: ") + ValueLabel(entry, entry.Desired);
                if (bound.Scheme != null) text += "\nEnergiesparplan: " + ProcessorSettings.PlanName(bound.Scheme) + " (Netzbetrieb)";
                MessageBox.Show(this, text, entry.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private async void RunEntry(Entry entry)
        {
            try
            {
                if (entry.Kind == "driver-backup")
                {
                    if (toolBusy) return;
                    string folder;
                    using (var picker = new FolderBrowserDialog
                    {
                        Description = "Wähle einen Zielordner für die Treibersicherung. itsNico legt darin einen neuen Unterordner an.",
                        ShowNewFolderButton = true
                    })
                    {
                        if (picker.ShowDialog(this) != DialogResult.OK) return;
                        folder = picker.SelectedPath;
                    }
                    toolBusy = true;
                    try
                    {
                        note.Text = "Windows exportiert die Treiberpakete.";
                        string destination = await DriverActions.Backup(folder);
                        if (IsDisposed) return;
                        note.Text = destination == null ? "Treibersicherung abgebrochen." : "Treibersicherung abgeschlossen.";
                        if (destination != null) ShowReport("Treibersicherung", destination);
                    }
                    finally { toolBusy = false; }
                    return;
                }
                if (entry.Kind == "diagnostic" || entry.Kind == "maintenance" || entry.Kind == "service-report" || entry.Kind == "system-report")
                {
                    if (toolBusy) return;
                    bool flush = entry.Kind == "maintenance";
                    if (flush && MessageBox.Show(this, entry.Description + "\n\nDNS-Cache leeren?", entry.Title,
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                    toolBusy = true;
                    try
                    {
                        note.Text = flush ? "Windows leert den DNS-Cache." : "Windows-Diagnose läuft.";
                        if (flush)
                        {
                            await NetworkActions.FlushDns();
                            if (!IsDisposed) note.Text = "Windows hat den DNS-Cache geleert.";
                        }
                        else
                        {
                            string report = entry.IsSystem ? await SystemInfo.Report(entry) : entry.Category == "Treiber"
                                ? await DriverActions.RunDiagnostic(entry.Target)
                                : await NetworkActions.RunDiagnostic(entry.Target);
                            if (IsDisposed) return;
                            note.Text = "Diagnose abgeschlossen.";
                            ShowReport(entry.Title, report);
                        }
                    }
                    finally { toolBusy = false; }
                    return;
                }
                if (!entry.Direct)
                {
                    WindowsSettings.Open(entry);
                    note.Text = entry.Kind == "guide" ? "Anleitung im Browser geöffnet." : "Windows geöffnet.";
                    return;
                }
                if(entry.Kind=="fortnite") FortniteProfile.EnsureClosed();
                entry = history.Prepare(entry);
                var before = new WindowsSettings().Read(entry);
                if (entry.Kind=="fortnite" && !entry.CanChange(before)) { Render(); MessageBox.Show(this,"Bestehende Grafikeinstellung bleibt erhalten.",entry.Title); return; }
                if (!entry.CanChange(before)) { MessageBox.Show(this, entry.LimitFix ? "Kein passendes CPU-Limit erkannt. Bestehende Werte bleiben erhalten." : "Der Wert ist bereits gesetzt.", entry.Title); return; }
                string scope = entry.Kind=="fortnite" ? "\n\nFortnite muss geschlossen sein. Wirksam ab dem nächsten Spielstart." : entry.IsPlanValue
                    ? "\n\nWindows-Energiesparplan „" + ProcessorSettings.PlanName(entry.Scheme) + "“ (nur Netzbetrieb)."
                    : "";
                if (MessageBox.Show(this, entry.Description + scope + "\n" + ValueLabel(entry, before) + " → " + ValueLabel(entry, entry.Desired) + "\n\nÄnderung anwenden?", entry.Title,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                bool changed = history.Apply(entry, before);
                if (changed) Render();
                note.Text = changed && entry.Kind=="fortnite" ? "Fortnite-Wert gespeichert. Rücknahme über Verlauf." : changed ? "Änderung gespeichert. Du kannst sie im Verlauf rückgängig machen."
                    : "Der gewünschte Wert ist bereits aktiv.";
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                if (entry.Category == "Netzwerk" || entry.Category == "Treiber") note.Text = "";
                ShowError(ex);
            }
        }

        private void ShowReport(string caption, string report)
        {
            using (var dialog = new Form
            {
                Text = caption, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
                Size = new Size(720, 470), MinimizeBox = false, Padding = new Padding(12)
            })
            using (var font = new Font("Consolas", 10f))
            {
                var result = new TextBox
                {
                    Text = report.Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
                    ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both,
                    WordWrap = false, Dock = DockStyle.Fill, Font = font, AccessibleName = "Diagnoseergebnis"
                };
                var close = new RoundedButton { Text = "Schließen", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom, Height = 34 };
                dialog.Controls.Add(result);
                dialog.Controls.Add(close);
                dialog.CancelButton = close;
                dialog.ShowDialog(this);
            }
        }

        private void Undo(Entry entry, Change change)
        {
            try
            {
                history.Undo(entry, change);
                Render();
                note.Text = "Vorheriger Wert wiederhergestellt.";
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void ShowError(Exception ex)
        {
            MessageBox.Show(this, ex.Message, "itsNico", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void AddCard(string name, string detail, string metadata, string action, Action click, Action showDetails = null)
        {
            var card = new RoundedSurface { Width = cardWidth, Height = 113 };
            var title = LabelOf(name, strong, Ink);
            var description = LabelOf(detail, tiny, Subtle);
            var meta = LabelOf(metadata ?? "", tiny, Blue);
            Button button = action == null ? null : ButtonOf(action, click, action == "Anwenden");
            var details = showDetails == null ? null : new LinkLabel { Text = "Details", Font = tiny, LinkColor = Blue, BackColor = Color.Transparent };
            if (details != null) details.LinkClicked += (sender, e) => showDetails();
            card.Controls.AddRange(new Control[] { title, description, meta });
            if (button != null)
            {
                button.AccessibleName = action + " – " + name;
                card.Controls.Add(button);
            }
            Action layout = () =>
            {
                int textWidth = card.Width - (button == null ? 35 : 169);
                int titleHeight = Math.Max(25, TextRenderer.MeasureText(name, strong, new Size(textWidth, 0),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + 4);
                int detailHeight = Math.Max(23, TextRenderer.MeasureText(detail, tiny, new Size(textWidth, 0),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + 5);
                Place(card, title, 17, 13, textWidth, titleHeight);
                Place(card, description, 17, 16 + titleHeight, textWidth, detailHeight);
                int footer = 19 + titleHeight + detailHeight;
                Place(card, meta, 17, footer, textWidth - (details == null ? 0 : 60), 24);
                if (details != null) Place(card, details, 17 + textWidth - 57, footer, 57, 24);
                card.Height = Math.Max(102, 52 + titleHeight + detailHeight);
                if (button != null) Place(card, button, card.Width - 135, (card.Height - 35) / 2, 113, 35);
            };
            card.SizeChanged += (sender, e) => layout();
            layout();
            AddRow(card);
        }

        private void AddRow(Control row)
        {
            row.Margin = new Padding(0, 0, 0, 9);
            rows.Controls.Add(row);
        }

        private static void Place(Control parent, Control child, int x, int y, int width, int height)
        {
            if (child.Parent != parent) parent.Controls.Add(child);
            child.SetBounds(x, y, Math.Max(1, width), height);
        }

        private static Label LabelOf(string text, Font font, Color color)
        {
            return new Label { Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent, UseMnemonic = false };
        }

        private RoundedButton ButtonOf(string text, Action action, bool primary)
        {
            var button = new RoundedButton
            {
                Text = text, BackColor = primary ? Accent : Color.White, ForeColor = Night, Font = strong,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseVisualStyleBackColor = false, UseMnemonic = false
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Line;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(205, 235, 255) : Paper;
            button.Click += (sender, e) => action();
            return button;
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing) RestoreSession();
            base.Dispose(disposing);
            if (!disposing) return;
            foreach (Font font in new[] { strong, body, tiny, heading, heroHeading, brandFont, statFont }) font.Dispose();
        }
    }
}



