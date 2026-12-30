using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading.Tasks;

namespace Taktwerk
{
    internal static class DriverActions
    {
        public static Task<string> RunDiagnostic(string action)
        {
            switch (action)
            {
                case "driver-store": return WindowsCommand.RunReport("pnputil.exe", "/enum-drivers");
                case "driver-problems": return PnpDevices("/enum-devices /connected /problem");
                case "driver-connected": return PnpDevices("/enum-devices /connected");
                case "driver-loaded": return WindowsCommand.RunReport("driverquery.exe", "/v /fo list");
                case "driver-sign": return WindowsCommand.RunReport("driverquery.exe", "/si /fo list");
                default: throw new InvalidOperationException("Unbekannte Treiberdiagnose.");
            }
        }

        private static Task<string> PnpDevices(string arguments)
        {
            if (Environment.OSVersion.Version.Build < 18362)
                throw new InvalidOperationException("Diese Abfrage benötigt mindestens Windows 10 Version 1903. Nutze auf älteren Versionen den Geräte-Manager.");
            return WindowsCommand.RunReport("pnputil.exe", arguments);
        }

        public static Task<string> Backup(string parent)
        {
            return Task.Run(() =>
            {
                string destination = Path.Combine(parent, "Taktwerk-Treiber-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                    + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                bool elevated;
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                    elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"),
                    "/export-driver * \"" + destination + "\"")
                {
                    UseShellExecute = !elevated, CreateNoWindow = elevated,
                    WindowStyle = ProcessWindowStyle.Hidden, Verb = elevated ? "" : "runas"
                };
                Directory.CreateDirectory(destination);
                try
                {
                    using (var process = Process.Start(start))
                    {
                        process.WaitForExit();
                        if (process.ExitCode != 0)
                            throw new InvalidOperationException("PnPUtil meldet Fehlercode " + process.ExitCode + ".");
                    }
                    if (Directory.GetFiles(destination, "*.inf", SearchOption.AllDirectories).Length == 0)
                        throw new InvalidOperationException("Windows hat im Zielordner keine INF-Dateien exportiert.");
                }
                catch (Exception error)
                {
                    var windowsError = error as Win32Exception;
                    if (windowsError != null && windowsError.NativeErrorCode == 1223)
                    {
                        if (Directory.GetFileSystemEntries(destination).Length == 0) Directory.Delete(destination);
                        return null;
                    }
                    throw new InvalidOperationException(error.Message + "\n\nZielordner: " + destination, error);
                }
                return destination;
            });
        }
    }
}
