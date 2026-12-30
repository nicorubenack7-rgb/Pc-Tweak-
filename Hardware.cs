using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Taktwerk
{
    internal static class ProcessorSettings
    {
        private static readonly Guid ProcessorSubgroup = new Guid("54533251-82be-4824-96c1-47b60b740d00");
        private static readonly Guid Minimum = new Guid("893dee8e-2bef-41e0-89c6-b55d0929964c");
        private static readonly Guid Maximum = new Guid("bc5038f7-23e0-4960-96da-33abaf5935ec");
        private static readonly Guid Scheduler = new Guid("93b8b6dc-0698-4d1c-9ee4-0644e900c85d");
        private static readonly Guid ShortScheduler = new Guid("bae08b81-2d5e-4688-ad6a-13243356654b");
        private static readonly Guid IncreaseThreshold = new Guid("06cadf0e-64ed-448a-8927-ce7bf90eb35d");
        private static readonly Guid DecreaseThreshold = new Guid("12a0ab44-fe28-4fa9-b3bd-4b64f44960a6");

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")]
        private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")]
        private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, uint value);
        [DllImport("powrprof.dll")]
        private static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr subgroup, IntPtr setting, byte[] buffer, ref uint size);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemCpuSetInformation(IntPtr information, uint length, out uint returnedLength, IntPtr process, uint flags);

        private static void Check(uint result)
        {
            if (result != 0) throw new Win32Exception((int)result);
        }

        public static Guid ActiveScheme()
        {
            IntPtr pointer;
            Check(PowerGetActiveScheme(IntPtr.Zero, out pointer));
            try { return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid)); }
            finally { LocalFree(pointer); }
        }

        public static string PlanName(string schemeId)
        {
            Guid scheme;
            if (!Guid.TryParse(schemeId, out scheme)) return schemeId;
            uint size = 0;
            PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, null, ref size);
            if (size == 0 || size > 65536) return schemeId;
            var buffer = new byte[size];
            uint result = PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, buffer, ref size);
            return result == 0 ? Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0') : schemeId;
        }

        public static bool IsHybridOnly(Entry entry)
        {
            if (entry.Kind != "processor") return false;
            Guid setting = Guid.Parse(entry.Target.Split(',')[0]);
            return setting == Scheduler || setting == ShortScheduler;
        }

        public static bool HasDifferentEfficiencyClasses()
        {
            uint size;
            GetSystemCpuSetInformation(IntPtr.Zero, 0, out size, IntPtr.Zero, 0);
            if (size == 0 || size > 1024 * 1024) return false;
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                uint length;
                if (!GetSystemCpuSetInformation(buffer, size, out length, IntPtr.Zero, 0) || length > size) return false;
                int firstClass = -1;
                for (int offset = 0; offset + 8 <= length;)
                {
                    int recordSize = Marshal.ReadInt32(buffer, offset);
                    if (recordSize < 8 || recordSize > length - offset) break;
                    int type = Marshal.ReadInt32(buffer, offset + 4);
                    if (type == 0 && recordSize > 18)
                    {
                        int efficiencyClass = Marshal.ReadByte(buffer, offset + 18);
                        if (firstClass >= 0 && firstClass != efficiencyClass) return true;
                        firstClass = efficiencyClass;
                    }
                    offset += recordSize;
                }
                return false;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static uint Read(Guid scheme, Guid setting)
        {
            return Read(scheme, ProcessorSubgroup, setting);
        }

        private static uint Read(Guid scheme, Guid subgroup, Guid setting)
        {
            uint value;
            Check(PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out value));
            return value;
        }

        public static uint Read(Entry entry)
        {
            string[] target = entry.Target.Split(',');
            Guid subgroup = entry.Kind == "power-option" ? Guid.Parse(target[2]) : ProcessorSubgroup;
            return Read(Guid.Parse(entry.Scheme), subgroup, Guid.Parse(target[0]));
        }

        public static void Write(Entry entry, uint value)
        {
            Guid scheme = Guid.Parse(entry.Scheme);
            string[] target = entry.Target.Split(',');
            Guid setting = Guid.Parse(target[0]);
            Guid subgroup = entry.Kind == "power-option" ? Guid.Parse(target[2]) : ProcessorSubgroup;
            if ((setting == Scheduler || setting == ShortScheduler) && !HasDifferentEfficiencyClasses())
                throw new InvalidOperationException("Windows meldet keine CPU mit unterschiedlichen Effizienzklassen.");
            if (setting == Minimum && value > Read(scheme, Maximum))
                throw new InvalidOperationException("Das CPU-Minimum darf das Maximum des Plans nicht überschreiten.");
            if (setting == Maximum && value < Read(scheme, Minimum))
                throw new InvalidOperationException("Das CPU-Maximum darf das Minimum des Plans nicht unterschreiten. Senke zuerst das CPU-Minimum.");
            if (setting == IncreaseThreshold && value <= Read(scheme, DecreaseThreshold))
                throw new InvalidOperationException("Die Schwelle zum Erhöhen muss über der Schwelle zum Senken liegen.");
            if (setting == DecreaseThreshold && value >= Read(scheme, IncreaseThreshold))
                throw new InvalidOperationException("Die Schwelle zum Senken muss unter der Schwelle zum Erhöhen liegen.");

            Check(PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, value));
            if (ActiveScheme() == scheme)
                Check(PowerSetActiveScheme(IntPtr.Zero, ref scheme));
        }
    }

    internal static class GraphicsAdapters
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice result, uint flags);

        public static HashSet<string> DetectVendors()
        {
            var vendors = new HashSet<string>();
            for (uint index = 0; ; index++)
            {
                var result = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
                if (!EnumDisplayDevices(null, index, ref result, 0)) return vendors;
                string id = (result.DeviceId ?? "").ToUpperInvariant();
                if (id.Contains("VEN_10DE")) vendors.Add("NVIDIA");
                if (id.Contains("VEN_1002")) vendors.Add("AMD");
                if (id.Contains("VEN_8086")) vendors.Add("Intel");
            }
        }
    }
}
