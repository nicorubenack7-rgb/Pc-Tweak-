using System;
using System.IO;
using System.Globalization;
using Microsoft.Win32;

namespace Taktwerk
{
    internal static class GamingOptions
    {
        private static string PathFor(Entry e)
        {
            switch(e.Id)
            {
                case "gaming": return @"Software\Microsoft\GameBar";
                case "capture": return @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
                default: throw new InvalidOperationException("Unbekannte Windows-Option.");
            }
        }

        public static string Access(Entry e, string write, RegistryKey root)
        {
            string name=e.Id=="gaming" ? "AutoGameModeEnabled" : "HistoricalCaptureEnabled";
            using(var key=root.OpenSubKey(PathFor(e),write!=null))
            {
                if(key==null || !(key.GetValue(name) is int) || key.GetValueKind(name)!=RegistryValueKind.DWord)
                    throw new InvalidOperationException("Windows hat diese Spieloption nicht eingerichtet.");
                int old=(int)key.GetValue(name);
                if(old!=0 && old!=1) throw new InvalidOperationException("Unbekannter Windows-Wert.");
                if(write!=null)
                {
                    if(write!="0" && write!="1") throw new InvalidOperationException("Ungültiger Schalter.");
                    key.SetValue(name,write=="1"?1:0,RegistryValueKind.DWord);
                }
                return old.ToString();
            }
        }
    }

    internal static partial class FortniteProfile
    {
        private static string SectionFor(Entry e)
        {
            return e.Target.StartsWith("sg.",StringComparison.Ordinal) ? "ScalabilityGroups" : "/Script/FortniteGame.FortGameUserSettings";
        }
        internal static bool ValidOption(Entry e,string value)
        {
            if (e.Kind!="fortnite" || String.IsNullOrEmpty(value)) return false;
            if (e.Target=="sg.ResolutionQuality")
            {
                decimal scale;
                return Decimal.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out scale) && scale>=1 && scale<=100;
            }
            if(e.Target.StartsWith("sg.",StringComparison.Ordinal))
                return value.Length==1 && value[0]>='0' && value[0]<='4';
            return value=="True" || value=="False";
        }

        internal static Func<Entry,string> SnapshotReader()
        {
            Ini ini = null;
            return e=>{
                if(ini==null) ini=new Ini(File.ReadAllBytes(SettingsFile));
                return ReadOption(e,ini);
            };
        }
        public static string ReadOption(Entry e)
        {
            return ReadOption(e,new Ini(File.ReadAllBytes(SettingsFile)));
        }
        private static string ReadOption(Entry e,Ini ini)
        {
            string value=ini.Unique(SectionFor(e),e.Target);
            if(!ValidOption(e,value)) throw new InvalidOperationException("Fortnite-Option fehlt oder ist nicht eindeutig.");
            return value;
        }

        public static void WriteOption(Entry e,string value)
        {
            EnsureClosed();
            EditExisting(SettingsFile,e,value);
        }
        private static void EditExisting(string file,Entry e,string value)
        {
            if(!ValidOption(e,value)) throw new InvalidOperationException("Ungültiger Grafikwert.");
            if((File.GetAttributes(file)&FileAttributes.ReadOnly)!=0) throw new IOException("Die Fortnite-Datei ist schreibgeschützt.");
            byte[] bytes=File.ReadAllBytes(file);
            var ini=new Ini(bytes);
            if(ReadOption(e,ini)==value) return;
            ini.Set(SectionFor(e),e.Target,value);
            Replace(file,bytes,ini.Bytes());
        }
#if TEST_BUILD
        internal static void TestEdit(string file,Entry e,string value) { EditExisting(file,e,value); }
        internal static string TestRead(string file,Entry e) { return ReadOption(e,new Ini(File.ReadAllBytes(file))); }
#endif
    }
}
