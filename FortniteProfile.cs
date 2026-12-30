using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace Taktwerk
{
    internal static partial class FortniteProfile
    {
        private static readonly string[] Sections = { "D3DRHIPreference", "D3DRHIPreference", "PerformanceMode" };
        private static readonly string[] Keys = { "PreferredRHI", "PreferredFeatureLevel", "MeshQuality" };
        private static readonly string[] Performance = { "dx12", "es31", "0" };
        private static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string SettingsFile
        {
            get { return Path.Combine(Local, "FortniteGame", "Saved", "Config", "WindowsClient", "GameUserSettings.ini"); }
        }
        public static string BackupFile { get { return Path.Combine(Local, "Taktwerk", "Fortnite-Renderprofil.ini.bak"); } }

        private sealed class Ini
        {
            private readonly List<string> lines;
            private readonly Encoding encoding;
            private readonly string newline;

            public Ini(byte[] original)
            {
                string text;
                using (var buffer = new MemoryStream(original))
                using (var reader = new StreamReader(buffer, new UTF8Encoding(false, true), true))
                {
                    text = reader.ReadToEnd();
                    encoding = reader.CurrentEncoding;
                }
                newline = text.Contains("\r\n") ? "\r\n" : "\n";
                lines = text.Split(new[] { newline }, StringSplitOptions.None).ToList();
            }

            private int SectionStart(string section)
            {
                return lines.FindIndex(line => String.Equals(line.Trim(), "[" + section + "]", StringComparison.OrdinalIgnoreCase));
            }

            private int SectionEnd(int start)
            {
                int index = lines.FindIndex(start + 1, line => line.TrimStart().StartsWith("[", StringComparison.Ordinal));
                return index < 0 ? lines.Count : index;
            }

            private static bool IsKey(string line, string key)
            {
                int equals = line.IndexOf('=');
                return equals > 0 && String.Equals(line.Substring(0, equals).Trim(), key, StringComparison.OrdinalIgnoreCase);
            }

            public string Get(string section, string key)
            {
                int start = SectionStart(section);
                if (start < 0) return null;
                int end = SectionEnd(start);
                for (int i = end - 1; i > start; i--)
                    if (IsKey(lines[i], key)) return lines[i].Substring(lines[i].IndexOf('=') + 1).Trim();
                return null;
            }

            public string Unique(string section,string key)
            {
                int start=SectionStart(section);
                if(start<0 || lines.Count(line=>String.Equals(line.Trim(),"["+section+"]",StringComparison.OrdinalIgnoreCase))!=1) return null;
                int end=SectionEnd(start);
                int count=0;
                for(int i=start+1;i<end;i++) if(IsKey(lines[i],key)) count++;
                return count==1 ? Get(section,key) : null;
            }

            public void Set(string section, string key, string value)
            {
                int start = SectionStart(section);
                if (start < 0)
                {
                    if (value == null) return;
                    if (lines.Count > 0 && lines.Last().Length != 0) lines.Add("");
                    start = lines.Count;
                    lines.Add("[" + section + "]");
                    lines.Add("");
                }
                int end = SectionEnd(start);
                var matching = new List<int>();
                for (int i = start + 1; i < end; i++)
                    if (IsKey(lines[i], key)) matching.Add(i);
                if (matching.Count == 1 && value != null)
                {
                    lines[matching[0]] = key + "=" + value;
                    return;
                }
                foreach (int i in matching.AsEnumerable().Reverse()) lines.RemoveAt(i);
                if (value != null) lines.Insert(start + 1, key + "=" + value);
            }

            public byte[] Bytes()
            {
                return encoding.GetPreamble().Concat(encoding.GetBytes(String.Join(newline, lines))).ToArray();
            }
        }

        internal static void EnsureClosed()
        {
            Process[] processes = Process.GetProcesses();
            try
            {
                if (processes.Any(process => process.ProcessName.StartsWith("FortniteClient", StringComparison.OrdinalIgnoreCase)
                    || process.ProcessName.Equals("FortniteLauncher", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Schließe Fortnite, bevor du das Renderprofil änderst.");
            }
            finally { foreach (Process process in processes) process.Dispose(); }
        }

        private static string[] Values(Ini ini)
        {
            return Keys.Select((key, index) => ini.Get(Sections[index], key)).ToArray();
        }

        public static string Describe()
        {
            try
            {
                string[] values = Values(new Ini(File.ReadAllBytes(SettingsFile)));
                return String.Join("  ·  ", Keys.Select((key, i) => key + "=" + (values[i] ?? "nicht gesetzt")));
            }
            catch (IOException) { return "Kein lesbares lokales Renderprofil gefunden."; }
            catch (UnauthorizedAccessException) { return "Kein lesbares lokales Renderprofil gefunden."; }
            catch (DecoderFallbackException) { return "Kein lesbares lokales Renderprofil gefunden."; }
        }

        public static bool Apply() { EnsureClosed(); return Apply(SettingsFile, BackupFile); }
        public static void Restore() { EnsureClosed(); Restore(SettingsFile, BackupFile); }

        internal static bool Apply(string file, string backup)
        {
            if ((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0)
                throw new IOException("Die Fortnite-Datei ist schreibgeschützt. Deaktiviere den Schreibschutz in ihren Windows-Eigenschaften.");
            byte[] original = File.ReadAllBytes(file);
            var ini = new Ini(original);
            if (Values(ini).SequenceEqual(Performance, StringComparer.OrdinalIgnoreCase)) return false;
            if (!File.Exists(backup))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                using (var output = new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(original, 0, original.Length);
                    output.Flush(true);
                }
            }
            for (int i = 0; i < Keys.Length; i++) ini.Set(Sections[i], Keys[i], Performance[i]);
            Replace(file, original, ini.Bytes());
            return true;
        }

        internal static void Restore(string file, string backup)
        {
            byte[] original = File.ReadAllBytes(file);
            var current = new Ini(original);
            string[] old = Values(new Ini(File.ReadAllBytes(backup)));
            string[] values = Values(current);
            for (int i = 0; i < Keys.Length; i++)
            {
                if (!String.Equals(values[i], Performance[i], StringComparison.OrdinalIgnoreCase)
                    && !String.Equals(values[i], old[i], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Fortnite hat " + Keys[i] + " inzwischen geändert. Die Sicherung bleibt in deinem lokalen Datenordner.");
                if (!String.Equals(values[i], old[i], StringComparison.Ordinal))
                    current.Set(Sections[i], Keys[i], old[i]);
            }
            Replace(file, original, current.Bytes());
            File.Delete(backup);
        }

        private static void Replace(string file, byte[] original, byte[] next)
        {
            if (original.SequenceEqual(next)) return;
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(next, 0, next.Length);
                    output.Flush(true);
                }
                if (!File.ReadAllBytes(file).SequenceEqual(original))
                    throw new IOException("Die Fortnite-Datei wurde während des Schreibens geändert. Bitte versuche es erneut.");
                File.Replace(temp, file, null);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
