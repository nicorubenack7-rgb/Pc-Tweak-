using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace Taktwerk
{
    internal sealed class ResourceProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Info
        {
            public uint Size;
            public UIntPtr Commit, Limit, Peak, Total, Free, Cache, Kernel, Paged, NonPaged, Page;
            public uint Handles, Processes, Threads;
        }
        [DllImport("psapi.dll")]
        private static extern bool GetPerformanceInfo(out Info info, int size);
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        private static Info Read()
        {
            Info i;
            if (!GetPerformanceInfo(out i, Marshal.SizeOf(typeof(Info)))) throw new IOException("Speicherdaten fehlen.");
            return i;
        }
        public static int MemoryUsed()
        {
            try { var i = Read(); return (int)Math.Round(100 - 100.0 * i.Free.ToUInt64() / i.Total.ToUInt64()); }
            catch (IOException) { return -1; }
        }
        public static string Space()
        {
            try
            {
                var disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                return disk.Name.Substring(0,2) + "  " + (disk.AvailableFreeSpace / 1073741824d).ToString("F1") + " GiB frei";
            }
            catch (IOException) { return "Speicherplatz unbekannt"; }
        }

        private string top;
        private static Dictionary<string, double> CpuSnapshot()
        {
            var times=new Dictionary<string,double>();
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    try
                    {
                        if (p.Id==0 || p.Id==4) continue;
                        times[p.ProcessName+" · PID "+p.Id]=p.TotalProcessorTime.TotalSeconds;
                    }
                    catch (System.ComponentModel.Win32Exception) {}
                    catch (InvalidOperationException) {}
                    catch (NotSupportedException) {}
                }
            return times;
        }
        private double avg, peak, free, commit;
        public static async Task<ResourceProbe> Measure(int seconds)
        {
            var result = new ResourceProbe { free = Double.MaxValue };
            var start=CpuSnapshot();
            var timer=Stopwatch.StartNew();
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) throw new IOException("CPU-Zähler fehlt.");
            for (int n = 0; n < seconds; n++)
            {
                await Task.Delay(1000).ConfigureAwait(false);
                long a,b,c;
                if (!GetSystemTimes(out a, out b, out c) || b+c <= kernel+user) throw new IOException("CPU-Zähler ungültig.");
                double load = Math.Max(0, Math.Min(100, 100 - 100.0*(a-idle)/(b+c-kernel-user)));
                result.avg += load / seconds;
                result.peak = Math.Max(result.peak, load);
                idle=a; kernel=b; user=c;
                var i=Read();
                result.free = Math.Min(result.free, i.Free.ToUInt64()*i.Page.ToUInt64()/1048576d);
                result.commit = Math.Max(result.commit, 100.0*i.Commit.ToUInt64()/i.Limit.ToUInt64());
            }

            var end=CpuSnapshot();
            var ordered=end.Where(k=>start.ContainsKey(k.Key) && k.Value>start[k.Key])
                .OrderByDescending(k=>k.Value-start[k.Key]).Take(2)
                .Select(k=>k.Key+" ("+((k.Value-start[k.Key])*100/timer.Elapsed.TotalSeconds/Environment.ProcessorCount).ToString("F1")+" %)");
            result.top=String.Join(", ",ordered);
            return result;
        }
        public override string ToString()
        {
            return String.Format("CPU Ø {0:F0} % · Spitze {1:F0} % · RAM verfügbar mindestens {2:F0} MiB · Commit maximal {3:F0} %",avg,peak,free,commit) + (String.IsNullOrEmpty(top) ? "" : "\n     Höchste messbare CPU-Anteile   " + top);
        }
        public string Hint()
        {
            return (free < 1024 || commit >= 90 ? "Speicher knapp. Teste ohne unbenutzte Apps und vergleiche erneut. " : "")
                + (avg >= 90 ? "Hohe CPU-Last. Im Task-Manager nach CPU sortieren. " : "")
                + "Einzelne Kerne und GPU können auch bei niedriger Gesamtlast ausgelastet sein.";
        }
    }

    internal sealed class FrameSample
    {
        public double Fps, Low, P99, Duration;
        public string App, Metric;
        public static FrameSample Load(string path)
        {
            if (new FileInfo(path).Length > 128*1024*1024) throw new InvalidDataException("CSV größer als 128 MiB.");
            using (var csv=new TextFieldParser(path))
            {
                csv.SetDelimiters(",");
                string[] header=csv.ReadFields() ?? new string[0];
                int app=Array.IndexOf(header,"Application"), pid=Array.IndexOf(header,"ProcessID"),
                    chain=Array.IndexOf(header,"SwapChainAddress"), time=Array.IndexOf(header,"FrameTime");
                if (time<0) time=Array.IndexOf(header,"MsBetweenPresents");
                if (app<0 || time<0 || pid<0 || chain<0) throw new InvalidDataException("PresentMon-CSV mit Application, ProcessID, SwapChainAddress und FrameTime oder MsBetweenPresents erforderlich.");
                string id=null, name=null;
                var frames=new List<double>();
                while (!csv.EndOfData)
                {
                    var r=csv.ReadFields();
                    if (r==null || r.Length!=header.Length || r[app].Length==0) throw new InvalidDataException("Ungültige CSV-Zeile.");
                    string key=r[app]+"|"+r[pid]+"|"+r[chain];
                    if (id!=null && key!=id) throw new InvalidDataException("Bitte nur ein Spiel und eine Swapchain pro Aufnahme exportieren.");
                    id=key; name=r[app];
                    double ms;
                    if (frames.Count==0 && (r[time]=="NA" || r[time]=="")) continue;
                    if (!Double.TryParse(r[time], NumberStyles.Float, CultureInfo.InvariantCulture, out ms)
                        || Double.IsInfinity(ms) || Double.IsNaN(ms) || ms<0) throw new InvalidDataException("Ungültige Framezeit.");
                    if (ms==0 && frames.Count==0) continue;
                    if (ms==0) throw new InvalidDataException("Framezeit von null im Messlauf.");
                    frames.Add(ms);
                }
                if (frames.Count<300) throw new InvalidDataException("Mindestens 300 gültige Frames je Aufnahme erforderlich.");
                frames.Sort();
                return new FrameSample { App=name, Metric=header[time], Fps=1000/frames.Average(),
                    Duration=frames.Sum()/1000, P99=frames[(int)Math.Ceiling(frames.Count*.99)-1],
                    Low=1000/frames.Skip(frames.Count-(int)Math.Ceiling(frames.Count*.01)).Average() };
            }
        }
        public override string ToString()
        {
            return String.Format("{0:F1} s · Ø {1:F1} FPS · 1%-Low {2:F1} FPS · P99 {3:F2} ms",Duration,Fps,Low,P99);
        }
        public string Compare(FrameSample b)
        {
            if (!String.Equals(App,b.App,StringComparison.OrdinalIgnoreCase) || Metric!=b.Metric)
                throw new InvalidDataException("Spiel oder Messgröße stimmen nicht überein.");
            return App+" · "+Metric+"\r\nA   "+this+"\r\nB   "+b+
                String.Format("\r\n\r\nB gegenüber A    FPS {0:+0.0;-0.0;0} %    1%-Low {1:+0.0;-0.0;0} %    P99 {2:+0.00;-0.00;0} ms",
                100*(b.Fps/Fps-1),100*(b.Low/Low-1),b.P99-P99)+
                "\r\nHöhere FPS und niedrigere P99-Zeit sind günstiger.\r\n1%-Low = 1000 / Mittelwert der langsamsten 1 % der Framezeiten in ms."+
                (Math.Abs(b.Duration-Duration)>Duration*.1 ? "\r\nAchtung, die Messdauer weicht um mehr als 10 % ab." : "")+
                "\r\nGleiche Szene mehrfach vergleichen. Diese Werte betreffen die Anwendung.";
        }
    }

    internal sealed partial class Dashboard
    {
        private ResourceProbe firstRun, secondRun;
        private void RenderPerformance()
        {
            AddCard("Systemcheck", "Bildwiederholrate, GPU-Zuweisung, Spielmodus, GPU-Planung, Treiberdatum und Speicherintegrität prüfen.", "Windows · Nur lesen", "Prüfen", ()=>GamingCheck(false));
            AddLogCard();
            AddCard("Systemlast vergleichen", (firstRun==null ? "Starte während der Hänger eine Messung. " : "A   "+firstRun+"\n")+
                (secondRun==null ? "Wiederhole den Test nach einer einzelnen Änderung." : "B   "+secondRun+"\n"+secondRun.Hint()),
                "15 Sekunden pro Lauf · "+ResourceProbe.Space(), toolBusy ? null : firstRun==null || secondRun!=null ? "A messen" : "B messen", MeasureLoad);
            AddCard("FPS und Ruckler vergleichen", "Wähle erst Aufnahme A, dann B aus PresentMon. Gleiche Szene, Auflösung und Dauer verwenden. Pro Datei ein Spiel und eine Swapchain.",
                "CSV-Import · Ø FPS, 1%-Low und P99", "Vergleichen", CompareFrames);
            var windows=new WindowsSettings();
            foreach(string id in new[]{"cpu-max-100","cpu-boost-on","exp-cpu-frequency"})
            {
                Entry e=entries.Single(x=>x.Id==id);
                try
                {
                    var bound=windows.Bind(e);
                    string value=windows.Read(bound);
                    string title=id=="cpu-max-100" ? "CPU-Maximum" : id=="cpu-boost-on" ? "CPU-Boost" : "Frequenzlimit";
                    string hint=e.CanChange(value) ? "Nur bei unbeabsichtigter Begrenzung testen. Wärme und Verbrauch können steigen."
                        : id=="exp-cpu-frequency" && value!="0" ? "MHz-Limit erkannt. Prüfe den Verlauf oder den Energiesparplan." : "Keine Änderung vorgeschlagen.";
                    AddCard(title+"   ·   "+ValueLabel(e,value),hint,ProcessorSettings.PlanName(bound.Scheme)+" · Netzbetrieb",
                        e.CanChange(value) ? "Prüfen" : null,()=>RunEntry(e));
                }
                catch(Exception ex) { AddCard(e.Title,ex.Message,"Nicht verfügbar",null,null); }
            }
            AddCard("Weitere Vergleichstests","Teste Hintergrundaufnahme, Spielmodus oder das Profil deiner GPU einzeln. Behalte Änderungen nur bei wiederholbarem Vorteil.",
                "Windows und Herstelleroptionen","Anzeigen",()=>{ Navigate("Bibliothek"); ResetFilters(); mode.SelectedIndex=1; });
            AddCard("Prozesse prüfen","Sortiere im Task-Manager nach CPU, Arbeitsspeicher oder Datenträger. Speichere offene Arbeit vor dem Schließen von Apps.",
                "Windows", "Öffnen",()=>RunEntry(entries.Single(x=>x.Id=="cpu-priority")));
        }
        private async void MeasureLoad()
        {
            if (toolBusy) return;
            toolBusy=true;
            try
            {
                note.Text="Messung läuft · 15 Sekunden"; Render();
                var sample=await Task.Run(()=>ResourceProbe.Measure(15));
                if (IsDisposed) return;
                if (firstRun==null || secondRun!=null) {firstRun=sample; secondRun=null;} else secondRun=sample;
                note.Text="Messung abgeschlossen. " + (secondRun==null ? "Für B genau eine Einstellung ändern." : "A und B im Leistungscheck vergleichen.");
            }
            catch(Exception ex){if (!IsDisposed) ShowError(ex);}
            finally {toolBusy=false;if(!IsDisposed && section=="Leistungscheck") Render();}
        }
        private async void CompareFrames()
        {
            if (toolBusy) return;
            using(var picker=new OpenFileDialog{Filter="PresentMon (*.csv)|*.csv",Title="A · Vorher"})
            {
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                string a=picker.FileName; picker.Title="B · Nachher"; picker.FileName="";
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                string b=picker.FileName;
                if(String.Equals(a,b,StringComparison.OrdinalIgnoreCase)){MessageBox.Show(this,"Wähle zwei verschiedene Aufnahmen.");return;}
                toolBusy=true;
                try
                {
                    string result=await Task.Run(()=>FrameSample.Load(a).Compare(FrameSample.Load(b)));
                    if(!IsDisposed) ShowReport("Bildzeiten vergleichen",result);
                }
                catch(Exception ex){if(!IsDisposed) ShowError(ex);}
                finally{toolBusy=false;if(!IsDisposed && section=="Leistungscheck") Render();}
            }
        }
    }
}
