# JSON-Verträge: Wahl v2, Katalog v3, Profil v2

Maschinenlesbare Schemata: `schemas/course-choice.v2.schema.json` und `schemas/offer-catalog.v3.schema.json` (JSON Schema 2020-12). UTF-8, camelCase-Eigenschaften, Enumwerte in snake_case. Alle modellierten Felder sind erforderlich; unbekannte Felder, ganzzahlige Enums, fehlende Felder, null statt Pflichtwerten und unbekannte Schemaversionen werden abgewiesen. Maximal 2 MiB pro Wahl und JSON-Tiefe 32. Zusätzliche strukturelle Grenzen prüft `ModelGuard` (eindeutige Kennungen, Zeitfolge, Halbjahre, Wochenstundenbereich). Schulische Angebotsgrenzen sind Regeln mit ID in `GsmKurswahl.Rules` (siehe [Regelkatalog](RECHTSQUELLEN.md)). Das JSON-Schema ersetzt keine Fachprüfung.

`CourseChoice`: stabile `documentId` und `studentId`, Jahrgang, Angebots-/Regelversion, monoton steigende Speicherrevision, Erzeugungs-/Änderungszeit in UTC, Abgabephase/-status und vollständige Belegungen. Die Demo-ID ist weder Identitätsnachweis noch Schulberechtigung. Voraussetzungen, Diagnosen, Kontokennungen und behauptete Validität gehören nicht in diese Datei. `submitted`/`final` sind im Austauschmodell für spätere Meilensteine vorgesehen, werden aber vom M1-Editor nicht angenommen oder erzeugt.

Belegung: Angebots-ID plus Fach-ID, Kursart, Variante und Halbjahre. Die redundanten Angaben dienen dem nachvollziehbaren Austausch; sie werden gegen den Katalog geprüft. Jede Angebots-ID ist pro Wahl eindeutig. Unterrichtsgruppen und Lehrkräfte sind keine Wahleigenschaften.

Katalog: Version, Abiturjahrgang, explizites `isDemo`, Fächer und Angebote. Jedes Angebot hat belegbare Halbjahre mit konfigurierten Wochenstunden, Status und typisierte Voraussetzungen. Der Demo-Katalog ist keine Behauptung einer schulischen Freigabe. Italienisch-Stunden sind Demo-Angaben. Für Abitur 2029 ist Italienisch als Basisfach bestätigt. `I-BF` hat den Status `offered`. Zusätzliche LF/BF im Demo-Katalog sind synthetische Konfiguration; vollständig bestätigter GSM-Katalog folgt in M2.

Dateischicht: Vor dem Speichern exklusive `.lock`-Datei öffnen und SHA-256-Inhaltstoken des zuletzt gelesenen Stands vergleichen. Ohne Token nur neue Datei anlegen. Bestehende Identität und Revisionsfolge dürfen sich nicht unbemerkt ändern. In demselben Verzeichnis temporär schreiben, flushen, anschließend kontrolliert ersetzen; vorheriger Stand bleibt als `.bak`. Ein Abbruch vor dem Austausch erhält die aktive Datei. SHA-256 dient nur der Konflikterkennung, nicht als Signatur. Fremdprogramme können kooperative Sperren umgehen; SMB-/Ausfallgarantien sind im Pilot zu prüfen.

Speicherort: Das konfigurierte Home-Verzeichnis muss existieren und wird nie angelegt; angelegt wird höchstens der Unterordner darunter. Fehlt das Home-Verzeichnis (oder ohne konfiguriertes Home das Laufwerk/die Freigabe), melden Laden und Speichern „Speicherort nicht erreichbar“, statt einen leeren Entwurf vorzutäuschen. Verschwindet eine bereits geladene oder gespeicherte Datei, bleibt der geöffnete Entwurf erhalten; das nächste Speichern legt die Datei nur neu an und kann keine inzwischen anderweitig entstandene Datei ersetzen.

Autosave überschreibt den aktuellen Entwurf mit neuer Speicherrevision und genau einer Vorgängersicherung. Dies ist keine Lehrer-Audithistorie. Nach unverändertem Speichern entsteht keine neue Revision. Bewusste Abgaben und append-only Lehrerrevisionen werden erst später implementiert. `ChoiceRevision` modelliert dafür Vorgänger, Akteur, Quelle, Grund, Vollsnapshot und strukturierten Unterschied.

Konfiguration: `appsettings.json` neben der Schüler-EXE, alternativ absolute Datei über `GSM_KURSWAHL_SETTINGS`. `homeDirectory` ist `{HOME}` (aktuelles Betriebssystem-Home) oder absolut; `choiceDirectory` ist relativer Unterordner; `choiceFileName` einfacher JSON-Dateiname, nicht `profil.json`. `catalogPath` ist relativ zur Konfigurationsdatei oder absolut. Pfade werden nicht gegen das aktuelle Shell-Arbeitsverzeichnis aufgelöst. Produktive Pfad-/Identitätsfreigabe und Rechte folgen im Schulnetzpilot.

## Wahl-Schema v2 (25.10.2026)

Aktuelles Schema: `schemas/course-choice.v2.schema.json`; Katalog und Einstellungen bleiben v1. Das neue erforderliche Feld `plannedOralSubjects` enthält null bis zwei verschiedene Fachkennungen als JSON-Array (leer: noch keine Planung), keine verbindliche Prüfungsanmeldung. Schema v1 bleibt zur Dokumentation erhalten, wird vom neuen Editor aber wie unbekannte Versionen abgewiesen. Keine automatische Migration; der Ladefehler sperrt Speichern und erhält die vorhandene Datei. Für neue Demoentwürfe einen neuen Dateinamen konfigurieren; alte Dateien aufbewahren.

## M2 (26.10.2026): neue Profilgrenze, unveränderte Wahlschemas

Wahlschema v2 und Katalogschema v1 bleiben strukturell unverändert. Geänderter Regelstand `m2-1`, Kataloginhalt `demo-2029-v2`: bisherige Wahlentwürfe werden bei Versionsabweichung weiterhin geschützt abgewiesen. Es gibt keine automatische Migration, kein Zurücksetzen vorhandener Dateien und keine Änderung fremder Home-Dateien. Das aktualisierte Sample in einem separaten Testordner verwenden.

Neu: `student-profile.v1.schema.json`. Profilv1 ist implementiert; die englischen JSON-Feldnamen entsprechen dem bestehenden C#-Modell, nicht dem unverbindlichen deutschen Beispiel im Pflichtenheft. Auf Nutzerentscheidung (27.10.2026) entfallen Zertifikats-/Signaturdateien (`profil.sig`, `profile-trust.json`), Schlüsselkennungen (`keyId`) und Windows-SID-Pflicht (`accountId`); `windowsUsername`, `accountId` und `keyId` dürfen in `profil.json` leer sein (`""`). Weitere Details: [PROFILE.md](PROFILE.md). Keine Vorbildung im Wahl-JSON; unbekannte Mitglieder werden weiterhin abgewiesen.

Der HTML-Kontrollbogen ist ein abgeleiteter Export ohne Rückimport. Er enthält keine Signatur und keine Berechtigungswirkung. Zeitstempel verwenden im Bogen ISO-8601 mit Offset.

### Nachfolgende Nutzerkorrektur: PDF-only / Sprachen

Der oben beschriebene HTML-Export ist ersetzt: ausschließlich direkte PDF-Datei, kein HTML und keine Druckfunktion. Kataloginhalt `demo-2029-v3` enthält Französisch und Latein LF/BF; Regelversion `m2-2`. JSON-Struktur bleibt unverändert. PDF ist ein abgeleiteter Export ohne Rückimport oder Berechtigungswirkung.

## Lehrer-Arbeitsstand und Speicherort v1 (27.10.2026)

Neu und unabhängig von den unveränderten Wahl-/Profil-/Katalog- und SQLite-Schemata: `schemas/teacher-workspace.v1.schema.json` und `schemas/teacher-location.v1.schema.json`. Beide verlangen `schemaVersion: 1`; unbekannte Versionen werden abgelehnt, nicht migriert.

`workspace.json` enthält `activeYear` sowie `years`: vollständiges `catalog`, absoluten `databasePath`, `step` (offer/import/mapping/review/complete), `actor`, `certificateThumbprint` und `keyId`. Kein privater Schlüssel. Eindeutige Jahrgänge, gültige aktive Referenz, absolute Pfade, Demo-Katalog und definierte Einrichtungsschritte werden zusätzlich beim Laden geprüft. Maximal 4 MiB beim Lesen. Die Auswahl des aktiven Jahrgangs erfolgt ausdrücklich, nicht kalenderabhängig.

`location.json` im lokalen Standard-Datenordner enthält das ausdrücklich ausgewählte absolute Verwaltungsverzeichnis (`directory`). Ohne diese Datei gilt der Standardordner. Ist ein gemerkter Ordner nicht erreichbar, kein automatischer Rückfall auf einen leeren Standardbestand.

Beide Dateien werden über temporäre Dateien im jeweiligen Zielverzeichnis, Flush und kontrollierten Austausch geschrieben. Exklusive kooperative Sperre und Inhaltsvergleich verhindern stilles Überschreiben konkurrierender Änderungen. Fehlende registrierte Datenbanken werden beim Öffnen abgewiesen. Der komplette Arbeitsstand gehört zusammen mit allen referenzierten Datenbanken ins geschützte Backup; bei eingebundenen alten Beständen liegen diese ggf. außerhalb des Verwaltungsverzeichnisses. Für Backup Anwendung vorher schließen.

### Vereinfachter Import/Assistent

Keine Änderung der JSON-Strukturen oder Schema-Versionen. Neue Jahrgänge starten weiterhin bei `offer`, danach `import` und `mapping` (gemeinsame Verteilung). Bereits gespeichertes `review` öffnet ebenfalls die Verteilung; bestehende Daten werden nicht migriert. Der Tabellenadapter akzeptiert zusätzlich `firstName`, `lastName` und `folder`. Vor Bestätigung kann das bestehende Home-Feld einen relativen Pfad `Klasse/Nachname.Vorname` enthalten; nach Verteilerbestätigung wird der absolute geprüfte Pfad als neue Stammdatenrevision gespeichert.

## M5 (28.10.2026)

Allgemeiner Tabellenvertrag `choice-table-v1`: sechs frei zuordenbare Spalten studentId/year/subject/type/variant/semester, eine Zeile je Halbjahreskurs. Kein ASV-Formatschema; Details in M5_ABSCHLUSS.md. Kein neues Schülerwahl-, Profil- oder Katalogschema.

Verwaltungsdatenbank: optionale, ausdrücklich ausgelöste Erweiterung 2 → 3 mit append-only `transfer_receipts`. Vermerksschema 1: ID, StudentId, ChoiceRevisionId, StudentVersion, CatalogVersion, RuleVersion, At, Actor, Entered, Note. Alte Vermerke werden nicht geändert oder gelöscht. Wahl-/Stammdatenänderungen entwerten ihre aktuelle Zuordnung. Schema 1/2 bleibt ohne Aktivierung unverändert; unbekannte Datenbank-/Vermerksschemata werden abgewiesen. Transportmanifest bleibt v1; vollständige SQLite-Backups unterstützen DB-Schema 1, 2 und 3.

## Kompatibilitätsvertrag vor Produktivbetrieb (02.11.2026)

Ersetzt die früheren Aussagen „ältere Schemaversion wird abgewiesen, keine Migration“. Ziel: Spätere Programmversionen öffnen alle bestehenden Projekte und Schülerdateien.

**Neubeginn der Lehrerseite mit Format 1.0 (Nutzerentscheidung 20.11.2026, vor Produktivbetrieb):** Für Verwaltungsdatenbank, Stammdatensätze, `workspace.json` und `.gsm-transfer` gilt der Vertrag ab dem Format 1.0 (siehe Abschnitt unten). Entwicklungsstände davor werden mit Hinweis abgewiesen und nicht verändert. Die Schülerformate (Wahl, Fachangebot, Profil, Einstellungen) sind davon unberührt und bleiben einschließlich ihrer Altversionen lesbar.

**Regeln**
- Jede veröffentlichte Schemaversion bleibt lesbar. Ältere Versionen werden beim Einlesen **im Speicher** in die aktuelle Version umgewandelt (`VersionedDocuments` in `GsmKurswahl.Domain`). Die Datei bzw. der Datenbankeintrag bleibt dabei unverändert.
- Geschrieben wird ausschließlich die aktuelle Version. Eine Schülerdatei wird erst beim nächsten Speichern im aktuellen Format geschrieben; die vorherige Datei bleibt als `.bak`. Das Schülerprogramm meldet die Umwandlung sichtbar. Append-only-Zeilen der Lehrerdatenbank werden nie umgeschrieben.
- Versionen, die neuer sind als das Programm, werden abgewiesen; die Datei bleibt unverändert.
- Jede Strukturänderung braucht: neue Schemaversion, ausdrückliche Umwandlung der Vorgängerversion, neue Schemadatei und eingefrorene Testdateien. Umbenennen oder Entfernen von Feldern oder Enum-Werten ist nur so zulässig.
- Eingefrorene Testdateien: `tests/GsmKurswahl.Storage.Tests/Compatibility/current` (exakte Schreibform aller gespeicherten Typen) und `.../legacy` (historische Dateien und Lehrerdatenbank Schema 3, niemals ändern). `CompatibilityTests` schlägt fehl, sobald sich eine gespeicherte Struktur ändert. `scripts/Test-Schemas.ps1` prüft die Schemadateien gegen genau diese Dateien.
- Feste Fachkennungen der AGVO-Fächer (D, M, E, F, L, BIO, CH, PH, G, GK, GEO, W, SP, BK, MU, ETH, ER, KR, INF, I, PSY, SIA …) sind Teil des Vertrags und werden nie umbenannt (Nutzerfestlegung 02.11.2026).

**Aktuelle Versionen**

| Datei / Inhalt | aktuell | lesbar | Änderung |
| --- | --- | --- | --- |
| Schülerwahl `aktuell.json` | 2 | 1, 2 | v1 ohne `plannedOralSubjects` → leere Liste |
| Fachangebot `fachangebot.json` / eingebettete Kataloge | 3 | 1, 2, 3 | v3: beschreibende Angebotsmerkmale `cooperationSchool`, `isTopUpCourse`; v2-Fachmerkmale und `submissionDeadline` bleiben erhalten |
| Profil `profil.json` | 2 | 1, 2 | v2: `displayName`, `className`; entfallen: `keyId`, `accountId` (wirkungslose Reste der Signatur) |
| Stammdatensatz (Lehrer-DB) | 1 | 1 | Format 1.0: `displayName` (statt `syntheticDisplayName`), ohne `accountId` (SID) |
| `workspace.json`, Transportmanifest `.gsm-transfer` | 3 | 3 | Format 1.0; v1/v2 (Entwicklungsstand) werden abgewiesen |
| Lehrerdatenbank `verwaltung.db` | 2 (mit `application_id` „GSKW“) | 1, 2 | v2 (23.12.2026): zusätzliche Tabelle `hint_clearances`; Datenbanken ohne Kennung (Entwicklungsschema 1–4) werden abgewiesen |
| `location.json`, Planungsstand | 1 | 1 | unverändert; Übertragungsvermerke entfallen mit Format 1.0 |

Die Zwischenstände vom 02.11.2026 (optionale neue Felder bereits in v1-Dateien) werden toleriert und als v1 gelesen.

**Lehrerprüfung nach Versionswechsel:** Das Lehrerprogramm bewertet gespeicherte Wahlen stets mit dem aktuellen Angebot und Regelstand. Die bei einer Revision gespeicherte Angebots-/Regelversion dokumentiert die Herkunft; eine ältere Versionskennung allein ergibt keinen `OFFER-VERSION`-Befund und keine Nachwahl mehr.

**Datenbanktabellen (seit Format 1.0 Teil des Grundschemas)**
- `collected_files`: byte-genaue Kopie (mit SHA-256) jeder Datei, die beim abschließenden Einsammeln aus einem Wahlordner entfernt wird.
- `program_deliveries`: Liste der vom Lehrerprogramm in einen Wahlordner kopierten Programmdateien mit Prüfsumme; nur diese unveränderten Dateien werden später entfernt.
- `deletions`: Löschprotokoll ohne Name und Schüler-ID (nur interne Kennung, Bearbeiter, Grund, Anzahl).
- Die Append-only-Sperren gelten für alle Tabellen. Einzige Ausnahme ist die ausdrücklich bestätigte Löschfunktion; sie hebt die Sperre nur innerhalb ihrer Transaktion auf.

Entfernt: `profile-trust.json`, `schemas/profile-signature.v1.schema.json` und die zugehörigen Modelltypen (Signaturkonzept seit 27.10.2026 aufgegeben). Mit Format 1.0 entfällt auch das stets leere Feld `signatureBytes` der Profilzeilen.

## Schulvorgaben v1 (02.11.2026)

Neue, eigenständige Konfigurationsdatei `schulvorgaben.json` neben dem Lehrerprogramm: `schemaVersion` (1), `distributionRoot` (vollständiger Pfad oder leer), `studentProgramDirectory` (absolut, relativ zum Lehrerprogramm oder leer). Schema `schemas/school-defaults.v1.schema.json`; GSM-Datei `src/GsmKurswahl.TeacherApp/schulvorgaben.json` (in `Test-Schemas.ps1` geprüft, nur im veröffentlichten Lehrerprogramm). Nur gelesen, nie geschrieben; andere Versionen werden abgelehnt. Keine Änderung bestehender Formate.

## Katalog v3 und Kursmarkierungen (11.11.2026)

Schema `schemas/offer-catalog.v3.schema.json`: je Angebot neue Pflichtfelder `cooperationSchool` (`none`, `ewg`, `gsm`) und `isTopUpCourse` (Boolean). Bestehende Kataloge v1/v2 erhalten beim Lesen ausschließlich im Speicher `none`/`false`. Geschrieben wird nur v3. Die Angebotsversion bleibt bei reinen Markierungsänderungen gleich; Markierungen verändern keine Wahl, Regel oder Kurszählung. Katalogversionen ab v4, fehlende v3-Pflichtfelder und unbekannte Standorte werden abgewiesen.

Eingebettete Kataloge verwenden dieselbe Umwandlung; Workspace/Transport blieben bei dieser Katalogänderung v2 (seit Format 1.0 v3) und Planungsdokumente v1, da ihre eigene Struktur unverändert ist. Die entsprechenden Schemavarianten und eingefrorenen Altdateien sind ergänzt. Neue Markierungen nach einer Kursstreichung werden als vollständiger Katalog-Snapshot append-only gespeichert, ohne neue Schülerrevision. Bedienung, Ressourcen und Layout: [Schulvorlage](SCHULVORLAGE.md).

## Format 1.0 der Lehrerseite (20.11.2026)

Nutzerentscheidung vor dem Produktivbetrieb: Rückwärtskompatibilität zu Entwicklungsständen der Lehrerseite ist nicht nötig; Altlasten werden entfernt. Ab hier gilt der Kompatibilitätsvertrag oben wieder vollständig.

- **Verwaltungsdatenbank:** genau ein Grundschema mit `PRAGMA application_id = 0x47534B57` („GSKW“) und `user_version = 1`. Tabellen: `students`, `revisions`, `reselections`, `profiles`, `distributions` (jetzt mit Spalte `student`), `planning_snapshots`, `planning_decisions`, `collected_files`, `program_deliveries`, `deletions` sowie Indizes auf die Schülerspalten. Entfallen: `transfer_receipts`, alle Erweiterungspfade von Schema 1–4, `PlanningEnabled`/`EnablePlanning`. Leere Datei → Grundschema; fremde oder ältere Datenbank → Hinweis „Entwicklungsstand vor Version 1.0“, Datei bleibt unverändert.
- **Journal:** `journal_mode=DELETE`, `synchronous=FULL` (kein WAL, da WAL auf Netzlaufwerken nicht sicher ist). Damit darf der Bestand auf dem persönlichen Laufwerk U: im pädagogischen Netz liegen. Gleichzeitiger Zugriff bleibt ausgeschlossen: exklusive Begleitsperre `verwaltung.db.lock` und Startsperre des Lehrerprogramms, auch über Rechnergrenzen.
- **Stammdatensatz v1:** `displayName` statt `syntheticDisplayName`; ohne `accountId` (SID). Kontozuordnung nur noch über `windowsUsername` und den bestätigten Ordner.
- **Ausgestelltes Profil:** nur Profil und exakte Bytes, ohne `signatureBytes`.
- **`workspace.json` und Transportmanifest v3:** Struktur wie v2; v1/v2 werden abgewiesen. Schemata `teacher-workspace.v3`, `teacher-transfer.v3`; v1/v2-Schemata und Altfixtures der Lehrerseite entfernt.
- Unverändert: Schülerwahl v2 (liest v1), Fachangebot v3 (liest v1/v2), Profil v2 (liest v1), Einstellungen v2, Schulvorgaben v1, `location.json` v1.

## Lehrerdatenbank v2: geklärte Hinweise (23.12.2026)

- Neue Tabelle `hint_clearances` (`seq`, `student`, `body`) mit Index auf `student`, append-only wie alle anderen. Ein Eintrag (`HintClearance`, Schema 1) enthält `basis`, `ruleId`, den angezeigten Text `message`, `cleared` (geklärt oder wieder geöffnet), `reason`, `actor` und `at`. Je Person und `basis` gilt der letzte Eintrag.
- `basis` ist ein SHA-256-Fingerabdruck aus Regel, Regelversion, Belegung, mündlicher Planung, Wochenstunden und Vorbildung. Ändert sich davon etwas, gilt die Klärung nicht mehr.
- **Umwandlung 1 → 2:** Neue Datenbanken entstehen in v2. Eine Datenbank in v1 bleibt lesbar und unverändert, bis der erste Hinweis als geklärt markiert wird. Erst dann kommt die Tabelle in derselben Transaktion hinzu; bestehende Zeilen werden nicht angefasst.
- Programmversionen bis 1.0.32 weisen eine Datenbank in v2 mit dem Hinweis „stammt von einer neueren Programmversion“ ab, auch in Transportdateien. Das Manifest der Transportdatei bleibt v3.
- Eingefroren: `current/hint-clearance.json` (Schreibform) und `legacy/administration-v1.sqlite` (Datenbank in v1 mit zwei synthetischen Personen, vor der Erweiterung geschrieben, niemals ändern).
