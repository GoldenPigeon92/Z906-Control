# Z906 Control

Steuerung für das Logitech Z906 in zwei Betriebsarten:

- **Pi (HTTP/WebSocket):** Das Python-Backend auf einem Raspberry Pi spricht
  über `/dev/serial0` mit dem Z906; die Avalonia-Desktop-App und die
  Avalonia-Browser-UI verbinden sich per REST/WebSocket. Geteilte
  DTOs/Clientlogik liegen in `src/Z906.Shared`.
- **Local USB (direkt, ohne Pi):** Die Windows-Desktop-App spricht das
  Serienprotokoll selbst über einen USB-Serial-Adapter am COM-Port (Standard
  `COM9`) direkt mit dem Subwoofer des Z906 – kein Raspberry Pi, kein Server
  erforderlich. Die C#-Portierung liegt unter
  `desktop/Z906.Desktop/Services/Serial/`.

Die Browser-UI nutzt weiterhin ausschließlich die HTTP-Verbindung zum Pi.

## Architektur

```
Z906-Control/
├── z906/               # Protokoll-Bibliothek (unabhängig vom Frontend)
│   ├── protocol.py     # Byte-Konstanten, Statusframe-Layout, LRC
│   ├── models.py       # Status, Inputs, Effekte, Kanal-Mapping
│   ├── client.py       # pyserial-Client (echte Hardware)
│   ├── mock.py         # In-Memory-Simulator (Entwicklung ohne Pi)
│   └── controller.py   # High-Level-Operationen + Status-Cache
├── server/             # FastAPI-Backend
│   ├── main.py         # REST + WebSocket + Polling
│   └── schemas.py      # Request-Modelle
├── desktop/            # Avalonia-Oberflächen
│   ├── Z906.Desktop/   # native Windows-App (HTTP + direkte USB-Serial)
│   │   └── Services/Serial/  # C#-Protokollport für den COM-Port
│   └── Z906.Web/       # Browser-UI (Avalonia.Browser, nur HTTP)
├── src/
│   └── Z906.Shared/    # geteilte DTOs + API-/WebSocket-Client + IZ906Backend
└── scripts/
    ├── deploy-web.ps1       # Web-UI bauen und auf den Pi übertragen
    ├── install.ps1          # Desktop-App installieren/aktualisieren
    ├── uninstall.ps1        # Desktop-App entfernen
    └── test_connection.py   # Hardware-Smoke-Test für den Pi
```

Protokoll-Referenz: [Ficik/z906-controller](https://github.com/Ficik/z906-controller)
(MIT). Seriell: **57600 Baud, 8 Datenbits, ungerade Parität, 1 Stopbit**,
**3,3-V-TTL** (kein RS232). Auf dem Pi läuft das auf `/dev/serial0`
(GPIO14/15), am PC über einen USB-Serial-Adapter auf `COM9`. DE-15 Pin 15
muss auf GND liegen.

## Projekt in VS Code öffnen

Das Projekt ist gemischt: C# (Avalonia, `desktop/`) und Python (Backend, `z906/`, `server/`).
Beides lässt sich gemeinsam in einem Fenster öffnen:

1. VS Code → **File → Open Folder…** → `C:\Pfad\zu\Z906-Control`
2. Empfohlene Extensions installieren (werden automatisch vorgeschlagen):
   **C# Dev Kit**, **Python**, optional **Avalonia for VS Code**
3. Die Solution `Z906.sln` enthält drei C#-Projekte: `Z906.Desktop`,
   `Z906.Web` und `Z906.Shared`. Starten mit
   `dotnet run --project desktop/Z906.Desktop` oder F5.

## Schnellstart (Entwicklung auf dem PC, ohne Hardware)

```bash
cd Z906-Control
python3 -m venv .venv && source .venv/bin/activate
pip install -r requirements.txt

Z906_MOCK=1 python -m server.main
```

Dann im Browser:
- API-Doku: <http://localhost:8086/docs>
- Status: <http://localhost:8086/api/status>

Der Mock simuliert Lautstärke, Inputs, Effekte, Mute, Standby und Temperatur,
damit API und WebSocket ohne Pi getestet werden können.

## Desktop-App (Avalonia)

Native Windows-Oberfläche mit umschaltbarer Verbindung (**Settings →
Connection**):

- **Pi (HTTP, Standard):** verbindet sich per REST/WebSocket mit dem
  Python-Backend, Standard `http://192.168.0.75:8086` (in den Settings
  änderbar).
- **Local USB:** spricht direkt über den COM-Port mit dem Z906, ohne Pi und
  ohne Backend.

Beide Modi nutzen dieselbe `IZ906Backend`-Abstraktion und Oberfläche.

```powershell
dotnet build desktop/Z906.Desktop/Z906.Desktop.csproj -c Debug
dotnet run  --project desktop/Z906.Desktop/Z906.Desktop.csproj
```

Benötigt das .NET SDK (getestet mit SDK 10, Ziel `net10.0`). Funktionen:
Master- und Kanal-Lautstärke (Slider), Eingang, Sound-Modus, Ein/Standby,
Mute, Temperatur und Live-Status per WebSocket inkl. Auto-Reconnect.

Die Settings-Karten sind einzeln aufklappbar (*Automation*, *Startup profile*,
*Personalization*, *Connection*, *Diagnostics*):

- **Automation:** *Autostart*, *Auto power* (beim App-Start einschalten, beim
  Beenden in Standby) und *Sleep / wake power* (Z906 beim Schlafen des PCs in
  den Standby schalten und beim Aufwachen wieder einschalten – in beiden Modi).
- **Startup profile:** Eingang, Sound-Modus sowie Master/Rear/Center/Sub werden
  beim Auto-Power-Start automatisch gesetzt. „Use current state" übernimmt den
  aktuellen Z906-Zustand als Profil.
- **Personalization:** *Default overview* (einfache Fernbedienung oder
  Dashboard) als Standard-Ansicht beim Start; oben lässt sich jederzeit
  umschalten, ohne den Default zu verändern.

Alle Einstellungen liegen in `%LOCALAPPDATA%\Z906 Control\settings.json`
(atomar geschrieben).

### Direkte USB-Verbindung (ohne Raspberry Pi)

Der DE-15-Console-Port im Subwoofer des Z906 führt 3,3-V-TTL-Seriell. Mit
einem USB-zu-TTL-Serial-Adapter (z. B. FTDI) direkt am PC verbinden und in
**Settings → Connection → Local USB** den Adapter als *Serial port* einstellen
(Standard `COM9`) und *Serial port* aktivieren. Solange der Schalter aus ist,
wird der Port gar nicht geöffnet.

```text
Z906 DE-15 Pin 15 (GND)  ── GND   USB-Serial-Adapter (3,3 V TTL) ── PC (COM9)
Z906 DE-15 TX/RX         ── RX/TX
```

Die serielle Kommunikation ist Poll-basiert, Implementierung und Protokoll
entsprechen `z906/` bzw. `server/main.py` (57600 8O1, `0x34`-Statuspoll, LRC,
7-Byte-Wake, Software-Mute/Fade-In). Bei verweigertem Portzugriff nach
Schlaf/Hibernieren das USB-Kabel neu anschließen oder das Gerät neu starten.

### Tray-Verhalten

Die App läuft im Windows-Benachrichtigungsbereich (Tray):

- Minimieren oder Schließen blendet das Fenster ins Tray (App bleibt aktiv).
- Klick aufs Tray-Icon öffnet das Fenster wieder.
- Tray-Menü: **Öffnen** und **Beenden**.
- Start minimiert im Tray mit dem Argument `--tray` (z. B. für Autostart);
  nur das initiale Fenster wird versteckt, späteres Öffnen bleibt sichtbar.

### Installation / Update (Dev)

`scripts/install.ps1` baut die App im Release-Modus, installiert sie pro Benutzer
nach `%LOCALAPPDATA%\Programs\Z906 Control` und registriert Startmenü- sowie
Deinstallations-Eintrag. Ein erneuter Aufruf ersetzt die alte Version.

```powershell
# installieren / aktualisieren
powershell -ExecutionPolicy Bypass -File scripts\install.ps1

# zusätzlich Autostart (startet minimiert im Tray)
powershell -ExecutionPolicy Bypass -File scripts\install.ps1 -Autostart

# komplett entfernen
powershell -ExecutionPolicy Bypass -File scripts\uninstall.ps1
```

Optionen: `-InstallDir <Pfad>` (Standard s. o.), `-SelfContained` (bringt die
.NET-Runtime mit, größer, keine Runtime-Installation nötig), `-Autostart`.

## Web-UI (Avalonia.Browser)

Die Browser-Version nutzt dieselbe Oberfläche und dieselben Klassen wie die
Desktop-App aus `src/Z906.Shared` (ohne Settings-Tab) und verbindet sich beim
Start automatisch mit `http://192.168.0.75:8086`.

Benötigt das Workload `wasm-tools-net10`:

```powershell
dotnet workload install wasm-tools-net10
dotnet build desktop/Z906.Web/Z906.Web.csproj -c Debug
dotnet run  --project desktop/Z906.Web/Z906.Web.csproj
```

Danach <http://localhost:5235/> öffnen. Das Backend muss erreichbar sein
(CORS ist standardmäßig `*`).

### Web-UI auf dem Pi aktualisieren

Produktiv liegt die UI unter `/home/kevinknickfisch/z906-control/ui` und wird vom Backend
unter <http://192.168.0.75:8086/ui/> ausgeliefert – kein nginx nötig. Das
Skript baut lokal das Release, lädt ein Archiv hoch und tauscht das
Zielverzeichnis atomar aus. SSH/SCP laufen standardmäßig über WSL und nutzen
dessen Key (`BatchMode`, also keine Passwortabfrage); `sudo -n` startet den
Service neu und muss auf dem Pi ohne Passwort erlaubt sein.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\deploy-web.ps1
```

Beim ersten Deployment (oder nach Backend-Änderungen) `-IncludeBackend`
verwenden. Dann werden zusätzlich `server/`, `z906/` und `requirements.txt`
hochgeladen und `z906-backend` neu gestartet – so ist der neue `/ui`-Mount
sofort aktiv:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\deploy-web.ps1 -IncludeBackend
```

Optionen: `-PiHost` (Standard `kevinknickfisch@192.168.0.75`), `-RemoteUiDir`
(Standard `/home/kevinknickfisch/z906-control/ui`), `-RemoteBackendDir`
(Standard `/home/kevinknickfisch/z906-control`), `-Configuration` (Standard `Release`),
`-RestartBackend` (nur Service-Neustart ohne Backend-Upload) und
`-UseWindowsSsh` (Windows-OpenSSH statt WSL verwenden, wenn der Key dort
liegt). Ohne Key muss `BatchMode` im Skript entfernt werden.

## Betrieb auf dem Raspberry Pi

Getestet auf `raspberrypi` (`192.168.0.75`, Debian 12, Python 3.11, aarch64).

```bash
cd ~/z906-control
python3 -m venv .venv
.venv/bin/pip install -r requirements.txt

.venv/bin/python scripts/test_connection.py   # Hardware prüfen
.venv/bin/python -m server.main                # manuell starten (0.0.0.0:8086)
```

Voraussetzungen auf dem Pi:
- `sudo raspi-config` → Serial Port: Login-Shell **aus**, Hardware **an**
- Benutzer in der Gruppe `dialout`: `sudo usermod -aG dialout $USER`

### Dauerbetrieb per systemd

`packaging/z906-backend.service` startet das Backend beim Booten und startet es
bei Fehlern neu. Benutzer/Pfad in der Unit ggf. anpassen (Standard:
`kevinknickfisch`, `/home/kevinknickfisch/z906-control`). Installieren:

```bash
sudo cp packaging/z906-backend.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now z906-backend
systemctl status z906-backend          # Status ansehen
journalctl -u z906-backend -f          # Logs live
```

Beim Stoppen der Unit läuft der FastAPI-Lifespan-Shutdown und ruft
`EEPROM_SAVE` auf, damit Lautstärke/Effekte einen Neustart überleben.

Danach im Heimnetz erreichbar unter `http://192.168.0.75:8086`
(API-Doku: `http://192.168.0.75:8086/docs`). Die Web-UI liegt unter
`http://192.168.0.75:8086/ui/` und wird mit `scripts/deploy-web.ps1`
aktualisiert (siehe oben). `/` leitet dorthin weiter, sobald das UI-Verzeichnis
vorhanden ist.

> Hinweis: Das Backend lauscht auf `0.0.0.0` und ist damit ohne
> Authentifizierung im LAN erreichbar. Absicherung (Phase 4 im Projektplan)
> steht noch aus.

## Konfiguration (Umgebungsvariablen)

| Variable           | Default         | Bedeutung                                   |
|--------------------|-----------------|---------------------------------------------|
| `Z906_MOCK`        | `0`             | `1` = Simulator statt Hardware              |
| `Z906_DEVICE`      | `/dev/serial0`  | Serielles Gerät                             |
| `Z906_TIMEOUT`     | `1.0`           | Serieller Lese-Timeout (s)                  |
| `Z906_POLL`        | `1.0`           | Status-Poll-Intervall (s)                   |
| `Z906_HOST`        | `0.0.0.0`       | Bind-Adresse                                |
| `Z906_PORT`        | `8086`          | Port                                        |
| `Z906_CORS_ORIGINS`| `*`             | Erlaubte Origins (Komma-getrennt)           |
| `Z906_UI_DIR`      | `/home/kevinknickfisch/z906-control/ui` | Statische Web-UI für `/ui`         |

## HTTP-API

| Methode | Pfad           | Body                                             |
|---------|----------------|--------------------------------------------------|
| GET     | `/api/status`  | —                                                |
| POST    | `/api/refresh` | —                                                |
| GET     | `/api/temp`    | —                                                |
| POST    | `/api/power`   | `{"on": true}`                                   |
| POST    | `/api/mute`    | `{"on": true}`                                   |
| POST    | `/api/input`   | `{"input": "optical-1"}`                         |
| POST    | `/api/effect`  | `{"effect": "4.1"}`                              |
| POST    | `/api/volume`  | `{"channel": "main", "level": 25}` oder `{"channel": "main", "delta": 1}` |

WebSocket: `ws://<host>:8086/ws/status` – sendet beim Verbinden den aktuellen
Status und danach bei jeder Änderung `{"type": "status", "data": {...}}`.

Inputs: `trs-5.1`, `rca-2.0`, `optical-1`, `optical-2`, `coaxial`, `aux` (oder `1`–`6`).
Effekte: `3d`, `2.1`, `4.1`, `none`. Kanäle: `main`, `rear`, `center`, `sub`.

## Wichtige Protokoll-Eigenheiten

- Lautstärke geht **0–43**, höhere Werte ignoriert der Verstärker.
- Power an: volle Wake-Sequenz `11 11 <effect> 39 38 30 39` (nicht nur `0x11`).
  Ein einzelnes `0x11` weckt zwar die Logik, lässt aber das DSP-Audio-Routing
  stumm, obwohl der Status „an" meldet. Nach dem Aufwachen wird der Effect des
  aktuellen Eingangs erneut gesetzt. Power aus: `0x10` (Standby-Flag). Die
  `30 37 36`-Sequenz wirkt auf dieser Firmware nicht.
- Sanfter Start: Vor dem Aufwecken wird die Main-Lautstärke auf 0 gesetzt,
  nach dem Wake kurz gewartet und die Lautstärke anschließend in Schritten
  wieder auf den alten Wert gefahren. Das reduziert laute Einschalt-Transienten
  (das kurze Hardware-Klacken von Relais/Endstufe bleibt aber prinzipbedingt).
- Beim Backend-Start wird der Effect des aktuellen Eingangs einmalig erneut
  gesetzt (`ensure_audio`), damit ein zuvor „stumm aufgewachter" Z906 sofort
  wieder Ton hat.
- Mute (`0x38`/`0x39`) wird von dieser Firmware ignoriert. Das Backend
  implementiert Mute daher per Master-Lautstärke = 0 und stellt den vorherigen
  Pegel beim Unmute wieder her.
- Statusframes sind **variabel lang** (Byte 2 = Payload-Länge); Parser und
  Reader behandeln das dynamisch.
- `EEPROM_SAVE` (`0x36`) nur sparsam nutzen (endliche Schreibzyklen) – hier
  beim sauberen Shutdown.

## Nächste Schritte

1. Zugriff absichern (Auth/HTTPS) und Deploy auf SSH-Key umstellen.
