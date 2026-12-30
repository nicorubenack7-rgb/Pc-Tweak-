using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Taktwerk
{
    internal sealed class BackgroundTask : IDisposable
    {
        public readonly Process App;
        public readonly string Name;
        private readonly DateTime started;
        private bool changed;
        private readonly SafeProcessHandle handle;
        private readonly bool memory;
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetProcessInformation(SafeProcessHandle app,int kind,out int value,int size);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetProcessInformation(SafeProcessHandle app,int kind,ref int value,int size);
        private const int Normal=2, BelowNormal=1;

        [DllImport("kernel32.dll",SetLastError=true)]
        static extern SafeProcessHandle OpenProcess(int access,bool inherit,int id);
        [DllImport("gdi32.dll")]
        static extern int D3DKMTGetProcessSchedulingPriorityClass(SafeProcessHandle app,out int priority);
        [DllImport("gdi32.dll")]
        static extern int D3DKMTSetProcessSchedulingPriorityClass(SafeProcessHandle app,int priority);

        public BackgroundTask(Process app,bool graphics=false,bool ram=false)
        {
            App=app;
            Name=app.ProcessName;
            started=app.StartTime;
            memory=ram;
            if(graphics || ram)
            {
                handle=OpenProcess(0x0400|0x0200,false,app.Id);
                if(handle.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
        }
        public string Identity { get { return Name+"-"+App.Id+"-"+started.Ticks; } }
        public bool Exited { get { try {return App.HasExited;} catch(Exception){return false;} } }
        private bool Alive()
        {
            App.Refresh();
            return !App.HasExited && App.StartTime==started;
        }
        private bool Matches(int target)
        {
            if(!Alive()) return false;
            if(handle==null) return App.PriorityClass==(target==Normal ? ProcessPriorityClass.Normal : ProcessPriorityClass.BelowNormal);
            int value;
            if(memory)
            {
                if(!GetProcessInformation(handle,0,out value,4)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                return value==(target==Normal ? 5 : 4);
            }
            if(D3DKMTGetProcessSchedulingPriorityClass(handle,out value)!=0)
                throw new InvalidOperationException("GPU-Priorität nicht lesbar.");
            return value==target;
        }
        private void Set(int target)
        {
            if(handle==null) App.PriorityClass=target==Normal ? ProcessPriorityClass.Normal : ProcessPriorityClass.BelowNormal;
            else if(memory)
            {
                int value=target==Normal ? 5 : 4;
                if(!SetProcessInformation(handle,0,ref value,4)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            else if(D3DKMTSetProcessSchedulingPriorityClass(handle,target)!=0)
                throw new InvalidOperationException("Windows hat die GPU-Priorität abgelehnt.");
        }
        public bool Ready { get { return Matches(Normal); } }
        public bool Active { get { return changed && Matches(BelowNormal); } }
        public void Lower()
        {
            if(!Ready) throw new InvalidOperationException("Prozess nicht mehr verfügbar oder Priorität geändert.");
            Set(BelowNormal);
            changed=true;
            if(!Active) throw new InvalidOperationException("Priorität nicht bestätigt.");
        }
        public void Restore()
        {
            if(Active)
            {
                Set(Normal);
                if(!Ready && !Exited) throw new InvalidOperationException("Rücknahme nicht bestätigt.");
            }
            changed=false;
        }
        public void Dispose()
        {
            try { Restore(); } catch(Exception) {}
            if(handle!=null) handle.Dispose();
            App.Dispose();
        }
    }
}
