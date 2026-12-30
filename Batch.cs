using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Taktwerk
{
    internal sealed class TweakState
    {
        public Entry Item;
        public string Before, Error;
        public bool Active { get { return Item.Id!="exp-cpu-frequency" && Error==null && Before==Item.Desired; } }
        public bool Pending { get { return Error==null && Item.CanChange(Before); } }
        public bool Visible { get { return Active || Pending; } }

        public static List<TweakState> Scan(IEnumerable<Entry> entries, IWindowsSettings settings)
        {
            var states = new List<TweakState>();
            var gameRead=FortniteProfile.SnapshotReader();
            foreach (var item in entries.Where(e=>e.Editable && e.Kind!="power"))
            {
                var state = new TweakState { Item=item };
                try
                {
                    state.Item=settings.Bind(item);
                    if (!settings.Available(state.Item)) state.Error="Nicht verfügbar";
                    else state.Before=item.Kind=="fortnite" && settings is WindowsSettings ? gameRead(item) : settings.Read(state.Item);
                }
                catch(Exception ex) { state.Error=ex.Message; }
                states.Add(state);
            }
            return states;
        }

        public static string Execute(History history, List<TweakState> states, Entry plan, string previousPlan)
        {
            var changed=new List<string>();
            var failures=new List<string>();
            var unchanged=new List<string>();
            if(plan!=null)
            {
                if(plan.Kind!="power") throw new InvalidOperationException("Ungültige Planwahl");
                try
                {
                    if(history.Apply(plan,previousPlan)) changed.Add("Energiesparplan\r\n    "+ProcessorSettings.PlanName(previousPlan)+" → "+Dashboard.ValueLabel(plan,plan.Desired));
                }
                catch(Exception ex){return "Planwechsel fehlgeschlagen. Weitere Änderungen wurden gestoppt.\r\n"+ex.Message+"\r\nBitte den Verlauf prüfen."; }
            }
            foreach(var state in states)
            {
                Entry e=state.Item;
                string name=e.Title;
                if(state.Error!=null) { (e.Gaming ? unchanged : failures).Add(name+" · "+state.Error); continue; }
                if(state.Active) { unchanged.Add(name+" · Bereits aktiv"); continue; }
                if(!state.Pending) { unchanged.Add(name+(e.IsScale?" · Bereits niedriger oder gleich":" · Kein passendes Limit")); continue; }
                try
                {
                    string detail=Dashboard.ValueLabel(e,state.Before)+" → "+Dashboard.ValueLabel(e,e.Desired);
                    if(e.IsPlanValue) detail+=" · "+ProcessorSettings.PlanName(e.Scheme)+" (Netzbetrieb)";
                    if(history.Apply(e,state.Before)) changed.Add(name+"\r\n    "+detail);
                    else unchanged.Add(name+" · Bereits aktiv");
                }
                catch(Exception ex) { failures.Add(name+" · "+ex.Message); }
            }
            return "Geändert "+changed.Count+"    Unverändert "+unchanged.Count+"    Fehler "+failures.Count+
                "\r\nRücknahme unter Werkzeuge → Verlauf.\r\n\r\n"+
                (changed.Count==0 ? "Keine Änderung bestätigt." : "GEÄNDERT\r\n"+String.Join("\r\n",changed))+
                (failures.Count==0 ? "" : "\r\n\r\nFEHLER · Verlauf prüfen\r\n"+String.Join("\r\n",failures))+
                (unchanged.Count==0 ? "" : "\r\n\r\nUNVERÄNDERT\r\n"+String.Join("\r\n",unchanged));
        }
    }

    internal sealed partial class Dashboard
    {
        private List<TweakState> snapshot;
        private IEnumerable<Entry> Tweaks { get { return snapshot.Where(s=>s.Visible).Select(s=>s.Item); } }

        private sealed class BatchPlan
        {
            public List<TweakState> States;
            public Entry Plan;
            public string Before;
        }

        private Form BatchDialog(BatchPlan batch,bool gamingOnly=false)
        {
            var form=new Form { Text="itsNico · Alle Tweaks aktivieren", StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(810,565), MinimumSize=new Size(700,475), Font=body, BackColor=Paper,
                ShowInTaskbar=false, MinimizeBox=false, Icon=Icon };
            if(gamingOnly) form.Text="itsNico · Gaming-Profil";
            var system=new WindowsSettings();
            var plans=entries.Where(e=>!gamingOnly && e.Kind=="power" && system.Available(e)).ToList();
            batch.Before=ProcessorSettings.ActiveScheme().ToString("D");
            var current=plans.FirstOrDefault(e=>e.Desired==batch.Before);
            if(current==null) plans.Insert(0,null);
            int index=plans.IndexOf(current);
            Place(form,LabelOf(gamingOnly ? "Gaming-Profil" : "Alle Tweaks aktivieren",heroHeading,Ink),22,12,620,42);
            var info=LabelOf("Nur der Energiesparplan hat mehrere Varianten. Alle unten aufgeführten Werte werden nach Bestätigung geändert, auch persönliche Eingabe- und Standby-Einstellungen. Fortnite bleibt unverändert.",body,Subtle);
            Place(form,info,25,60,758,54);
            info.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
            var choice=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Font=body, AccessibleName="Energiesparplan" };
            for(int i=0;i<plans.Count;i++)
                choice.Items.Add((plans[i]==null ? ProcessorSettings.PlanName(batch.Before) : ValueLabel(plans[i],plans[i].Desired))+(i==index?"   ·   aktuell":""));
            choice.SelectedIndex=index;
            var label=LabelOf("Energiesparplan",strong,Ink);
            var scales = new List<string> { null };
            if(gamingOnly)
            {
                label.Text = choice.AccessibleName = "3D-Auflösung";
                choice.Items.Clear();
                choice.Items.Add("Unverändert lassen");
                foreach(var option in TweakState.Scan(entries.Where(e=>e.IsScale),system).Where(x=>x.Pending))
                {
                    scales.Add(option.Item.Id);
                    choice.Items.Add(option.Item.Desired+" %   ·   "+(option.Item.Id=="fn-scale" ? "Mehr Details" : "Weniger Pixel"));
                }
                choice.SelectedIndex=0;
            }
            if(gamingOnly ? scales.Count>1 : plans.Count>1)
            {
                Place(form,label,25,122,165,27);
                Place(form,choice,205,121,360,32);
            }
            else { info.Text="Alle aufgeführten Werte werden nach Bestätigung geändert. Der aktuelle Energiesparplan bleibt erhalten."; choice.Visible=false; form.Controls.Add(choice); }
            if(gamingOnly) info.Text="Schließe Fortnite vor dem Anwenden. Weniger Details können die Bildqualität senken. Die Game-Bar-Option deaktiviert rückwirkende Clips. Maus, Tastatur und Energiesparplan bleiben unverändert.";
            var sub=LabelOf("VORSCHAU",strong,Blue);
            Place(form,sub,25,162,730,26);
            var list=new ListView { View=View.Details, CheckBoxes=false, FullRowSelect=true, MultiSelect=false,
                HeaderStyle=ColumnHeaderStyle.Nonclickable, BorderStyle=BorderStyle.FixedSingle, ForeColor=Ink,
                AccessibleName="Vorschau der Änderungen", ShowItemToolTips=true };
            list.Columns.Add("Einstellung",421); list.Columns.Add("Vorher",160); list.Columns.Add("Nachher",160);
            Place(form,list,24,195,762,293);
            list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
            list.Resize+=(s,e)=>{if(list.Columns.Count>0) list.Columns[0].Width=Math.Max(230,list.ClientSize.Width-345);};
            var cancel=ButtonOf("Abbrechen",()=>form.DialogResult=DialogResult.Cancel,false);
            var apply=ButtonOf("Jetzt aktivieren",()=>form.DialogResult=DialogResult.OK,true);
            Place(form,cancel,449,505,134,40); Place(form,apply,595,505,191,40);
            apply.Anchor=cancel.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;
            form.CancelButton=cancel;
            Action refresh=()=>{
                batch.Plan=gamingOnly || choice.SelectedIndex==index ? null : plans[choice.SelectedIndex];
                string scheme=batch.Plan==null ? batch.Before : batch.Plan.Desired;
                batch.States=TweakState.Scan(entries.Where(e=>gamingOnly ? e.Gaming && (!e.IsScale || e.Id==scales[choice.SelectedIndex]) : e.Kind!="fortnite" && e.Id!="exp-cpu-frequency").Select(e=>e.WithScheme(scheme)),system);
                if(gamingOnly && !batch.States.Any(s=>s.Visible)) throw new InvalidOperationException("Keine unterstützten Gaming-Optionen gefunden.");
                list.BeginUpdate();
                list.Items.Clear();
                if(batch.Plan!=null) list.Items.Add(new ListViewItem(new[]{"Energiesparplan",ProcessorSettings.PlanName(batch.Before),ValueLabel(batch.Plan,scheme)}));
                foreach(var state in batch.States.Where(s=>s.Pending))
                {
                    var item=state.Item;
                    list.Items.Add(new ListViewItem(new[]{item.Title,ValueLabel(item,state.Before),ValueLabel(item,item.Desired)}) {ToolTipText=item.Description});
                }
                list.EndUpdate();
                sub.Text="Vorschau    ·    "+list.Items.Count+" Änderungen    ·    "+batch.States.Count(s=>s.Active)+" bereits aktiv    ·    "+batch.States.Count(s=>!s.Visible)+" nicht anwendbar";
                apply.Text=list.Items.Count>0 ? "Jetzt aktivieren" : "Ergebnis anzeigen";
            };
            choice.SelectedIndexChanged+=(s,e)=>{if(choice.SelectedIndex>=0)refresh();};
            refresh();
            return form;
        }

#if TEST_BUILD
        internal void PreviewBatch(string path,bool gamingOnly)
        {
            var plan=new BatchPlan();
            using(var form=BatchDialog(plan,gamingOnly))
            {
                form.Opacity=0;
                form.Show();
                Application.DoEvents();
                var choice=form.Controls.OfType<ComboBox>().Single();
                int start=choice.SelectedIndex;
                for(int i=0;i<choice.Items.Count;i++)
                {
                    choice.SelectedIndex=i;
                    if(gamingOnly && plan.States.Count(s=>s.Item.IsScale)!=(i==0?0:1)) throw new InvalidOperationException("Auflösungswahl");
                    string target=plan.Plan==null?plan.Before:plan.Plan.Desired;
                    if(plan.States.Any(s=>s.Item.IsPlanValue && s.Item.Scheme!=target)) throw new InvalidOperationException("Vorschau für falschen Plan");
                }
                choice.SelectedIndex=start;
                using(var image=new Bitmap(form.Width,form.Height))
                {
                    form.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
                    image.Save(path);
                }
            }
        }
#endif
        private void ActivateGaming() { ActivateProfile(true); }
        private void ActivateAll() { ActivateProfile(false); }
        private void ActivateProfile(bool gamingOnly)
        {
            if(toolBusy) { MessageBox.Show(this,"Bitte warte, bis die laufende Prüfung abgeschlossen ist."); return; }
            var batch=new BatchPlan();
            try
            {
                using(var dialog=BatchDialog(batch,gamingOnly))
                    if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                toolBusy=true;
                UseWaitCursor=true;
                string result;
                try
                {
                    if(batch.States.Any(s=>s.Pending && s.Item.Kind=="fortnite")) FortniteProfile.EnsureClosed();
                    if(!gamingOnly && ProcessorSettings.ActiveScheme().ToString("D")!=batch.Before)
                        throw new InvalidOperationException("Der aktive Plan hat gewechselt. Nichts geändert. Bitte erneut öffnen.");
                    result=TweakState.Execute(history,batch.States,batch.Plan,batch.Before);
                }
                finally { UseWaitCursor=false; toolBusy=false; Render(); }
                ShowReport(gamingOnly ? "Gaming-Profil · Ergebnis" : "Alle Tweaks aktivieren · Ergebnis",result);
            }
            catch(Exception ex){ShowError(ex);}
        }
    }
}
