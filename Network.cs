using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace Taktwerk
{
    internal static class NetworkActions
    {
        public static Task<string> RunDiagnostic(string action)
        {
            switch (action)
            {
                case "ip-config": return WindowsCommand.RunReport("ipconfig.exe", "/all");
                case "wifi-status": return WindowsCommand.RunReport("netsh.exe", "wlan show interfaces");
                case "ethernet-stats": return WindowsCommand.RunReport("netstat.exe", "-e");
                case "tcp-settings": return WindowsCommand.RunReport("netsh.exe", "interface tcp show global");
                case "gateway": return PingGateway();
                default: throw new InvalidOperationException("Unbekannte Netzwerkdiagnose.");
            }
        }

        public static Task FlushDns()
        {
            return Task.Run(() =>
            {
                bool elevated;
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                    elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);

                var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/flushdns")
                {
                    UseShellExecute = !elevated,
                    CreateNoWindow = elevated,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    Verb = elevated ? "" : "runas"
                };
                using (var process = Process.Start(info))
                {
                    WindowsCommand.WaitForExit(process);
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException("Der DNS-Cache konnte nicht geleert werden. Windows-Fehlercode: " + process.ExitCode + ".");
                }
            });
        }

        private static async Task<string> PingGateway()
        {
            IPAddress address = NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(adapter => adapter.GetIPProperties().GatewayAddresses.Cast<GatewayIPAddressInformation>())
                .Select(gateway => gateway.Address)
                .Where(ip => !IPAddress.Any.Equals(ip) && !IPAddress.IPv6Any.Equals(ip))
                .OrderBy(ip => ip.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
                .FirstOrDefault();
            if (address == null) return "Windows meldet kein aktives Standardgateway.";

            var report = new StringBuilder().AppendLine("Gateway: " + address).AppendLine();
            int answers = 0;
            long total = 0;
            using (var ping = new Ping())
            {
                for (int attempt = 1; attempt <= 4; attempt++)
                {
                    PingReply reply = await ping.SendPingAsync(address, 1000).ConfigureAwait(false);
                    if (reply.Status == IPStatus.Success)
                    {
                        answers++;
                        total += reply.RoundtripTime;
                        report.AppendLine("Antwort " + attempt + ": " + reply.RoundtripTime + " ms");
                    }
                    else report.AppendLine("Versuch " + attempt + ": " + reply.Status);
                }
            }
            report.AppendLine().AppendLine(answers + " von 4 Antworten.");
            if (answers > 0) report.AppendLine("Durchschnitt: " + ((double)total / answers).ToString("0.#") + " ms");
            return report.ToString();
        }
    }
}

