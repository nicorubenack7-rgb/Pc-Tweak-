# itsNico Lizenzdienst

Der Installer und die portable App enthalten nur den öffentlichen Signaturschlüssel. Der Dienst benötigt die dazu passende Datei signing-key.pem und licenses.sqlite aus dem privaten Admin-Paket. Die Liste der ausgebbaren Schlüssel liegt separat. Verteile an andere Personen die App und jeweils ihren Schlüssel.

## Lokal betreiben

1. Entpacke das private Admin-Paket. Der Dienst benötigt Node.js 24 LTS oder neuer.
2. Starte unter Windows Start-Lizenzserver.cmd. Alternativ führe im entpackten Ordner `node license-service.mjs serve --data=server-data` aus.
3. Solange der Dienst läuft, erreicht ihn die App auf demselben Computer standardmäßig unter `http://127.0.0.1:8765/activate`.

Die App fragt beim Start erneut nach dem Schlüssel. Ein gültiger Schlüssel kann auf seinem gebundenen PC wiederverwendet werden. Die App speichert ihn nicht auf der Festplatte.

## Für Nutzer auf anderen PCs bereitstellen

### Cloudflare Workers und D1

Workers stellt eine Adresse unter workers.dev bereit. D1 hält die Gerätebindungen dauerhaft. Du brauchst ein angemeldetes Cloudflare-Konto, eine aktivierte workers.dev-Subdomain und das private Admin-Paket. Die anfängliche Liste mit Klartextschlüsseln bleibt auf deinem PC.

1. Melde Wrangler mit `npx wrangler@4 login` an.
2. Erstelle die leere Datenbank mit `npx wrangler@4 d1 create itsnico-licenses` und kopiere ihre ID.
3. Beende den bisherigen lokalen Dienst, wenn dessen Datenbank in die Cloud umzieht. So gehen Aktivierungen während des Umzugs nicht verloren.
4. Starte aus dem Quellcodeordner den kombinierten Deploy- und Installer-Build. `ServerData` zeigt auf den Ordner mit der aktuellen Datenbank und dem privaten Signaturschlüssel.

```powershell
./Deploy-Cloudflare.ps1 -DatabaseId DEINE-D1-ID -ServerData Pfad-zu-server-data -Compiler Pfad-zu-makensis.exe -Destination ./itsNico-Kunden-Setup.exe
```

Das Skript migriert Schlüssel-Hashes und bestehende Bindungen. Es speichert den Signaturschlüssel als Worker-Secret. Der Setup-Build prüft die tatsächliche HTTPS-Adresse mit einer signierten Testanfrage. Bestehende D1-Bindungen werden durch einen erneuten Import beibehalten. Nach dem Wechsel ist D1 die aktive Datenbank.

[Cloudflare Workers und workers.dev](https://developers.cloudflare.com/workers/configuration/routing/workers-dev/) · [D1-Tarife und Quoten](https://developers.cloudflare.com/d1/platform/pricing/) · [Wrangler D1](https://developers.cloudflare.com/workers/wrangler/commands/d1/)

### Eigener HTTPS-Server

Betreibe genau einen gemeinsamen Lizenzdienst über HTTPS. Du kannst einen vorhandenen HTTPS-Reverse-Proxy auf `http://127.0.0.1:8765` weiterleiten lassen oder ein TLS-Zertifikat und dessen Schlüssel direkt an den Dienst übergeben.

```powershell
node license-service.mjs serve --data=server-data --bind=0.0.0.0 --port=443 --cert=fullchain.pem --tls-key=privkey.pem
```

In `Lizenzserver.txt` steht dann zum Beispiel `https://lizenzen.example.org/activate`. Die Datei liegt neben `itsNico.exe`. Falls du den Installer neu packst, ändere die Datei im Quellcodeordner vor dem Installer-Build. Bei einer vorhandenen Installation wird eine bereits angepasste Adresse beibehalten.

Verwende für alle Installationen dieselbe Datenbank und denselben Signaturschlüssel. Eine unabhängige Kopie würde eigene Gerätebindungen führen. Sichern kannst du den Datenordner, während der Dienst gestoppt ist. Bei einem Serverumzug wird der Datenordner gemeinsam umgezogen.

## Lizenzstatus

```powershell
node license-service.mjs status --data=server-data
```

Die 10.000 gelieferten Schlüssel sind gültig und zunächst frei. Die erste erfolgreiche Aktivierung bindet den Schlüssel in der Datenbank an die gehashte Windows-Gerätekennung. Ein anderer PC wird für denselben Schlüssel abgelehnt. Nach einer Windows-Neuinstallation kann sich die Gerätekennung ändern.

Der Server speichert die Lizenzschlüssel als Hashes, die Gerätekennung als gerätegebundenen Hash und den Zeitpunkt der ersten Aktivierung. Die App übermittelt keinen Gerätenamen. Die lokale Testadresse ist für Prüfungen auf dem Servercomputer vorgesehen. Für die Verteilung braucht die App eine erreichbare HTTPS-Adresse.

[Node.js SQLite](https://nodejs.org/api/sqlite.html) · [Node.js Crypto](https://nodejs.org/api/crypto.html) · [SQLite RETURNING](https://www.sqlite.org/lang_returning.html) · [Microsoft RSA-Signaturen](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.rsacryptoserviceprovider.verifydata)
