using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Taktwerk
{
    internal static class LicenseClient
    {
        private static readonly Regex KeyPattern = new Regex(@"\AINT(?:-[0-9A-HJKMNP-TV-Z]{4}){3}\z");

        public static string Normalize(string key)
        {
            return (key ?? "").Trim().ToUpperInvariant();
        }

        public static bool ValidKeyFormat(string key)
        {
            return KeyPattern.IsMatch(key);
        }

        public static Uri Endpoint()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Lizenzserver.txt");
            string endpoint = File.Exists(path) ? File.ReadAllText(path).Trim() : "http://127.0.0.1:8765/activate";
            Uri uri;
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out uri) || !String.IsNullOrEmpty(uri.UserInfo)
                || !String.IsNullOrEmpty(uri.Query) || !String.IsNullOrEmpty(uri.Fragment)
                || (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
                throw new InvalidOperationException("In Lizenzserver.txt muss eine HTTPS-Adresse des Aktivierungsdienstes stehen.");
            return uri;
        }

        public static string DeviceFingerprint()
        {
            using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
            {
                string value = key == null ? null : key.GetValue("MachineGuid") as string;
                Guid machine;
                if (!Guid.TryParse(value, out machine) || machine == Guid.Empty)
                    throw new InvalidOperationException("Windows hat keine Gerätekennung bereitgestellt.");
                using (var hash = SHA256.Create())
                    return Hex(hash.ComputeHash(Encoding.UTF8.GetBytes("itsNico-Windows-PC-v1\n" + machine.ToString("D"))));
            }
        }

        private static string Hex(byte[] value)
        {
            return BitConverter.ToString(value).Replace("-", "").ToLowerInvariant();
        }

        public static void Verify(Uri endpoint, string key, string device)
        {
            if (!ValidKeyFormat(key)) throw new InvalidOperationException("Verwende das Format INT-XXXX-XXXX-XXXX.");
            byte[] random = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(random);
            string nonce = Hex(random);
            byte[] data = Encoding.UTF8.GetBytes(String.Join("\n", new[] { key, device, nonce }));
            var request = (HttpWebRequest)WebRequest.Create(endpoint);
            request.Method = "POST";
            request.ContentType = "text/plain; charset=utf-8";
            request.ContentLength = data.Length;
            request.Timeout = 9000;
            request.ReadWriteTimeout = 9000;
            request.AllowAutoRedirect = false;
            request.MaximumResponseHeadersLength = 16;
            if (endpoint.IsLoopback) request.Proxy = null;
            string response;
            try
            {
                using (var body = request.GetRequestStream()) body.Write(data, 0, data.Length);
                using (var result = (HttpWebResponse)request.GetResponse())
                {
                    if (result.StatusCode != HttpStatusCode.OK)
                        throw new InvalidOperationException("Der Lizenzdienst hat keine Aktivierung bestätigt.");
                    using (var stream = result.GetResponseStream())
                    {
                        byte[] buffer = new byte[1024];
                        int size = 0;
                        while (size < buffer.Length)
                        {
                            int read = stream.Read(buffer, size, buffer.Length - size);
                            if (read == 0) break;
                            size += read;
                        }
                        if (size == buffer.Length) throw new InvalidOperationException("Die Lizenzantwort war ungültig.");
                        response = Encoding.ASCII.GetString(buffer, 0, size);
                    }
                }
            }
            catch (WebException ex)
            {
                using (var error = ex.Response as HttpWebResponse)
                {
                    if (error != null && error.StatusCode == HttpStatusCode.Conflict)
                        throw new InvalidOperationException("Dieser Schlüssel ist bereits an einen anderen PC gebunden.");
                    if (error != null && error.StatusCode == HttpStatusCode.NotFound)
                        throw new InvalidOperationException("Dieser Lizenzschlüssel ist ungültig.");
                    if (error != null && (int)error.StatusCode == 429)
                        throw new InvalidOperationException("Zu viele Fehlversuche. Warte eine Minute und versuche es erneut.");
                }
                throw new InvalidOperationException("Der Lizenzdienst ist gerade nicht erreichbar. Prüfe die Verbindung und Lizenzserver.txt.");
            }
            byte[] signature;
            try { signature = Convert.FromBase64String(response); }
            catch (FormatException) { throw new InvalidOperationException("Die Lizenzantwort konnte nicht bestätigt werden."); }

            byte[] proof = Encoding.UTF8.GetBytes(String.Join("\n", new[] { "itsNico-license-v1", key, device, nonce }));
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LicensePublicKey"))
            using (var reader = new StreamReader(stream))
            using (var verifier = new RSACryptoServiceProvider(new CspParameters(24)))
            using (var hash = SHA256.Create())
            {
                verifier.PersistKeyInCsp = false;
                verifier.FromXmlString(reader.ReadToEnd());
                if (!verifier.VerifyData(proof, hash, signature))
                    throw new InvalidOperationException("Die Signatur der Lizenzantwort ist ungültig.");
            }
        }
    }

    internal sealed class LicenseDialog : Form
    {
        private readonly TextBox input;
        private readonly Label status;
        private readonly Button activate;
        private bool submitting;

        public LicenseDialog()
        {
            Text = "itsNico · Aktivierung";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize = new Size(480, 340);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Color.FromArgb(242, 248, 254);
            Font = SystemFonts.MessageBoxFont;
            Color ink = Color.FromArgb(21, 42, 69);
            var mark = new PictureBox { Location = new Point(29, 26), Size = new Size(44, 44), Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom };
            Controls.Add(mark);
            AddLabel("itsNico", 86, 27, 345, 26, ink, true);
            AddLabel("Utility 1.0", 87, 52, 345, 21, ink, false);
            AddLabel("Lizenz aktivieren", 29, 96, 410, 29, ink, true);
            AddLabel("Der Lizenzschlüssel wird bei der ersten Aktivierung an diesen Windows-PC gebunden.", 29, 130, 420, 42, ink, false);
            AddLabel("Lizenzschlüssel", 29, 176, 420, 18, ink, true);
            input = new TextBox { Location = new Point(29, 198), Width = 421, CharacterCasing = CharacterCasing.Upper,
                MaxLength = 64, AccessibleName = "Lizenzschlüssel im Format INT-XXXX-XXXX-XXXX" };
            Controls.Add(input);
            status = AddLabel("Format: INT-XXXX-XXXX-XXXX", 29, 232, 421, 43, ink, false);
            activate = new RoundedButton { Text = "Aktivieren und öffnen", Location = new Point(257, 280), Size = new Size(193, 38),
                FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(183, 223, 251), ForeColor = ink, UseVisualStyleBackColor = false };
            activate.FlatAppearance.BorderColor = Color.FromArgb(157, 202, 235);
            activate.Click += Submit;
            Controls.Add(activate);
            var cancel = new RoundedButton { Text = "Beenden", Location = new Point(29, 280), Size = new Size(108, 38), DialogResult = DialogResult.Cancel };
            Controls.Add(cancel);
            AcceptButton = activate;
            CancelButton = cancel;
            ActiveControl = input;
        }

        private Label AddLabel(string text, int x, int y, int width, int height, Color foreground, bool strong)
        {
            var label = new Label { Text = text, Location = new Point(x, y), Size = new Size(width, height), ForeColor = foreground };
            if (strong) label.Font = new Font(Font, FontStyle.Bold);
            Controls.Add(label);
            return label;
        }

        private async void Submit(object sender, EventArgs e)
        {
            if (submitting) return;
            string key = LicenseClient.Normalize(input.Text);
            if (!LicenseClient.ValidKeyFormat(key))
            {
                status.Text = "Gib einen Schlüssel im Format INT-XXXX-XXXX-XXXX ein.";
                input.Focus();
                return;
            }
            submitting = true;
            input.Enabled = activate.Enabled = false;
            status.Text = "Lizenz wird geprüft …";
            try
            {
                await Task.Run(() => LicenseClient.Verify(LicenseClient.Endpoint(), key, LicenseClient.DeviceFingerprint()));
                if (!IsDisposed && Visible)
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed && Visible)
                {
                    status.Text = ex.Message;
                    input.Enabled = activate.Enabled = true;
                    input.Focus();
                }
            }
            finally { submitting = false; }
        }
    }
}
