# Changelog

## 1.3.0

- Neue Option „Sleep / wake power“ in den Desktop-Einstellungen (Automation): schaltet das Z906 beim Schlafen des PCs in den Standby und beim Aufwachen wieder ein – sowohl über Pi (HTTP) als auch über Local USB.
- Beim Suspend wird die serielle Verbindung sauber geschlossen und beim Resume neu geöffnet, damit der COM-Port nach längerem Schlaf/Hibernieren nicht hängen bleibt.
- Fehlermeldungen bei verweigertem COM-Port-Zugriff weisen jetzt auf das erneute Anschließen des USB-Kabels bzw. einen Geräteneustart hin.
- Speicherung der Standard-Übersicht bereinigt: Der obere Umschalter ändert nur die aktuelle Ansicht, überschreibt nicht mehr die gespeicherte Standard-Übersicht; Einstellungen werden atomar geschrieben.
- Desktop-Einstellungen übersichtlicher: Karten sind einzeln aufklappbar mit eigenem Icon und sanfter Aufklapp-Animation (Automation standardmäßig offen), „Default overview“ steckt jetzt unter „Personalization“, Diagnostics ist standardmäßig eingeklappt und die Version-Karte steht ganz unten.

## 1.2.1

- Zweite Verbindungsmöglichkeit: Desktop-App kann das Z906 direkt über USB-Serial (COM-Port, 3,3-V-TTL, 57600 8O1) steuern – ohne Raspberry Pi.
- Neue Connection-Einstellungen: Modus „Pi (HTTP)“ oder „Local USB“, COM-Port und Serial-Enable (Standard aus, Port wird erst beim Aktivieren geöffnet).
- HTTP-Server-URL in die Connection-Einstellungen verschoben (nur bei Pi/HTTP sichtbar); Status-Seite zeigt Verbindung nur noch read-only.
- No-Connection-Screen passt sich dem Modus an (eigener Hinweis/Ziel für USB-Serial, „Change URL“ nur bei Pi/HTTP).
- About-Text um die direkte USB-Serial-Verbindung ergänzt.

## 1.2.0

- Neue einfache Fernbedienung als Standard-Übersicht mit Power-Button, zwei großen Lautstärke-/Input-Pills und den Sound-Modi Direct, 2.1, 4.1 und 3D.
- Beim Drücken der Lautstärke-/Input-Pills zieht die jeweilige Pill animiert in Klickrichtung und schnappt zurück; der aktive Sound-Modus ist in Apple-Blau hervorgehoben.
- Oben lässt sich per Pill zwischen „Remote“ und „Dashboard“ wechseln; die Standard-Übersicht ist in den Desktop-Settings einstellbar und wird gespeichert.
- Der Titel oben links sitzt auf einer Pill; die großen Remote-Pills nutzen den leicht transparenten Card-Hintergrund und werden beim Hovern solide.
- Die Titel-Pill passt ihre Schriftgröße auf schmalen Bildschirmen dynamisch an und öffnet per Klick die About-Ansicht – jetzt auch im Web.
- About ist in eine gemeinsame Ansicht für Desktop und Web ausgelagert (inkl. Versions- und Credits-Angaben).
- Die Website nutzt jetzt das Desktop-App-Icon (`Z906.ico`) als Favicon und Apple-Touch-Icon.
- Web-Start optimiert: `InvariantGlobalization` entfernt unnötige ICU-Daten, der Publish-Ordner wird vor dem Deploy bereinigt; die Inter-Schrift bleibt erhalten.

## 1.1.0

- Desktop-Fenster nutzt `AcrylicBlur`; wenn Transparenz nicht verfügbar ist, bleibt der dunkle Fallback `#0B0B0D`.
- Hintergründe sind plattformspezifisch: Desktop transparent/glasartig, Web weiterhin deckend dunkel.
- Nur die Pill-Buttons nutzen Apple-Blau `#007AFF` und durchgehend weiße Schrift; Karten, Zurück- und Zahnrad-Button behalten ihre dunklen Flächen.
- Ein zweiter Klick auf das Zahnrad schließt die Settings-Section.
- Das Zahnrad dreht sich beim Öffnen der Settings und beim Verlassen zurück.
- Der Power-Button ist rot (`#FF3B30`), solange „Standby“ möglich ist, und grün (`#30D158`), wenn „Turn On“ möglich ist.
- Der Offline-Screen zeigt die aktuelle URL, bietet „Change URL“ zum direkten Ändern und Verbinden und ein kleines Loop-GIF.
- Die geänderte Server-URL wird beim Verbinden persistent gespeichert und beim Start wieder geladen (Web auf dem Pi, Desktop lokal).
- Dropdowns öffnen animiert direkt über der ausgewählten Pill und schließen bei Auswahl oder Klick außerhalb.

## 1.0.1

- Design-Runde mit Kapseloptik, Schatten, Bahnschrift und animierten Zahlenwechseln.
- Primärfarbe auf Apple-Blau `#007AFF` vereinheitlicht.
- Sound-Modus `none` wird als „Direct“ angezeigt.
- Serverversion über `/api/version` im Verbindungsbereich sichtbar.
- Release-Artefakte mit SHA256 für Desktop und Web.
- Web-Rahmen korrigiert: dunkler Root-Hintergrund statt grauem Canvas-Rand.
