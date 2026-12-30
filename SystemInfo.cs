using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Taktwerk
{
    internal static class SystemInfo
    {
        private static List<string[]> Query(string className, params string[] fields)
        {
            var result = new List<string[]>();
            using (var search = new ManagementObjectSearcher("SELECT " + String.Join(",", fields) + " FROM " + className))
            using (var items = search.Get())
                foreach (ManagementObject item in items)
                    using (item) result.Add(fields.Select(field => Convert.ToString(item[field], CultureInfo.InvariantCulture).Trim()).ToArray());
            return result;
        }

        private static string[] First(string className, params string[] fields)
        {
            try { return Query(className, fields).FirstOrDefault() ?? new string[fields.Length]; }
            catch (ManagementException) { return new string[fields.Length]; }
            catch (UnauthorizedAccessException) { return new string[fields.Length]; }
        }

        private static string Value(string text) { return String.IsNullOrWhiteSpace(text) ? "Nicht erkannt" : text; }

        public static string[][] ReadHardware()
        {
            var cpu = First("Win32_Processor", "Name", "NumberOfCores", "NumberOfLogicalProcessors");
            var gpu = First("Win32_VideoController", "Name");
            var os = First("Win32_OperatingSystem", "Caption", "BuildNumber");
            var bios = First("Win32_BIOS", "SMBIOSBIOSVersion", "ReleaseDate");
            var board = First("Win32_BaseBoard", "Manufacturer", "Product");
            double bytes = 0;
            string speed = "";
            try
            {
                var ram = Query("Win32_PhysicalMemory", "Capacity", "ConfiguredClockSpeed");
                foreach (string[] stick in ram)
                {
                    double capacity;
                    if (Double.TryParse(stick[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out capacity)) bytes += capacity;
                }
                var speeds = ram.Select(stick => stick[1]).Where(s => s != "" && s != "0").Distinct().ToArray();
                if (speeds.Length == 1) speed = speeds[0] + " MT/s";
            }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            string date = "";
            if (!String.IsNullOrEmpty(bios[1]))
            {
                try { date = ManagementDateTimeConverter.ToDateTime(bios[1]).ToString("d"); }
                catch (ArgumentException) { }
            }
            return new[]
            {
                new[] { "GPU", Value(gpu[0]), "" },
                new[] { "CPU", Value(cpu[0]), String.IsNullOrEmpty(cpu[1]) ? "" : cpu[1] + " Kerne · " + cpu[2] + " Threads" },
                new[] { "RAM", bytes > 0 ? (bytes / (1024d * 1024 * 1024)).ToString("0.#") + " GB" : "Nicht erkannt", speed },
                new[] { "Windows", Value((os[0] ?? "").Replace("Microsoft ", "")), String.IsNullOrEmpty(os[1]) ? "" : "Build " + os[1] },
                new[] { "Mainboard", Value((board[0] + " " + board[1]).Trim()), "" },
                new[] { "BIOS", Value(bios[0]), date }
            };
        }

        public static Task<string> Report(Entry entry)
        {
            if (entry.Kind == "service-report" && Regex.IsMatch(entry.Target, @"\A[A-Za-z0-9]+\z"))
                return WindowsCommand.RunReport("sc.exe", "query " + entry.Target);
            if (entry.Target == "startup-inventory")
                return Task.Run(() =>
                {
                    var entries = Query("Win32_StartupCommand", "Name", "Location").OrderBy(item => item[0]).ToArray();
                    return entries.Length == 0 ? "Windows meldet keine Einträge." :
                        String.Join(Environment.NewLine, entries.Select(item => item[0] + "   ·   " + item[1]));
                });
            throw new InvalidOperationException("Unbekannte Systemdiagnose.");
        }

        public static string SavedFortniteRendering()
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FortniteGame", "Saved", "Config", "WindowsClient", "GameUserSettings.ini");
            try
            {
                var settings = File.ReadLines(file).Where(line => Regex.IsMatch(line,
                    @"^(PreferredRHI|PreferredFeatureLevel)=[a-zA-Z0-9_-]+\s*$", RegexOptions.IgnoreCase)).ToArray();
                return settings.Length == 0 ? "Kein Renderprofil in den lokalen Einstellungen gefunden." : String.Join("  ·  ", settings);
            }
            catch (IOException) { return "Keine lokale Fortnite-Konfiguration gefunden."; }
            catch (UnauthorizedAccessException) { return "Windows erlaubt das Lesen der lokalen Fortnite-Konfiguration nicht."; }
        }
    }

    internal static class ExplorerOptions
    {
        [StructLayout(LayoutKind.Sequential, Size = 32)]
        private struct ShellState { public uint FirstFlags; }

        [DllImport("shell32.dll")]
        private static extern void SHGetSetSettings(ref ShellState state, uint mask, [MarshalAs(UnmanagedType.Bool)] bool set);

        private static uint Mask(string option)
        {
            switch (option)
            {
                case "extensions": return 2;
                case "hidden": return 1;
                default: throw new InvalidOperationException("Unbekannte Explorer-Einstellung.");
            }
        }

        public static string Read(string option)
        {
            uint mask = Mask(option);
            var state = new ShellState();
            SHGetSetSettings(ref state, mask, false);
            return (state.FirstFlags & mask) == 0 ? "0" : "1";
        }

        public static void Write(string option, string value)
        {
            uint mask = Mask(option);
            var state = new ShellState { FirstFlags = value == "1" ? mask : 0 };
            SHGetSetSettings(ref state, mask, true);
        }
    }
}
