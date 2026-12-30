# itsNico PC Tweaks

Windows utility for reviewing system information, managing performance settings, and tracking reversible configuration changes.

## Unter Windows bauen

Führe in PowerShell im Projektordner `.\Build.ps1` aus. Das Skript verwendet den C#-Compiler von .NET Framework und erstellt `itsNico.exe`.

## Starten

Die App verwendet weiterhin die Lizenzaktivierung. Starte deinen vorhandenen Lizenzdienst und verwende einen deiner ausgestellten Schlüssel. Ohne Konfigurationsdatei verbindet sich der Client mit dem lokalen Dienst auf Port 8765. Für einen entfernten Dienst trägst du dessen HTTPS-Aktivierungsadresse in eine lokale Datei namens `Lizenzserver.txt` neben der EXE ein. Siehe [Lizenzdienst](LIZENZDIENST.md).

Die MIT-Lizenz gilt für den Quellcode dieses Pakets. Der private Signaturschlüssel, die Lizenzdatenbank und die ausgestellten Schlüssel gehören in dein privates Admin-Paket.
