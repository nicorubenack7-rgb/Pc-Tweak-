using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Windows.Forms;

namespace Taktwerk
{
    internal sealed class LanOption
    {
        public Guid Id;
        public string Adapter, Keyword, Value;
        public string Title { get { return Keyword=="*EEE" ? "Energy Efficient Ethernet" : "Interrupt-Moderation"; } }
        public string Target { get { return Value=="1" ? "0" : "1"; } }
        public static List<LanOption> Read()
        {
            var list=new List<LanOption>();
            var adapters=new Dictionary<string,Guid>();
            const string root=@"root\StandardCimv2";
            using(var query=new ManagementObjectSearcher(root,"SELECT * FROM MSFT_NetAdapter WHERE HardwareInterface=True AND InterfaceType=6"))
            using(var rows=query.Get())
                foreach(ManagementObject row in rows)
                using(row)
                {
                    Guid id;
                    if(Guid.TryParse(Convert.ToString(row["InterfaceGuid"]),out id))
                        adapters[Convert.ToString(row["Name"])]=id;
                }
            using(var query=new ManagementObjectSearcher(root,"SELECT * FROM MSFT_NetAdapterAdvancedPropertySettingData WHERE RegistryKeyword='*EEE' OR RegistryKeyword='*InterruptModeration'"))
            using(var rows=query.Get())
                foreach(ManagementObject row in rows)
                using(row)
                {
                    Guid id;
                    string name=Convert.ToString(row["Name"]);
                    if(!adapters.TryGetValue(name,out id)) continue;
                    var values=row["RegistryValue"] as string[];
                    var valid=row["ValidRegistryValues"] as string[];
                    if(values==null || values.Length!=1 || valid==null || valid.Length!=2 ||
                        !valid.Contains("0") || !valid.Contains("1") || !valid.Contains(values[0])) continue;
                    list.Add(new LanOption { Id=id, Adapter=name, Keyword=Convert.ToString(row["RegistryKeyword"]), Value=values[0] });
                }
            return list;
        }

        // Only a parsed GUID, one of two fixed NDIS keywords and a binary state enter this command.
        internal string Script(bool test)
        {
            if((Keyword!="*EEE" && Keyword!="*InterruptModeration") || (Value!="0" && Value!="1") || Id==Guid.Empty)
                throw new InvalidOperationException("Ungültige Treibereigenschaft.");
            return @"$ErrorActionPreference='Stop';
Import-Module ($PSHOME+'\Modules\NetAdapter\NetAdapter.psd1');
$a=@(NetAdapter\Get-NetAdapter -Physical | Where-Object { $_.InterfaceType -eq 6 -and [guid]$_.InterfaceGuid -eq [guid]'"+Id.ToString("D")+@"' });
if($a.Count -ne 1){exit 11};
$p=@(NetAdapter\Get-NetAdapterAdvancedProperty -AllProperties | Where-Object { $_.Name -eq $a[0].Name -and $_.RegistryKeyword -eq '"+Keyword+@"' });
if($p.Count -ne 1 -or $p[0].RegistryValue.Count -ne 1 -or $p[0].RegistryValue[0] -ne '"+Value+@"' -or $p[0].ValidRegistryValues.Count -ne 2 -or $p[0].ValidRegistryValues -notcontains '0' -or $p[0].ValidRegistryValues -notcontains '1'){exit 12};
"+(test ? "exit 0" : "NetAdapter\\Set-NetAdapterAdvancedProperty -InputObject $p[0] -RegistryValue '"+Target+"' -Confirm:$false -ErrorAction Stop");
        }
        internal int Execute(bool test)
        {
            string exe=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            var start=new ProcessStartInfo(exe,"-NoLogo -NoProfile -NonInteractive -Command \""+Script(test).Replace("\r"," ").Replace("\n"," ")+"\""){
                UseShellExecute=true, WindowStyle=ProcessWindowStyle.Hidden, WorkingDirectory=Environment.SystemDirectory };
            if(!test) start.Verb="runas";
            using(var proc=Process.Start(start))
            {
                if(!proc.WaitForExit(30000)) throw new TimeoutException("Windows antwortet noch nicht. Bitte später den Treiberwert erneut prüfen.");
                return proc.ExitCode;
            }
        }
    }

    internal sealed partial class Dashboard
    {
        private void RenderEthernet()
        {
            try
            {
                var options=LanOption.Read();
                foreach(var option in options)
                {
                    bool on=option.Value=="1";
                    string detail=option.Keyword=="*EEE" ?
                        "Ohne EEE entfällt bei aktiver Energiesparfunktion die Aufwachzeit des LAN-Ports. Der Stromverbrauch kann steigen." :
                        "Ohne Bündelung kann der PC Pakete früher bearbeiten. Mehr CPU-Last kann bei hohen Datenraten zu Rucklern führen.";
                    AddCard(option.Title+" · "+option.Adapter,detail,
                        (on ? "An → Aus" : "Aus → An")+"  ·  Admin  ·  LAN trennt sich kurz",
                        on ? "Ausschalten" : "Einschalten",()=>ChangeEthernet(option));
                }
                if(options.Count==0) AddCard("Kein passender LAN-Treiber","Nur physische Ethernet-Adapter mit eindeutigen Ein-/Aus-Werten werden unterstützt.","Keine Änderung","Aktualisieren",Render);
            }
            catch(Exception ex) { AddCard("LAN nicht abrufbar",ex.Message,"Keine Änderung","Aktualisieren",Render); }
        }
        private void ChangeEthernet(LanOption option)
        {
            string change=option.Adapter+" · "+option.Title+(option.Value=="1" ? " von An auf Aus" : " von Aus auf An");
            if(MessageBox.Show(this,change+"?\n\nDer Adapter startet neu. Spiele, Anrufe und Downloads können abbrechen. Die Änderung bleibt gespeichert. Zum Zurücksetzen hier die Gegenrichtung wählen.\n\nWindows fragt nach Administratorrechten.",
                "LAN-Einstellung",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
            try
            {
                int code=option.Execute(false);
                if(code!=0) throw new InvalidOperationException("Treiber hat die Änderung nicht bestätigt. Status "+code+".");
                if(!LanOption.Read().Any(x=>x.Id==option.Id && x.Keyword==option.Keyword && x.Value==option.Target))
                    throw new InvalidOperationException("Neuer Wert noch nicht bestätigt. Nach dem Wiederverbinden erneut prüfen.");
                MessageBox.Show(this,change+"\nTreiberwert bestätigt. Die Verbindung kann noch neu aufgebaut werden.","LAN geändert");
            }
            catch(System.ComponentModel.Win32Exception ex) { MessageBox.Show(this,ex.NativeErrorCode==1223 ? "Abgebrochen." : ex.Message,"LAN"); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"LAN"); }
            Render();
        }
    }
}
