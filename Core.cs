using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace Taktwerk
{
    internal sealed class Entry
    {
        public readonly string Category, Id, Title, Description, Kind, Target, Vendor, Scheme, Topic, Unit;
        public Entry(string row)
        {
            string[] parts = row.Split('|');
            Category = parts[0]; Id = parts[1]; Title = parts[2];
            Description = parts[3]; Kind = parts[4]; Target = parts[5];
            Vendor = Category == "GPU & Anzeige" && parts.Length > 6 ? parts[6] : "Windows";
            Topic = HasTopics(Category) ? (parts.Length > 6 ? parts[6] : Category == "Netzwerk" ? "Verbindung" : "Geräte") : "";
            Unit = parts.Length > 7 ? parts[7] : "";
        }

        public static bool HasTopics(string category)
        {
            return category == "Netzwerk" || category == "Treiber" || category == "Overlays" || category == "Experimentell";
        }

        public bool IsSystem
        {
            get
            {
                return Category == "Allgemein" || Category == "Dienste" || Category == "Autostart"
                    || Category == "Apps" || Category == "Privatsphäre";
            }
        }

        private Entry(Entry original, string scheme)
        {
            Category = original.Category; Id = original.Id; Title = original.Title;
            Description = original.Description; Kind = original.Kind; Target = original.Target;
            Vendor = original.Vendor; Scheme = scheme; Topic = original.Topic; Unit = original.Unit;
        }

        public Entry Unbound() { return new Entry(this, null); }
        public Entry WithScheme(string scheme) { return IsPlanValue ? new Entry(this, scheme) : this; }
        public bool IsPlanValue { get { return Kind == "processor" || Kind == "power-option"; } }
        public bool IsScale { get { return Kind=="fortnite" && Target=="sg.ResolutionQuality"; } }
        public bool Gaming { get { return Kind=="fortnite" || Kind=="gamebar"; } }
        public bool Direct { get { return Gaming || Kind == "spi" || Kind == "power" || IsPlanValue || Kind == "explorer" || Kind == "sticky-shortcut"; } }
        
        public bool LimitFix { get { return Id == "cpu-max-100" || Id == "cpu-boost-on" || Id=="exp-cpu-frequency"; } }
        public bool Locked { get { return Kind == "processor" && !LimitFix; } }
        public bool Editable { get { return Direct && !Locked; } }
        public bool CanChange(string value)
        {
            if (!Editable) return false;
            if(Kind=="fortnite" && !FortniteProfile.ValidOption(this,value)) return false;
            if(IsScale) return Decimal.Parse(value,CultureInfo.InvariantCulture)>Decimal.Parse(Desired,CultureInfo.InvariantCulture);
            if (Id == "cpu-boost-on") return value == "0";
            int max;
            if (Id=="exp-cpu-frequency") return Int32.TryParse(value,out max) && max>0;
            if (Id == "cpu-max-100") return Int32.TryParse(value, out max) && max >= 0 && max < 100;
            return value != Desired;
        }
        public string Purpose
        {
            get
            {
                if (Gaming) return Kind=="fortnite" ? "Fortnite" : "Windows Gaming";
                if (Locked) return "CPU · Nur lesen";
                if (LimitFix) return "CPU · Nur bei Limit";
                if (Kind == "power" || Kind == "power-option") return "Energie";
                if (Direct) return "Bedienung";
                if (Kind.EndsWith("report") || Kind == "diagnostic" || Kind == "driver-backup"
                    || Kind == "maintenance" || Category == "Treiber" || Category == "Dienste"
                    || Id == "gpu-timeout-help" || Id == "gpu-shader-clean" || Id == "cpu-priority") return "Diagnose & Wartung";
                if (TestCandidate) return "Vergleichstest";
                if (Category == "Netzwerk") return "Verbindung";
                if (Category == "Privatsphäre") return "Datenschutz";
                if (Category == "Apps") return "Apps & Speicher";
                if (Category == "Overlays" || Category == "GPU & Anzeige") return "Anzeige & Aufnahme";
                return "Windows";
            }
        }
        
        public string TestHint
        {
            get
            {
                switch (Id)
                {
                    case "display": return "Bei hoher GPU-Last die Renderauflösung im Spiel testen. Die Desktop-Skalierung regelt die Größe der Oberfläche.";
                    case "refresh-rate": return "Höhere Hz verkürzen das Bildintervall. FPS und Ping sind getrennte Größen.";
                    case "startup": case "sys-setting-101": return "Vergleiche die RAM-Reserve und CPU-Last bei gleicher Nutzung.";
                    case "amd-antilag": case "intel-latency": case "nvidia-latency": return "Ziel ist die Eingabeverzögerung. Der FPS-Vergleich allein misst diese nicht.";
                    case "amd-sync": case "intel-sync": case "gpu-vrr": return "Achte bei identischer Kamerafahrt auf Bildrisse und gleichmäßige Bewegung.";
                    case "nvidia-cache": return "Vergleiche erst nach dem Aufwärmen. Lösche den Cache zwischen den Läufen nicht.";
                    case "nvidia-power": return "Vergleiche P99 nach mehreren Minuten und beobachte die Temperatur.";
                    case "amd-chill": case "nvidia-fps": return "Prüfe die Streuung der Bildzeiten bei gleicher Bewegung im Spiel.";
                    default: return TestCandidate ? "Vergleiche Ø FPS und P99 mit und ohne diese Option in derselben Szene." : "";
                }
            }
        }
        public bool TestCandidate
        {
            get
            {
                switch (Id)
                {
                    case "display": case "refresh-rate": case "graphics": case "windowed": case "gpu-hags": case "gpu-vrr":
                    case "nvidia-fps": case "nvidia-latency": case "nvidia-power": case "nvidia-record":
                    case "amd-antilag": case "amd-chill": case "amd-sync": case "amd-record":
                    case "intel-latency": case "intel-sync": case "gaming": case "capture":
                    case "ov-steam-game": case "ov-discord-toggle": case "ov-nvidia-toggle":
                    case "ov-nvidia-filters": case "ov-amd-toggle": case "nvidia-cache":
                    case "startup": case "sys-setting-101": return true;
                    default: return false;
                }
            }
        }
        public string Group
        {
            get
            {
                if(IsScale) return "fn-scale";
                if (Kind == "power") return "power-plan";
                if (Kind == "processor") return "processor-ac/" + Scheme + "/" + Target.Split(',')[0];
                if (Kind == "power-option") return "power-ac/" + Scheme + "/" + Target.Split(',')[0];
                return Id;
            }
        }
        public string Desired
        {
            get
            {
                if (Kind=="fortnite") return Id=="fn-scale80" ? "80" : Id=="fn-scale" ? "90" : (Id=="fn-background" || Id=="fn-multi") ? "True" : Target.StartsWith("sg.") ? "0" : "False";
                if (Kind == "spi") return Target.Split(',')[2];
                if (IsPlanValue) return Target.Split(',')[1];
                if (Kind == "explorer") return "1";
                if (Kind == "sticky-shortcut") return "0";
                return Target;
            }
        }

        public static List<Entry> Load()
        {
            var entries = new List<Entry>();
            foreach (string resource in new[] { "Katalog", "Systemkatalog" })
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    entries.AddRange(reader.ReadToEnd().Split(new[] {'\r', '\n'}, StringSplitOptions.RemoveEmptyEntries)
                        .Select(row => new Entry(row)));
            return entries;
        }
    }

    internal interface IWindowsSettings
    {
        Entry Bind(Entry entry);
        string Read(Entry entry);
        void Write(Entry entry, string value);
        bool Available(Entry entry);
    }

    internal sealed class WindowsSettings : IWindowsSettings
    {
        private static readonly Regex GuidPattern = new Regex(@"\b[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\b", RegexOptions.IgnoreCase);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool ReadParameter(uint action, uint parameter, out int result, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool WriteParameter(uint action, uint parameter, IntPtr value, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool WriteParameterByReference(uint action, uint parameter, ref int value, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool StickyKeysParameter(uint action, uint size, ref StickyKeys data, uint flags);

        [StructLayout(LayoutKind.Sequential)]
        private struct StickyKeys
        {
            public uint Size;
            public uint Flags;
        }

        private static StickyKeys ReadStickyKeys()
        {
            var data = new StickyKeys { Size = (uint)Marshal.SizeOf(typeof(StickyKeys)) };
            if (!StickyKeysParameter(0x003A, data.Size, ref data, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return data;
        }

        private static uint Action(string hex) { return uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture); }

        public Entry Bind(Entry entry)
        {
            return entry.IsPlanValue && entry.Scheme == null
                ? entry.WithScheme(ProcessorSettings.ActiveScheme().ToString("D")) : entry;
        }

        public string Read(Entry entry)
        {
            if(entry.Kind=="fortnite") return FortniteProfile.ReadOption(entry);
            if(entry.Kind=="gamebar") return GamingOptions.Access(entry,null,Microsoft.Win32.Registry.CurrentUser);
            if (entry.Kind == "explorer") return ExplorerOptions.Read(entry.Target);
            if (entry.Kind == "sticky-shortcut") return (ReadStickyKeys().Flags & 4u) == 0 ? "0" : "1";
            if (entry.IsPlanValue)
                return ProcessorSettings.Read(entry).ToString(CultureInfo.InvariantCulture);
            if (entry.Kind == "power")
            {
                Match guid = GuidPattern.Match(Power("/getactivescheme"));
                if (!guid.Success) throw new InvalidOperationException("Windows hat keinen aktiven Energiesparplan gemeldet.");
                return guid.Value.ToLowerInvariant();
            }
            int result;
            if (!ReadParameter(Action(entry.Target.Split(',')[0]), 0, out result, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return result.ToString(CultureInfo.InvariantCulture);
        }

        public bool Available(Entry entry)
        {
            if(entry.Id=="fn-multi" && Environment.ProcessorCount<4) return false;
            if(entry.Kind=="fortnite") return File.Exists(FortniteProfile.SettingsFile) && (File.GetAttributes(FortniteProfile.SettingsFile)&FileAttributes.ReadOnly)==0;
            return entry.Kind != "power" || GuidPattern.Matches(Power("/list")).Cast<Match>()
                .Any(match => String.Equals(match.Value, entry.Target, StringComparison.OrdinalIgnoreCase));
        }

        public void Write(Entry entry, string value)
        {
            if(entry.Kind=="fortnite") { FortniteProfile.WriteOption(entry,value); return; }
            if(entry.Kind=="gamebar") { GamingOptions.Access(entry,value,Microsoft.Win32.Registry.CurrentUser); return; }
            if (entry.Kind == "explorer")
            {
                ExplorerOptions.Write(entry.Target, value);
                return;
            }
            if (entry.Kind == "sticky-shortcut")
            {
                StickyKeys data = ReadStickyKeys();
                data.Flags = value == "0" ? data.Flags & ~4u : data.Flags | 4u;
                if (!StickyKeysParameter(0x003B, data.Size, ref data, 3))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                return;
            }
            if (entry.IsPlanValue)
            {
                ProcessorSettings.Write(entry, uint.Parse(value, CultureInfo.InvariantCulture));
                return;
            }
            if (entry.Kind == "power")
            {
                Power("/setactive " + Guid.ParseExact(value, "D").ToString("D"));
                return;
            }
            string[] args = entry.Target.Split(',');
            int number = int.Parse(value, CultureInfo.InvariantCulture);
            if (args[3] == "ref")
            {
                if (!WriteParameterByReference(Action(args[1]), 0, ref number, 3))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                return;
            }
            bool usesUiParam = args[3] == "ui";
            if (!WriteParameter(Action(args[1]), usesUiParam ? unchecked((uint)number) : 0,
                usesUiParam ? IntPtr.Zero : new IntPtr(number), 3))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        private static string Power(string arguments)
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var process = Process.Start(start))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(5000))
                {
                    if (!process.HasExited) process.Kill();
                    throw new TimeoutException("Windows antwortet nicht auf die Abfrage des Energiesparplans.");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("Windows konnte den Energiesparplan nicht ändern oder abrufen. " + error.GetAwaiter().GetResult().Trim());
                return output.GetAwaiter().GetResult();
            }
        }

        public static void Open(Entry entry)
        {
            if (entry.Kind == "settings")
            {
                if (!Regex.IsMatch(entry.Target, @"\A[a-z0-9-]+\z")) throw new InvalidOperationException("Ungültiges Einstellungsziel.");
                string target = entry.Target == "display-advancedgraphics-default" && Environment.OSVersion.Version.Build < 22000
                    ? "display-advancedgraphics" : entry.Target;
                if (target == "network-advancedsettings" && Environment.OSVersion.Version.Build < 22000)
                    target = "network-status";
                if (target == "easeofaccess-visualeffects" && Environment.OSVersion.Version.Build < 22000)
                    target = "colors";
                if (target == "privacy-backgroundapps" && Environment.OSVersion.Version.Build >= 22000)
                    target = "appsfeatures";
                Process.Start(new ProcessStartInfo("ms-settings:" + target) { UseShellExecute = true });
                return;
            }
            if (entry.Kind == "guide")
            {
                Uri url = new Uri(entry.Target);
                var publishers = new[] { "www.nvidia.com", "www.amd.com", "www.intel.com", "support.microsoft.com", "learn.microsoft.com",
                    "help.steampowered.com", "store.steampowered.com", "support.discord.com",
                    "help.ea.com", "www.ubisoft.com", "us.msi.com", "obsproject.com",
                    "www.epicgames.com", "store.epicgames.com", "www.fortnite.com" };
                if (url.Scheme != Uri.UriSchemeHttps || !publishers.Contains(url.Host))
                    throw new InvalidOperationException("Unbekannte Anleitungsquelle.");
                Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                return;
            }
            string file, arguments = "";
            switch (entry.Target)
            {
                case "devices": file = "devmgmt.msc"; break;
                case "services": file = "services.msc"; break;
                case "taskmanager": file = "taskmgr.exe"; break;
                case "dxdiag": file = "dxdiag.exe"; break;
                case "system-protection": file = "SystemPropertiesProtection.exe"; break;
                case "visual-options": file = "SystemPropertiesPerformance.exe"; break;
                case "cleartype": file = "cttune.exe"; break;
                case "windows-features": file = "OptionalFeatures.exe"; break;
                case "installed-programs": file = "control.exe"; arguments = "appwiz.cpl"; break;
                case "disk-cleanup": file = "cleanmgr.exe"; break;
                case "folder-options": file = "control.exe"; arguments = "folders"; break;
                case "event-viewer": file = "eventvwr.msc"; break;
                case "scheduler": file = "taskschd.msc"; break;
                case "msconfig": file = "msconfig.exe"; break;
                case "optimize-drives": file = "dfrgui.exe"; break;
                case "reliability": file = "perfmon.exe"; arguments = "/rel"; break;
                case "resource-monitor": file = "resmon.exe"; break;
                case "power-options": file = "control.exe"; arguments = "powercfg.cpl"; break;
                case "startup-user":
                case "startup-common":
                    string folder = Environment.GetFolderPath(entry.Target == "startup-user"
                        ? Environment.SpecialFolder.Startup : Environment.SpecialFolder.CommonStartup);
                    Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
                    return;
                case "network-connections": file = "control.exe"; arguments = "ncpa.cpl"; break;
                case "network-sharing":
                    file = "control.exe";
                    arguments = "/name Microsoft.NetworkAndSharingCenter /page Advanced";
                    break;
                default: throw new InvalidOperationException("Unbekanntes Windows-Werkzeug.");
            }
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file), arguments) { UseShellExecute = true });
        }
    }

    internal static class WindowsCommand
    {
        public static Task<string> RunReport(string file, string arguments)
        {
            return Task.Run(() =>
            {
                Encoding oem = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file), arguments)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = oem, StandardErrorEncoding = oem
                };
                using (var process = Process.Start(start))
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.ReadToEndAsync();
                    WaitForExit(process);
                    string result = (output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult()).Trim();
                    if (process.ExitCode != 0 && result.Length == 0)
                        throw new InvalidOperationException("Windows meldet Fehlercode " + process.ExitCode + ".");
                    return result.Length > 0 ? result : "Windows hat keine Daten gemeldet.";
                }
            });
        }

        public static void WaitForExit(Process process)
        {
            if (process.WaitForExit(15000)) return;
            if (!process.HasExited) process.Kill();
            throw new TimeoutException("Der Windows-Befehl hat zu lange gedauert.");
        }
    }

    public sealed class Change
    {
        public string EntryId, Group, Before, After, Scheme;
        public DateTime At;
    }

    internal sealed class History
    {
        private readonly string path;
        private readonly IWindowsSettings settings;
        private readonly XmlSerializer serializer = new XmlSerializer(typeof(List<Change>));
        private List<Change> changes;
        public IEnumerable<Change> Active { get { return changes.AsEnumerable().Reverse(); } }
        public Entry Prepare(Entry entry) { return settings.Bind(entry); }

        public History(string path, IWindowsSettings settings)
        {
            this.path = path; this.settings = settings;
            changes = new List<Change>();
            if (File.Exists(path))
                using (var file = File.OpenRead(path)) changes = (List<Change>)serializer.Deserialize(file);
        }

        private void Save(List<Change> next)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            try
            {
                using (var file = File.Create(temp))
                {
                    serializer.Serialize(file, next);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                changes = next;
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public bool Apply(Entry entry, string expected = null)
        {
            if (entry.Locked) throw new InvalidOperationException("CPU-Vergleichswert ist schreibgeschützt.");
            if (!entry.Direct) throw new InvalidOperationException("Dieser Eintrag wird in Windows geändert.");
            entry = settings.Bind(entry);
            if (!settings.Available(entry)) throw new InvalidOperationException("Diese Einstellung ist nicht verfügbar oder schreibgeschützt.");
            string current = settings.Read(entry);
            if (expected != null && current != expected) throw new InvalidOperationException("Der Wert wurde inzwischen geändert. Bitte erneut prüfen.");
            if (current == entry.Desired) return false;
            if (!entry.CanChange(current)) throw new InvalidOperationException("Kein passendes CPU-Limit erkannt.");
            if (entry.IsPlanValue && settings.Bind(entry.Unbound()).Scheme != entry.Scheme)
                throw new InvalidOperationException("Der aktive Plan hat gewechselt. Bitte neu prüfen.");

            var previous = changes;
            Change pending = new Change
            {
                EntryId = entry.Id, Group = entry.Group, Before = current, After = entry.Desired, Scheme = entry.Scheme, At = DateTime.Now
            };
            var next = new List<Change>(changes) { pending };
            Save(next);
            try
            {
                settings.Write(entry, pending.After);
                if (settings.Read(entry) != pending.After)
                    throw new InvalidOperationException("Windows hat den gewünschten Wert nicht bestätigt.");
            }
            catch
            {
                if (settings.Read(entry) == current) Save(previous);
                throw;
            }
            return true;
        }

        public void Undo(Entry entry, Change change)
        {
            entry = entry.WithScheme(change.Scheme);
            if (entry.Id != change.EntryId || entry.Group != change.Group)
                throw new InvalidOperationException("Der gespeicherte Eintrag passt nicht zu dieser Änderung.");
            if (changes.LastOrDefault(item => item.Group == entry.Group) != change)
                throw new InvalidOperationException("Bitte nimm die neueste Änderung dieser Einstellung zuerst zurück.");
            string current = settings.Read(entry);
            if (current != change.After && current != change.Before)
                throw new InvalidOperationException("Der aktuelle Wert wurde außerhalb von itsNico geändert. Er bleibt erhalten.");
            if (current != change.Before)
            {
                settings.Write(entry, change.Before);
                if (settings.Read(entry) != change.Before)
                    throw new InvalidOperationException("Windows hat die Rücknahme nicht bestätigt.");
            }
            Save(changes.Where(item => item != change).ToList());
        }
    }
}
