using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;

namespace Taktwerk
{
    internal sealed partial class Dashboard
    {
        private static readonly Dictionary<string,string> SessionApps =
            new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
                {"EpicGamesLauncher","Epic Games Launcher"}, {"EpicWebHelper","Epic Games Launcher"},
                {"steam","Steam"}, {"steamwebhelper","Steam"}, {"GalaxyClient","GOG Galaxy"},
                {"UbisoftConnect","Ubisoft Connect"}, {"Battle.net","Battle.net"},
                {"chrome","Google Chrome"}, {"firefox","Firefox"}, {"msedge","Microsoft Edge"},
                {"NVIDIA Overlay","NVIDIA Overlay"}, {"CrosshairX","Crosshair X"}, {"Medal","Medal"},
                {"Teams","Microsoft Teams"}, {"ms-teams","Microsoft Teams"}, {"Slack","Slack"},
                {"Vivaldi","Vivaldi"}, {"DiscordCanary","Discord Canary"}, {"DiscordPTB","Discord PTB"},
                {"EADesktop","EA app"}, {"RiotClientUx","Riot Client"}, {"RiotClientUxRender","Riot Client"},
                {"brave","Brave"}, {"opera","Opera"}, {"Discord","Discord"}, {"Spotify","Spotify"}
            };
        private readonly Dictionary<string,List<BackgroundTask>> lowered=new Dictionary<string,List<BackgroundTask>>();

        private static Dictionary<string,List<BackgroundTask>> Candidates(bool graphics=false,bool ram=false)
        {
            var result=new Dictionary<string,List<BackgroundTask>>();
            int session;
            using(var app=Process.GetCurrentProcess()) session=app.SessionId;
            foreach(var p in Process.GetProcesses())
            {
                bool keep=false;
                BackgroundTask candidate=null;
                try
                {
                    string label;
                    if(!SessionApps.TryGetValue(p.ProcessName,out label) || p.SessionId!=session
                         || (!graphics && !ram && p.PriorityClass!=ProcessPriorityClass.Normal)) continue;
                    candidate=new BackgroundTask(p,graphics,ram);
                    if(!candidate.Ready) continue;
                    label=(ram ? "RAM · " : graphics ? "GPU · " : "CPU · ")+label;
                    if(!result.ContainsKey(label)) result.Add(label,new List<BackgroundTask>());
                    result[label].Add(candidate);
                    keep=true;
                }
                catch(System.ComponentModel.Win32Exception) {}
                catch(InvalidOperationException) {}
                catch(NotSupportedException) {}
                catch(EntryPointNotFoundException) {}
                catch(DllNotFoundException) {}
                finally { if(!keep) { if(candidate!=null) candidate.Dispose(); else p.Dispose(); } }
            }
            return result;
        }

        private void RefreshSession()
        {
            foreach(var item in lowered.ToArray())
            {
                foreach(var task in item.Value.ToArray())
                {
                    try { if(task.Active) continue; }
                    catch(Exception) { if(!task.Exited) continue; }
                    task.Dispose();
                    item.Value.Remove(task);
                }
                if(item.Value.Count==0) lowered.Remove(item.Key);
            }
        }

        private void RenderSession()
        {
            RefreshSession();
            var candidates=Candidates();
            try
            {
                foreach(var pair in Candidates(true)) candidates.Add(pair.Key,pair.Value);
                foreach(var pair in Candidates(false,true)) candidates.Add(pair.Key,pair.Value);
                var names=lowered.Keys.Union(candidates.Keys).OrderByDescending(k=>lowered.ContainsKey(k)).ThenBy(k=>k).ToArray();
                if(names.Length==0)
                    AddCard("Keine passende App läuft","Hier erscheinen Browser, Launcher, Overlays und Chat-Apps mit normaler CPU- oder GPU-Priorität.","Nur für laufende Apps","Aktualisieren",Render);
                foreach(string name in names)
                {
                    bool applied=lowered.ContainsKey(name);
                    int n=(applied ? lowered[name] : candidates[name]).Count;
                    var ids=applied ? null : candidates[name].Select(x=>x.Identity).ToArray();
                    bool gpu=name.StartsWith("GPU · ");
                    AddCard(name+" · Priorität senken",
                        applied ? "Beim normalen Schließen von itsNico wird die Priorität wiederhergestellt. Bei Störungen kannst du die Änderung sofort zurücknehmen." :
                        name.StartsWith("RAM · ") ? "Nur bei knappem RAM. Windows kann neue Speicherseiten dieser App früher verdrängen. Beim Zurückwechseln kann sie nachladen." :
                        gpu ? "Bei GPU-Auslastung kann Windows andere Grafikaufgaben bevorzugen. Videos und Overlays können ruckeln. Kein FPS-Limit." :
                        "Bei CPU-Konkurrenz kann Windows andere Aufgaben bevorzugen. Die App kann langsamer reagieren, Audio kann aussetzen.",
                        n+(n==1 ? " Prozess" : " Prozesse")+"  ·  "+(applied ? "Unter normal" : "Normal → Unter normal")+"  ·  Nur diese Sitzung",
                        applied ? "Rückgängig" : "Anwenden",()=>ChangeSession(name,ids));
                }
                if(names.Length>0) AddCard("Liste aktualisieren","Neue Prozesse behalten ihre eigene Priorität. Aktualisiere die Liste nach einem App-Neustart.","Keine automatische Änderung","Aktualisieren",Render);
            }
            finally { foreach(var task in candidates.Values.SelectMany(x=>x)) task.Dispose(); }
        }

        private void ChangeSession(string label,string[] ids)
        {
            var errors=new List<string>();
            int affected=0;
            if(ids==null)
            {
                foreach(var task in lowered[label].ToArray())
                {
                    try { task.Restore(); task.Dispose(); lowered[label].Remove(task); affected++; }
                    catch(Exception ex) {errors.Add(ex.Message);}
                }
            }
            else
            {
                if(MessageBox.Show(this,label+" für diese Sitzung auf „Unter normal“ setzen? Dies gilt auch beim Wechsel zu dieser App. Bei Rucklern zurücknehmen.",
                    "Priorität für diese Sitzung",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
                var candidates=Candidates(label.StartsWith("GPU · "),label.StartsWith("RAM · "));
                var active=new List<BackgroundTask>();
                foreach(var pair in candidates)
                    foreach(var task in pair.Value)
                    {
                        try
                        {
                            if(pair.Key==label && ids.Contains(task.Identity))
                            {
                                task.Lower();
                                active.Add(task);
                                affected++;
                            }
                        }
                        catch(Exception ex){errors.Add(ex.Message);}
                        finally{if(!active.Contains(task)) task.Dispose();}
                    }
                if(active.Count>0) lowered[label]=active;
            }
            Render();
            note.Text=label+" · "+affected+" Prozesse bearbeitet"+(errors.Count>0 ? " · "+errors.Count+" Fehler" : "");
            if(errors.Count>0) ShowReport("Priorität · Fehler",String.Join(Environment.NewLine,errors.Distinct()));
        }

        private void RestoreSession()
        {
            foreach(var task in lowered.Values.SelectMany(x=>x)) task.Dispose();
            lowered.Clear();
        }
    }
}
