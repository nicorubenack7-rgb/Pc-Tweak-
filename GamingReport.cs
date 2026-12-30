using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Taktwerk
{
    internal static class GamingReport
    {
        private static string Flag(string path, string name, int on, int off)
        {
            try
            {
                object value = Registry.GetValue(path, name, null);
                if (value is int && (int)value == on) return "Ein";
                if (value is int && (int)value == off) return "Aus";
                return "Standard / unbekannt";
            }
            catch (Exception) { return "Nicht lesbar"; }
        }

        public static string Windows()
        {
            var report = new StringBuilder("Anzeige und Treiber laut Windows\r\n");
            try
            {
                using (var search = new ManagementObjectSearcher("SELECT Name,CurrentRefreshRate,MaxRefreshRate,DriverDate,DriverVersion FROM Win32_VideoController"))
                using (var items = search.Get())
                foreach (ManagementObject item in items)
                {
                    report.AppendLine(Convert.ToString(item["Name"]));
                    uint hz = Convert.ToUInt32(item["CurrentRefreshRate"]), max = Convert.ToUInt32(item["MaxRefreshRate"]);
                    report.AppendLine(hz > 1 ? hz+" Hz aktiv"+(max>1 ? " · Adapter meldet bis "+max+" Hz" : "") : "Aktuelle Frequenz unbekannt");
                    report.AppendLine("Treiber "+item["DriverVersion"]+(item["DriverDate"]==null ? "" : " vom "+ManagementDateTimeConverter.ToDateTime((string)item["DriverDate"]).ToShortDateString()));
                }
            }
            catch (Exception) { report.AppendLine("Anzeigedaten unvollständig."); }
            report.AppendLine("\r\nGespeicherte Einstellungen · Laufzeitstatus kann abweichen");
            report.AppendLine("Spielmodus   "+Flag(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar","AutoGameModeEnabled",1,0));
            report.AppendLine("GPU-Planung (HAGS)   "+Flag(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\GraphicsDrivers","HwSchMode",2,1));
            try
            {
                using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    var apps = key==null ? new string[0] : key.GetValueNames().Where(n=>Regex.IsMatch(Convert.ToString(key.GetValue(n)),@"(?:^|;)\s*GpuPreference=1(?:;|$)")).Select(Path.GetFileName).ToArray();
                    report.AppendLine("Stromspar-GPU ausdrücklich gewählt   "+(apps.Length==0 ? "Keine Einträge" : String.Join(", ",apps)));
                }
            }
            catch(Exception) { report.AppendLine("GPU-Zuweisung nicht lesbar."); }
            report.AppendLine("Resizable BAR   Im Treiber unter Systeminformationen prüfen.");
            string integrity="Unbekannt";
            try
            {
                using(var search=new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard","SELECT SecurityServicesRunning FROM Win32_DeviceGuard"))
                using(var items=search.Get())
                foreach(ManagementObject item in items)
                {
                    var running=item["SecurityServicesRunning"] as uint[];
                    if(running!=null && running.Length>0) integrity=running.Contains(2u) ? "Aktiv" : "Nicht als aktiv gemeldet";
                }
            }
            catch(Exception) { }
            report.AppendLine("Speicherintegrität   "+integrity);
            report.AppendLine("\r\nSchutzfunktionen für Leistungstests eingeschaltet lassen.");
            report.AppendLine("HAGS und Spielmodus einzeln vergleichen. FPS allein messen keine Eingabelatenz.");
            return report.ToString();
        }

        public static string Fortnite()
        {
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FortniteGame","Saved","Logs","FortniteGame.log");
            if(!File.Exists(path)) return "Kein lokales Fortnite-Protokoll gefunden.";
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            {
                file.Position=Math.Max(0,file.Length-64L*1024*1024);
                using(var input=new StreamReader(file)) return Parse(input);
            }
        }

        public static string Parse(TextReader input)
        {
            var summaries=new List<string>();
            string line, reflex="unbekannt", time="", stamp="";
            var summary=new StringBuilder();
            var latency=new Regex(@"Reflex Low Latency mode:\s*(On\+Boost|Off|On)\b");
            var fps=new Regex(@"AvgFPS:\s*([\d.]+), HitchesPerMinute:\s*([\d.]+), Avg Hitch ([\d.]+)ms");
            var work=new Regex(@"(GT|GPU):\s+Avg ([\d.]+)ms, Hitches/Min:\s*([\d.]+)");
            while((line=input.ReadLine())!=null)
            {
                if(line.Contains("Reflex Low Latency mode:"))
                {
                    var m=latency.Match(line);
                    if(m.Success) reflex=m.Groups[1].Value;
                }
                if(!line.Contains("LogHealthSnapshot:")) continue;
                var duration=Regex.Match(line,@"MeasuredPerfTime:\s*([\d.]+) secs");
                if(duration.Success)
                {
                    time=duration.Groups[1].Value;
                    stamp=Regex.Match(line,@"\[(\d{4}\.\d\d\.\d\d-\d\d\.\d\d\.\d\d)").Groups[1].Value;
                    summary.Clear();
                }
                var f=fps.Match(line);
                if(f.Success)
                {
                    summary.Clear();
                    summary.AppendLine(stamp+"  ·  "+(time=="" ? "" : time+" s  ·  ")+f.Groups[1].Value+" FPS im Mittel");
                    summary.AppendLine(f.Groups[2].Value+" Ruckler/min  ·  Ø Rucklerdauer "+f.Groups[3].Value+" ms");
                }
                var w=work.Match(line);
                if(!w.Success || summary.Length==0) continue;
                summary.AppendLine((w.Groups[1].Value=="GT" ? "Spiel-Thread" : "GPU")+"   Ø "+w.Groups[2].Value+" ms  ·  "+w.Groups[3].Value+" Ruckler/min");
                if(w.Groups[1].Value=="GPU")
                {
                    summaries.Add(summary.ToString());
                    if(summaries.Count>4) summaries.RemoveAt(0);
                    summary.Clear();
                }
            }
            summaries.Reverse();
            return "Reflex zuletzt gemeldet   "+reflex+"\r\nZeit wie im Protokoll · keine Messung von Ping oder Eingabeverzögerung\r\n\r\n"+
                (summaries.Count==0 ? "Keine vollständigen Messabschnitte im gelesenen Protokoll." : String.Join("\r\n",summaries));
        }
    }

    internal sealed partial class Dashboard
    {
        private async void GamingCheck(bool fortnite)
        {
            if(toolBusy) return;
            toolBusy=true;
            try
            {
                string result=await Task.Run(()=>fortnite ? GamingReport.Fortnite() : GamingReport.Windows());
                if(!IsDisposed) ShowReport(fortnite ? "Fortnite · Bildzeiten" : "Systemcheck",result);
            }
            catch(Exception ex){if(!IsDisposed) ShowError(ex);}
            finally{toolBusy=false;if(!IsDisposed && section=="Leistungscheck") Render();}
        }
        private void AddLogCard()
        {
            AddCard("Fortnite · Ruckler und Reflex","Lies die letzten vier verfügbaren Messabschnitte aus dem lokalen Spielprotokoll. Prüfe Rucklerdauer, Spiel-Thread und GPU.","Nur lesen · Kein Upload","Auswerten",()=>GamingCheck(true));
        }
    }
}
