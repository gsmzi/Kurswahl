# Betrieb: Einrichtung auf vrwapp01, Versionen und Aktualisierung

Stand 11.12.2026. Beschreibt das mit `scripts/Publish-Release.ps1` erzeugte, signierte Programmpaket und die Einrichtung auf dem Verwaltungsserver. Das Testpaket (`Publish-Testpaket.ps1`) bleibt davon getrennt. Keine Produktivfreigabe durch dieses Dokument.

## Versionsnummer

Seit 12.12.2026 zählt jedes Programmpaket die Nummer um eins weiter (Nutzerwunsch, gleich für Anmeldung, Prüfungsplanung und Kurswahl). Vorher zählte die dritte Stelle die Commits.

- `version.txt` im Repository nennt die Nummer des **nächsten** Pakets (zuerst `1.0.24`, weil Testpakete bis 1.0.23 ausgegeben waren). `build/Version.targets` übernimmt sie in beide Programme.
- `Publish-Release.ps1` prüft vorher, dass es die Nummer weder als Markierung noch im Tauschordner gibt und GitHub keinen neueren Stand hat. Nach dem Bau markiert es den gebauten Commit mit `v1.0.24`, setzt `version.txt` auf `1.0.25`, committet und pusht. Scheitert nur der Push, bleibt beides lokal und geht mit dem nächsten Push mit.
- Haupt- und Nebenversion nur bewusst von Hand ändern, z. B. `version.txt` auf `1.1.0` bei größeren Neuerungen oder `2.0.0` bei einem neuen Datenformat.
- Mit `-OhneTests` gebaute Versuchspakete zählen nicht weiter und gehören nicht auf den Server.
- Die vollständige Kennung enthält zusätzlich den Commit, z. B. `1.0.24+8b762c1c`. `.geaendert` am Ende bedeutet: gebaut mit nicht committeten Änderungen (nur für Entwicklung). Ein Entwicklungsstand zwischen zwei Paketen zeigt schon die Nummer des nächsten Pakets.
- Welche Pakete es gab: `git tag --list "v*"`.
- Anzeige: Titelleiste beider Programme (`GSM-Kurswahl 1.0.4 | …`), im Lehrerprogramm zusätzlich unter **Einstellungen** samt Programmordner; im Paket in `version.json`.

## Aufbau auf dem Server

Nutzerentscheidung 11.12.2026: Das Lehrerprogramm liegt auf `vrwapp01` und startet über eine Verknüpfung auf dem Rechner der Lehrkraft. Es ist kein Serverdienst.

| Ordner unter `D:\GSM-Programme\GSM-Kurswahl` | Inhalt | Berechtigte dürfen |
|---|---|---|
| `TeacherApp`, `StudentApp`, `docs` | Programm, wird beim Update ersetzt | lesen und starten |
| `daten` | gemeinsamer Datenbestand, bleibt immer stehen | schreiben |
| `Updates`, `Sicherung`, `_Update` | Protokoll, die letzten drei Programmstände, Update-Skript | lesen |
| `Kurswahl.lnk` | fertige Verknüpfung | lesen |

- Freigegeben ist nur dieser Ordner als `\\vrwapp01\GSM-Kurswahl`, und nur für die angegebenen Konten. Der übergeordnete Ordner bleibt gesperrt, dort liegt der geheime Schlüssel des Zertifikats.
- Die Freigabe ist auf Wunsch nicht verschlüsselt (Nutzerentscheidung 11.12.2026). Offline-Kopien sind ausgeschaltet.
- Die Verknüpfung startet mit `--bestand "\\vrwapp01\GSM-Kurswahl\daten"`. Das Programm merkt sich diesen Ordner, niemand muss ihn auswählen. Ein anderer, früher auf dem Rechner benutzter Bestand bleibt dort unverändert liegen.
- Es arbeitet immer nur eine Person gleichzeitig. Wer als Zweiter startet, bekommt einen Hinweis (Startsperre).

## Paket bauen (GSM03)

Nötig sind das .NET-SDK nach `global.json` und der Signaturschlüssel (`.gsm-signatur` im Benutzerprofil, derselbe wie bei Prüfungsplanung und Anmeldung). In PowerShell:

```powershell
cd C:\Git\Kurswahl
git pull --ff-only
powershell -ExecutionPolicy Bypass -File scripts\Publish-Release.ps1 -Ziel T:\Softwareupdates\GSM-Kurswahl -Einrichtung
```

Das Skript baut nur einen committeten Stand, führt vorher `Test.ps1 -LockedMode` aus und signiert das Paket. Beide Programme sind selbstenthaltend. `-Einrichtung` ist nur für die Ersteinrichtung nötig. Die JSON-Schemaprüfung braucht PowerShell 7. Fehlt es, wird sie mit Warnung ausgelassen und läuft nur auf GitHub.

## Ersteinrichtung (vrwapp01)

1. `D:\Freigaben\Tausch\Softwareupdates\GSM-Kurswahl\Einrichtung` direkt nach dem Bauen auf den Desktop kopieren. Nicht aus dem Tauschordner starten, dort können andere schreiben.
2. Im kopierten Ordner in PowerShell, die Anführungszeichen sind nötig:

   ```powershell
   .\Einrichten.cmd -Berechtigte "SCHULE\muster,SCHULE\beispiel"
   ```

3. Die Berechtigten kopieren sich `Kurswahl` aus `\\vrwapp01\GSM-Kurswahl` auf den Desktop. Nach dem nächsten Lauf von `Aktualisieren.cmd` liegt sie auch in `\\vrwapp01\GSM-Start` neben den Verknüpfungen der anderen GSM-Programme. Starten können sie trotzdem nur die Berechtigten.

Ein erneuter Lauf ist ungefährlich. Ohne `-Berechtigte` gilt die bisherige Liste weiter, mit `-Berechtigte` ersetzt die neue sie vollständig. So lassen sich Personen hinzufügen und entfernen. Vorher alle Lehrerprogramme schließen.

## Aktualisierung

1. Auf GSM03 das Paket bauen, ohne `-Einrichtung`.
2. Das Lehrerprogramm an allen Rechnern schließen. Läuft es noch, bricht das Update ohne Änderung ab.
3. Auf `vrwapp01` `D:\GSM-Programme\GSM-Kurswahl\Aktualisieren.cmd` doppelklicken.

Das gemeinsame Update-Skript prüft Signatur und Prüfsummen, sichert den bisherigen Programmstand, ersetzt ihn und behält `TeacherApp\schulvorgaben.json`. Bei einem Fehler stellt es den vorherigen Stand wieder her. Protokoll: `Updates\update-protokoll.txt`. Einzelheiten und Entscheidungen: [docs/aktualisierung.md](https://github.com/gsmzi/Anmeldung-Klasse5/blob/main/docs/aktualisierung.md) im Repo Anmeldung-Klasse5.

Rückkehr zu einer älteren Version, deren Paket noch im Tauschordner liegt: `Aktualisieren.cmd -Version 1.0.3 -ErlaubeAeltereVersion`. Eine ältere Version öffnet keinen Bestand, den eine neuere Version in einem neueren Datenformat gespeichert hat (Kompatibilitätsvertrag: neuere Formate werden abgewiesen). Das betrifft Versionen bis 1.0.32, sobald ein Hinweis als geklärt markiert wurde (Datenbankformat 2, siehe [DATEIFORMAT.md](DATEIFORMAT.md)).

## Was bei einer Aktualisierung mit den Daten geschieht

- **Verwaltungsbestand** (Verwaltungsnetz: `daten` auf `vrwapp01` oder der gewählte Ordner; pädagogisches Netz: `Arbeitsstand` im Paketordner auf U:) liegt außerhalb von `TeacherApp` und bleibt unverändert. Neue Programmversionen lesen alle Datenformate ab 1.0 (siehe [DATEIFORMAT.md](DATEIFORMAT.md)).
- **Schülerordner:** Bereits verteilte Schülerprogramme werden bei der nächsten Verteilung ersetzt, sofern sie unverändert sind; Wahlen bleiben erhalten.
- **Pädagogisches Netz:** Das Paket für das pädagogische Netz enthält immer das gerade laufende Lehrerprogramm. Nach einer Aktualisierung im Verwaltungsnetz einfach ein neues Paket erzeugen.

## Empfohlener Ablauf für Programmverbesserungen

1. Änderung umsetzen, `./scripts/Test.ps1 -LockedMode` ausführen (Build, alle Tests, Schemaprüfung, Update-Test), committen und pushen.
2. Paket bauen und auf dem Server einspielen, siehe oben.

Während einer laufenden Wahlphase nur Fehlerkorrekturen einspielen. Regeländerungen können Schülerwahlen anders bewerten und sollten nach dem Einsammeln folgen.
