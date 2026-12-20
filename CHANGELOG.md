# Changelog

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
