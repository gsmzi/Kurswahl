# GSM-Kurswahl

Deutschsprachige Avalonia-Desktopanwendungen für die schulinterne Kurswahl. M1 ist abgenommen; aktueller Ausbau ist **M5 (Erprobung)**, erster Einsatzjahrgang **Abitur 2029**. Grundlage: [Anforderungen](docs/GSM_Kurswahl_Anforderungen_Codex.md).

## Aktueller Stand

- Schülerassistent mit Wahl, automatischem Zwischenspeichern, sicherem Laden und Konflikterkennung.
- Standardangebot für 2029: vorhandene LF-fähige Pflichtfächer aktiviert; Religion, Ethik, Informatik und Italienisch nicht als LF. Psychologie bleibt Wahlfach, SIA Seminarkurs. Jahrgang, Status und einzelne Varianten sind im versionierten Katalog konfigurierbar. Die administrative Jahrgangs-/LF-Auswahl vor der Ausgabe steht im Lehrerprogramm im Einrichtungsassistenten („1 · Fächer auswählen“) und unter „Jahrgang verwalten“.
- Schülerseitige Prüfung individueller Profile (`profil.json`): Jahrgang, Schüler-ID und persönliche Voraussetzungen (ohne Zertifikats- oder SID-Pflicht). Unbekanntes bleibt unbekannt. Verbindliche Gegenprüfung erfolgt im Lehrerprogramm gegen `verwaltung.db`. Details: [Profilvertrag und Betrieb](docs/PROFILE.md).
- Belegungsprüfung mit stabilen Regel-IDs, Pflichtfächern, LF/BF-Zählung, Sprach-/NW-Alternativen, persönlichen Voraussetzungen, GK/GEO/Wirtschaft und Sportersatz. Mögliche mündliche Kombinationen aus den belegten Kursen einschließlich vorläufiger Mindestanrechnung.
- Direkter PDF-Kontrollbogen mit Wahl, Halbjahresstunden, Profilrevision, Prüfungsoptionen und allen offenen Punkten. Offline erzeugt; ohne Browser oder Druckfunktion.
- Je Angebot beschreibende Markierungen „Koopkurs am EWG“, „Koopkurs am GSM“ und unabhängig „Aufsetzerkurs“. Unter **Einstellungen → Jahrgang verwalten → Fachangebot ansehen / für Schülerprogramm exportieren → Koopkurse und Aufsetzerkurse markieren**; auch bei der Ersteinrichtung erreichbar. Änderungen werden sofort gespeichert. Sie verändern keine Wahlen, Stunden oder Regeln. Für Schüleransicht und Schülerausdruck das Fachangebot erneut verteilen.
- Alle PDF-Ausgaben und Word-Nachwahlbögen verwenden die GSM-Schulvorlage mit Logo, Titelkasten und einheitlichen Seitenrändern. Kontrollbögen trennen Belegung, mündliche Planung und offene Punkte; Nachwahlbögen zeigen Anlass, verbleibende Kurse und Rückmeldefeld. Weitere Einzelheiten: [Schulvorlage und Druckausgaben](docs/SCHULVORLAGE.md).

**Keine verbindliche Freigabe:** Der Rechtsstand für Abitur 2029, interne KOE-Sonderfälle und administrative Entscheidungen sind noch abzugleichen. Eine vollständig geprüfte Wahl kann `valid` erreichen; offene Prüffragen ergeben `needs_review`; eindeutig fehlende Belegungen sind `invalid`. Es gibt keine verbindliche Abgabe. Der bisherige Sicherheitsrahmen beschränkt den lauffähigen Stand weiterhin auf synthetische demo-IDs und Demo-Kataloge. Keine Echtdaten verwenden. Die technische M3-Lehrerverwaltung ist implementiert; Bedienung und Betriebsgrenzen: [Lehrerverwaltung](docs/LEHRERVERWALTUNG.md).

## Architektur

| Projekt | Verantwortung |
| --- | --- |
| Domain | Dateisystemfreie Fach-, Wahl-, Profil- und Verwaltungsmodelle |
| Rules | Gemeinsame Regelprüfung, Verfügbarkeit und Planung; nur Domain-Abhängigkeit |
| Storage | Versioniertes JSON, Konflikterkennung, read-only Profilprüfung, Betriebssystemidentität; nur Domain |
| ImportExport | PDF-Kontrollbogen und Importvorschauvertrag; nur Domain |
| Application | UI-unabhängige Schülerlogik auf Domain/Rules |
| StudentApp | Avalonia-Schüleroberfläche, Zusammensetzung der Komponenten |
| AdministrationStorage | Nur lehrerseitig: SQLite, append-only Historie, Profilerstellung und Verteilung; nur Domain |
| TeacherApp | Importvorschau CSV/XLSX, Stammdaten, Konto-/Home-Zuordnung, Profile, Einsammeln, Bearbeitung, Historie, Filter, Nachwahl und Angebotsvorbereitung |

Keine Rechtsregeln in UI oder Exportadapter. Planung, Schülerwahl und Verwaltungsrevisionen bleiben getrennt. Keine Onlinezugriffe durch die Desktopprogramme.

## Bauen und testen

.NET 10 LTS, SDK gemäß `global.json` (lokal 10.0.403), PowerShell 7:

```powershell
./scripts/Test.ps1 -LockedMode
```

Das Skript führt Restore, Release-Build, gesamte Testsuite einschließlich Avalonia-Headless-Smoke und die drei Beispieldatei-Schemaprüfungen aus. Einzelbefehle:

```powershell
$env:AVALONIA_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
dotnet restore GSM-Kurswahl.sln --configfile NuGet.Config --locked-mode
dotnet build GSM-Kurswahl.sln -c Release --no-restore
dotnet test GSM-Kurswahl.sln -c Release --no-build --no-restore --logger trx
dotnet run --project src/GsmKurswahl.StudentApp -c Release --no-build --no-restore
dotnet run --project src/GsmKurswahl.TeacherApp -c Release --no-build --no-restore
```

Tatsächliche Ergebnisse und fehlgeschlagene Zwischenläufe: [Testprotokoll](docs/TESTPROTOKOLL.md). Pakete sind explizit gepinnt, Lockdateien bleiben erhalten; [Abhängigkeiten](docs/ABHAENGIGKEITEN.md). Die vorhandene CI-Konfiguration ist kein Nachweis eines beobachteten CI-Laufs.

## Lehrerprogramm: Jahrgang öffnen und weiterarbeiten

Beim ersten Start führt ein Assistent durch Jahrgang (Vorschlag 2029), Fachauswahl, Schülerimport und Kontozuordnung. Danach lädt die App automatisch den zuletzt aktiven Jahrgang und zeigt offene Aufgaben: Zuordnungen prüfen, Profile bereitstellen, Zustellungen wiederholen oder Kurswahlen einsammeln. Speicherort, bestehende Datenbanken sind unter Einstellungen erreichbar; der Jahrgangswechsel unter Jahrgang verwalten. Standardablage ist der lokale Benutzer-Datenordner, alternativ ein gewähltes geschütztes Verzeichnis (im pädagogischen Netz auch U:). [Bedienung und Fehlerbehandlung](docs/LEHRERVERWALTUNG.md).

Beim Start darf nur eine Instanz pro Lehrer-Programmordner laufen, auch wenn mehrere Rechner denselben Ordner auf dem Tauschlaufwerk verwenden. Die mitgelieferte Datei `lehrerprogramm.sperre` bleibt neben der Lehrer-EXE und wird ausschließlich lesend exklusiv geöffnet; Leserechte auf dem Programmordner reichen aus. Ein zweiter Start zeigt „Das Lehrerprogramm wird bereits verwendet“. Fehlt die Datei oder ist der Ordner nicht erreichbar, bleibt der Start gesperrt. Beim Beenden wird die Sperre freigegeben; die Datei bleibt liegen. Die Testpaket-Starter verwenden trotz lokaler Programmkopie dieselbe Sperre im gemeinsamen Paketordner. Unabhängige Paket-/Programmkopien haben getrennte Sperren. Verwaltungsdaten bleiben lokal; getrennte Bestände werden nicht zusammengeführt. Details und Schulnetz-Prüfbedarf: [Startsperre](docs/LEHRERVERWALTUNG.md#startsperre-bei-gemeinsamer-programmablage-12112026).

## Bedienung Schülerprogramm

1. Start: Profil wird gelesen und geprüft, gespeicherter Wahlentwurf geladen. Die Fußzeile zeigt Profilstatus, Revision und Ausstellungsstand; Voraussetzungen sind aufklappbar und nicht editierbar. Ungültige Profile verlieren alle Berechtigungswirkung, niemals den Wahlentwurf.
2. Drei LF wählen. Persönlich oder schulisch gesperrte Angebote stehen mit Begründung in einer aufklappbaren Liste. Sport-LF ist mit einer Sportbefreiung und ohne geprüfte Schuldaten gesperrt.
3. Zwei mündliche Fächer für die Planung wählen (Pflichtschritt; Deutsch/Mathematik ohne entsprechendes LF sind automatisch gesetzt). Die spätere Prüfung sucht zusätzlich alle möglichen Kombinationen in der tatsächlichen Belegung.
4. Pflichtbereiche beantworten, weitere Kurse ergänzen, Halbjahresplan rechts kontrollieren. Eine Fremdsprache und eine Naturwissenschaft sind Pflicht. Anschließend erscheint immer die gleichwertige Alternative zweite Fremdsprache oder zweite Naturwissenschaft; LF zählen mit. Englisch, Französisch und Latein sind reguläre Angebote; Italienisch erfordert eine bestätigte geeignete Sprachlaufbahn. INF ersetzt nie die erste Naturwissenschaft. Bekannte Sportbefreiungen werden bei automatischen Pflichten berücksichtigt; vorhandene Kurse bleiben bei Änderungen erhalten.
5. Im Überblick Fehler und Klärungsfälle lesen, Prüfungsoptionen ansehen und **Kontrollbogen als PDF exportieren** wählen. Der Bogen nennt zuerst, was noch fehlt, danach die Belegung. Er enthält den aktuellen, gegebenenfalls noch ungespeicherten Stand, trägt Name und Datum im Dateinamen und öffnet sich nach dem Speichern. Die Begriffe LF, BF, HJ und Aufgabenfelder erklärt das Programm unten auf jeder Seite. Beim Wiederöffnen beginnt es dort, wo noch etwas fehlt.

Autosave nach 1,5 Sekunden ohne Änderung ist abschaltbar. Laden und Schließen schützen ungespeicherte Änderungen durch Rückfrage. LF-/Prüfungswechsel löschen zusätzliche Kurse nicht automatisch. Eine neue Profilrevision wird beim nächsten Programmstart eingelesen und bewertet die erhaltene Wahl neu. Der Offlineclient kann veraltete, verteilte Profile nicht zuverlässig erkennen; maßgeblich bleibt der aktuelle Lehrerbestand.

## Konfiguration und Dateiversionen

`appsettings.json` liegt neben der EXE. Konfigurierbar: `homeDirectory`, `choiceDirectory`, `choiceFileName`, `catalogPath`, `demoStudentId`. `GSM_KURSWAHL_SETTINGS` kann einen absoluten Pfad zu einer Testkonfiguration angeben. Standardziel ist der synthetische Demoordner `{HOME}/GSM-Kurswahl-Demo/aktuell.json`, kein Schulnetzpfad.

Das Profil heißt `profil.json` und liegt im Wahlordner (ohne Signatur, Nutzerentscheidung 27.10.2026). Es ist nur Arbeitshilfe; verbindlich prüft das Lehrerprogramm gegen den eigenen Bestand.

Aktuelle Versionen: Wahl v2, Fachangebot v3, Profil v2, Arbeitsstand/Transport v3, Lehrerdatenbank im Format 1.0. Alle veröffentlichten Versionen seit der jeweiligen Kompatibilitätsgrenze bleiben lesbar und werden nur im Speicher umgewandelt; neuere Versionen werden abgewiesen. Kompatibilitätsvertrag und Versionstabelle: [Dateiformat](docs/DATEIFORMAT.md).

## Manueller Probelauf

Testkonfiguration mit absolutem isoliertem Home-Ordner und absolutem Katalogpfad anlegen. Wahl mit D/M/E als LF beginnen; zwei mündliche Fächer planen; Pflichtbereiche ergänzen, speichern, neu starten und Halbjahre vergleichen. Ohne Profil bleiben INF/Bili und Sport-LF gesperrt. Kontrollbogen im Überblick direkt als PDF exportieren und die A4-Seiten prüfen. Eine zweite Instanz muss veraltetes Speichern als Konflikt melden; defekte JSON-Dateien dürfen nicht überschrieben werden. Aktualisierte Profile einschließlich Kontobindung werden automatisiert mit synthetischen Identitäten getestet; ein tatsächlicher Schuldomänen-/SMB-Test steht aus.

UI startet maximiert, Wiederherstellungsgröße 1440 × 900; Kopfbereich passt sich schmaleren Flächen an. Native Tastatur-/Screenreader-, 125/150-%-DPI- und PDF-Sichttests auf Schulgeräten bleiben erforderlich. Headless-Smoke ist kein Ersatz für diese Sichttests.

## Auslieferung und nächste Meilensteine

```powershell
$env:AVALONIA_TELEMETRY_OPTOUT = '1'
dotnet publish src/GsmKurswahl.StudentApp -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:RestoreConfigFile=NuGet.Config -o artifacts/publish/student-win-x64
dotnet publish src/GsmKurswahl.TeacherApp -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:RestoreConfigFile=NuGet.Config -o artifacts/publish/teacher-win-x64
```

Den gesamten jeweiligen Ausgabeordner verteilen. Der zuvor versuchte selbstenthaltende M1-Publish scheiterte an fehlenden Runtimepaketen; ein M2-Standalone-Paket wird mit diesem Entwicklungsstand nicht als getestet behauptet. Frameworkabhängiger Publish ist mit `--self-contained false` ohne Runtime-ID möglich und benötigt .NET 10 auf dem Zielgerät. Keine automatische Verteilung.

M3 technisch umgesetzt: Jahrgang/LF-Angebote vor Ausgabe konfigurieren, Klasse-10-Import, Profilerstellung und -verteilung, separater SQLite-Lehrerbestand und Historie. Native Schulnetzprüfung und fachliche Freigabe bleiben offen. Einstieg: [M3-Bedienung und Betrieb](docs/LEHRERVERWALTUNG.md), synthetisches Importsample `samples/klasse10-demo.csv`. M4: Planungen und Streichungen. M5: ASV-Abgleich, Netzpilot und endgültiges Release. M6 (Ausbaustufe, nur Konzept): Online-Kurswahl im Browser mit Anmeldung über das Schulverzeichnis (LDAP), siehe [M6-Konzept](docs/M6_ONLINE_ANMELDUNG.md). Fachliche Grenzen und Entscheidungen: [Offene Punkte](docs/OFFENE_PUNKTE.md), [Regel-/Quellenstand](docs/RECHTSQUELLEN.md), [Entwicklungsanweisungen](AGENTS.md).

Für die Verteilung im pädagogischen Netz ist `M:\Allgemein` voreingestellt. Nach Fachauswahl und Schülerimport unter **Wahl organisieren → Schülerdateien verteilen** die Ziele `Klasse\Nachname.Vorname` prüfen und gemeinsam bestätigen. Einzelne Vorschläge für abweichende Namen (z. B. mit Endziffer `2` oder Zweitnamen) brauchen ein eigenes Häkchen. Bei offenen Zuordnungen lässt sich ein freier Ordner der jeweiligen Klasse aus der Vorschau auswählen. Bei geöffneter App werden neue Wahlen aus bestätigten Ordnern alle 60 Sekunden eingelesen. [Schülerzuordnung und Verteilung](docs/LEHRERVERWALTUNG.md#gemeinsame-verteilung-und-automatisches-einsammeln).

### Persönlicher Schülerstart nach M3-Korrektur

Die gemeinsame Schüler-App verwendet jetzt Konfigurationsschema 2: keine feste Schüler-ID und kein zusätzlicher Demo-Unterordner. Die Lehrer-App verteilt `profil.json` und das aktuelle `fachangebot.json` nach `Kurswahl\Daten` im bestätigten persönlichen Ordner; dort entsteht auch `aktuell.json`. Mit mitverteiltem Programm startet `Kurswahl\Kurswahl starten oder weiterführen.bat` das Programm aus `Kurswahl\Programm` (Aufbau: [Lehrerverwaltung](docs/LEHRERVERWALTUNG.md)). Manueller Start: `GsmKurswahl.StudentApp.exe --wahlordner "C:\Demo\10a\Muster.Demo\Kurswahl\Daten"`. Alternativ setzt die Schulumgebung `GSM_KURSWAHL_HOME` auf den Datenordner; ohne Vorgabe gilt das Benutzer-Home. Der Beispielpfad ist rein synthetisch.

Die ID wird aus genau diesem Einzelprofil gelesen. Sie ist keine Berechtigungsbestätigung; die Lehrerverwaltung prüft Zuordnung, Vorbildung und Angebot erneut. Fehlende/ungültige Profile verhindern den Start in einem geratenen Schülerkontext und verändern keine vorhandene Wahl. Konfigurationen mit Schema 1 behalten ihre feste demo-ID und ihren Unterordner; sie werden nicht automatisch migriert. Unbekannte Versionen werden abgewiesen.

## M4-Kursplanung (28.10.2026)

Planungsstände und Entscheidungen gehören zum Grundschema des Lehrerbestands (Format 1.0).

- **Auswertung:** Nachfrage je Angebotskennung (einschließlich LF/BF und normal/bilingual) und Halbjahr, LF-Kombinationen und gemeinsame Belegungen. „Alle“, „Abgänger“ und „planungsrelevant“ werden getrennt gezeigt. Bestätigte Abgänger zählen nie zur Planung; voraussichtliche sind umschaltbar. Die direkt in der Kopfleiste einstellbare Zielgruppengröße liefert nur eine aufgerundete Schätzung, keine Untis-Gruppen oder Stundenplanung.
- **Planungsstände:** vollständiger Jahrgangsstand mit Angebot, Verwaltungsrevisionen, Stammdaten/Voraussetzungen, Nachwahlvermerken, Regelversion und Analyseparametern. Unveränderlich speichern und wahlweise mit dem aktuellen Stand oder einem anderen gespeicherten Stand/Szenario vergleichen. Szenarien werden ausdrücklich als solche angezeigt und verändern keine aktiven Wahlen.
- **Streichung:** genaue Angebotsvarianten wählen, simulieren, betroffene Personen und Regelmeldungen prüfen (kombinierbar filterbar nach `nachwahl_nötig`, `nach_streichung_weiterhin_gültig`, `ungeprüfter_sonderfall`, `ungültig` und `abgänger`). Ersatzangebote sind nach Fachvariante/Kursart priorisierte und gegen die bestätigte Sprachlaufbahn geprüfte vorläufige Vorschläge; nichts wird automatisch gewählt. Bleibt eine Wahl trotz Streichung eines Zusatzkurses strukturell gültig, wird keine künstliche Nachwahlpflicht ausgelöst. Nur Vorschau plus Bestätigung übernehmen die Änderung; eine Texteingabe ist nicht nötig. Die gestrichenen Angebote werden automatisch im Änderungsprotokoll benannt. Inzwischen geänderte Stammdaten, Wahlen oder Nachwahlvermerke erzwingen eine neue Vorschau.
- **Übernahme:** Angebot, neue Verwaltungsrevisionen und Nachwahlvermerke werden gemeinsam in einer SQLite-Transaktion gespeichert. Originale Schülerwünsche bleiben in der Historie. Auch unbetroffene Wahlen erhalten die neue Angebotsversion, damit sie keinen künstlichen Versionsfehler bekommen. Das aktuelle Fachangebot anschließend erneut über die Schülerdateiverteilung zustellen; die Übersicht zeigt den Bedarf.
- **Rücknahme:** ein gespeichertes Angebot als Wiederherstellung simulieren und ausdrücklich übernehmen. Das erzeugt neue Revisionen. Entfernte Schülerwünsche werden anschließend bei Bedarf einzeln aus der Wahlhistorie wiederhergestellt; Nachwahlen werden nicht automatisch als erledigt markiert.

Bestehende fachliche Freigabegrenzen bleiben bestehen: `needs_review` ist keine verbindlich gültige Wahl. Der ASV-Abgleich ist verfügbar. Der Schulnetz-Pilot steht aus.

## Fertiger Testjahrgang mit 80 Schülern

`Testversion-80-Schueler.cmd` im Projektordner doppelklicken. Die Testversion öffnet einen getrennten Bestand unter `artifacts/demo-80`; sie ändert den normalen Verwaltungsort nicht. Beim ersten Start werden 80 synthetische Schüler samt Vorbildung, vollständigen Kurswahlen, persönlichen Dateien und Planungsständen angelegt. Weitere Starts erhalten eigene Änderungen. Vorhandene nicht als Demo markierte Ordner werden nicht überschrieben.

Vier Klassen (10a–10d) mit je 20 Personen, 16 LF-Kombinationen, normale/bilinguale BIO-Angebote, Fremdsprachen, Informatik, Psychologie und SIA. 68 aktive, 8 voraussichtliche und 4 bestätigte Abgänger: die Auswertung zählt je Filter 76 oder 68 planungsrelevante Personen. Zwei Ausgangsstände und das separate Szenario „BIO LF bilingual entfällt“ stehen unter Kursplanung bereit.

Alle 80 Wahlen werden beim Erzeugen mit dem produktiven Regelkern auf Invalid-Meldungen geprüft. Sie sind strukturell vollständig; der Prüfstatus richtet sich nach den persönlichen Voraussetzungen und den Regelbefunden. Keine verbindliche Abgabe wird fingiert. Daten ausschließlich synthetisch. Das Startskript baut bei fehlender EXE mit .NET 10; nach Quellcodeänderungen die Testversion wie oben beschrieben neu bauen.

## Testpaket für Kolleginnen und Kollegen

`Testpaket-bauen.cmd` doppelklicken (benötigt das .NET-10-SDK). Es entsteht `artifacts/testpaket/GSM-Kurswahl-Testpaket-<Datum>-<Kennung>.zip` mit beiden Programmen (Windows x64, selbstenthaltend, keine Installation nötig) und einer `.cmd`-Datei je Stand. Den gewünschten Stand doppelklicken; `LIESMICH.txt` im Paket erklärt die Bedienung.

Für angeforderte Testpakete gilt seit 17.11.2026 als Standardziel
`C:\Users\m-zim\116522 Gymnasium bei St. Michael\ESL - General\Schulorganisation\Softwareentwicklung\Kurswahl-Testversion`.
Jede Bereitstellung erhält einen eigenen Unterordner `YYYY-MM-DD_HH-MM`; die Starter
liegen direkt darin. Vor der Bereitstellung Gesamttests und Paketprüfung ausführen,
danach die vollständige Kopie per SHA-256 mit dem Bauordner vergleichen. Die neue
und die unmittelbar vorherige Version bleiben verfügbar; ältere erst nach erfolgreicher
Prüfung und gegebenenfalls geprüfter Sicherung ihrer Arbeitsdaten entfernen.
Der Bauprozess selbst erzeugt weiterhin nur das lokale Paket. Verbindlicher Ablauf,
Sicherungsort und Schutz bestehender Daten: [Testpaket-Regeln](AGENTS.md#testpakete).

| Stand | Inhalt |
| --- | --- |
| Lehrer 1 | Ganz am Anfang: Einrichtungsassistent, Schülerliste und leere Klassenordner liegen bereit |
| Lehrer 2 | 80 Schüler importiert, nichts verteilt |
| Lehrer 3 | Profile und Fachangebot verteilt, keine Wahl |
| Lehrer 4 | 60 von 80 Wahlen liegen in den Schülerordnern, vier davon noch nicht fertig; das Programm liest sie beim Öffnen ein |
| Lehrer 5 | Alle 80 Wahlen eingesammelt, Kursplanung vorbereitet |
| Lehrer 6 | BIO LF bilingual gestrichen, Nachwahl offen |
| Schüler 1–3 | Blanko, Wahl angefangen, Wahl fertig |
| Schüler 4–7 | Bili/INF/Italienisch, Sportbefreiung, fehlende Zusatzvoraussetzungen, unbekannte Vorbildung |
| Durchlauf | Öffnet Schüler und Lehrer gemeinsam mit demselben frischen Stand; wählen und automatisch einsammeln |

**Jeder Klick beginnt von vorn:** Die Starter erzeugen einen neuen lokalen Lauf unter `%LOCALAPPDATA%\GSM-Kurswahl-Testpaket\<Paketkennung>\Laeufe`. Bereits erzeugte Läufe bleiben erhalten. Pro gemeinsamem Paketordner darf nur ein Lehrerfenster geöffnet sein; ein zweiter Lehrerstart zeigt die Startsperre. Schülerfenster bleiben parallel nutzbar. Alte Laufordner bleiben zur Fehleranalyse erhalten und können nach Schließen der Testfenster über `Testdaten-Ordner oeffnen.cmd` im Explorer aufgeräumt werden. Ein Zurücksetzen durch Löschen ist vor dem nächsten Test nicht nötig.

Die Programme werden einmal pro Paket und Benutzer nach `Programm` kopiert und ausschließlich lokal gestartet; die Freigabe wird nur gelesen. Gleichzeitige Erststarts stimmen die Programmkopie über eine lokale Dateisperre ab. SQLite und absolute Schülerpfade entstehen erst im jeweiligen lokalen Lauf. Lehrerstände nutzen dieselben Import-, Verteil- und Sammeldienste wie der echte Ablauf (`DemoStages.cs`). Beim gemeinsamen Durchlauf beide Fenster verwenden: Ein zusätzlicher Klick auf Lehrer 3 startet einen anderen, leeren Lauf. Vollständige Wahlen bleiben Vorwahlentwürfe mit den dokumentierten fachlichen Freigabegrenzen.

Der normale Verwaltungsort wird von den Startern nicht geöffnet. Das Paket enthält keine GSM-`schulvorgaben.json`; jeder Stand erzeugt eigene lokale Verteilungsvorgaben. Das Schülerprogramm wird nicht in die 80 Ordner kopiert. Neue Pakete in neue Freigabeordner entpacken; bestehende Pakete nicht überschreiben. Benötigt Windows PowerShell 5.1 und lokale Programmausführung; tatsächlicher Schulnetz-/Richtlinientest bleibt offen. Neue Stände: Eintrag in `DemoStages.All` und in `scripts/Publish-Testpaket.ps1`.

## Arbeitsphasen und kompakte Kursplanung (28.10.2026)

Die obere Navigation lautet **Übersicht → Wahl organisieren → Kurswahlen bearbeiten → Kursplanung → ASV-Abgleich**. Unter „Wahl organisieren“ stehen Fachauswahl, Schülerimport/Vorbildung, Verteilung, Einsammeln und Rückweg ins Verwaltungsnetz bereit. Nur dort wird der fünfstufige Verlauf angezeigt; er nennt zu jedem Schritt das Netz. Der ganze Ablauf in acht Schritten steht aufklappbar in der Übersicht, oben auf jeder Seite („So geht’s“) und unter Hilfe. Jahrgangsverwaltung liegt unter Einstellungen.

Der Bereich **Kurswahlen bearbeiten** zeigt die eingelesenen Kurswahlen als Tabelle mit LF, BF/Wahlfächern und direkt änderbarem Abgängerstatus. Voraussetzungen und Kontozuordnungen stehen weiterhin im Schülerbestand zur Verfügung; die verbindliche Prüfung nutzt sie unverändert. Offene Nachwahlen/ungültige Wahlen sind markiert, Prüfdetails stehen im Tooltip.

Die Kursplanung zeigt alle Fächer in einer kompakten Matrix mit separaten Spalten für LF/BF und bilinguale Varianten. Im breiten Fenster stehen zwei Tabellenblöcke nebeneinander; im schmalen Fenster ein Block. Der Abgängerfilter liegt direkt oben und aktualisiert die Zahlen sofort. Bestätigte Abgänger bleiben ausgeschlossen. Eine Zahl bezeichnet identische Halbjahreszahlen; abweichende KS1-/KS2-Zahlen werden getrennt dargestellt. Unterschiedliche Einzelhalbjahre (z. B. GK/GEO) bleiben explizit sichtbar. Null bedeutet keine Nachfrage, ein Strich bedeutet kein entsprechendes Angebot/Zeitraum.

LF-Kombinationen, Überschneidungen und Gruppenschätzungen bleiben in aufklappbaren Details bzw. Tooltips erreichbar. Der bestehende Demo-Start verwendet jetzt artifacts/combined-print-build und öffnet weiterhin denselben Bestand unter artifacts/demo-80. Eine noch laufende alte Testversion vor dem erneuten Start schließen.

### Zusätzlicher GK-/Geo-Testbestand

Testversion-GK-Geo.cmd öffnet 80 synthetische Schüler in einem separaten Bestand unter artifacts/demo-80-gk-geo. Enthalten sind GK-BF in HJ 1, HJ 1/2, HJ 1/3/4 und HJ 1–4 sowie Geo-BF nur HJ 3 bzw. HJ 3/4. Verkürzte Einzelhalbjahresbelegungen sind W-LF-Schülern zugeordnet. Bisherige Testdaten bleiben erhalten. GK/Geo werden in Ergebnissen und Planung ausdrücklich nach Halbjahr angezeigt.

## Netzwechsel, Drucken und Nachwahlbögen (28.10.2026)

Das Verteilen der Schülerdateien und das Einsammeln erfolgen im **pädagogischen Netz**; dort ist das Lehrerprogramm im Allgemeinen nicht vorinstalliert. Vor dem Wechsel ins pädagogische Netz im Verwaltungsnetz unter **Wahl organisieren → Schülerdateien verteilen → „Ich bin im Verwaltungsnetz“ → Paket für pädagogisches Netz speichern (.zip inkl. Programm) …** ein Paket mit Lehrerprogramm, selbstenthaltendem Schülerprogramm (falls vorhanden), Transportstand (`.gsm-transfer`), Starter (`Lehrerprogramm starten.cmd`) und Anleitung erzeugen (alternativ über **Nur Transportdatei speichern …** nur die `.gsm-transfer`-Datei). Im pädagogischen Netz das ZIP vollständig in einen geschützten Ordner (z. B. auf U:) entpacken, `Lehrerprogramm starten.cmd` starten und den vorgeschlagenen **Transportstand übernehmen und öffnen** (legt den Unterordner `Arbeitsstand` an). Dort das Schülerlaufwerk prüfen/zuordnen, Schülerdateien verteilen und die Wahlen einsammeln.

Nach dem Einsammeln und Klären offener Konflikte (bzw. dem abschließenden Einsammeln) unter **Wahl organisieren → Stand zurückbringen → Stand für Verwaltungsnetz speichern …** die Rück-Transportdatei sichern und im Verwaltungsnetz über **Transportdatei öffnen …** laden. Den aktuellen Stand der Wahlen zeigt das Lehrerprogramm auch schon im pädagogischen Netz (Karte „Stand der Wahlen“ beim Einsammeln, Übersicht, Kurswahlen bearbeiten); ein Zwischenstand lässt sich jederzeit auf demselben Weg mitnehmen. **Wichtig:** Sobald die Transportdatei nach dem abschließenden Einsammeln sicher im Verwaltungsnetz angekommen und geöffnet ist, das Lehrerprogramm im pädagogischen Netz schließen und den gesamten dort entpackten Paketordner (samt Programm, Transportdatei und lokalem `Arbeitsstand`) sowie das ZIP vollständig löschen.

Die `.gsm-transfer`-Datei selbst enthält den aktiven Jahrgang mit Stammdaten, Voraussetzungen, Fachangebot, Schülerwahlen, Revisionen, Nachwahlvermerken, Profil-/Verteilungsprotokollen und Planungsständen; beim Paket-Export (`.zip`) werden die Programmordner sauber ohne lokale Laufzeitdatenbanken oder Sperrdateien dazugepackt (Wahlordner der Schüler sind nicht enthalten). Eine einzelne `aktuell.json` oder eine manuell kopierte laufende SQLite-Datei reicht für den Netzwechsel nicht. Weiterarbeit erfolgt im entpackten Ordner, im pädagogischen Netz auch auf U:. Den Bestand jeweils nur an einem Arbeitsplatz öffnen. Keine Zusammenführung: Nach dem Netzwechsel ausschließlich den übernommenen Stand weiterbearbeiten; der ältere lokale Bestand bleibt zur Sicherheit erhalten. Der normale Programmstart merkt sich den neuen Ort. Die ausdrücklich auf einen Demo-Ordner festgelegten Teststarter öffnen dagegen weiterhin ihren ursprünglichen Testbestand; einen übernommenen Stand dort erneut über Einstellungen auswählen.

**Drucken …** in der Kursplanung speichert die angezeigte Fächer-/Wahlzahlenmatrix einschließlich Abgängerfilter und Stand als A4-PDF und öffnet sie im PDF-Programm. Dort kann über Strg+P auf Papier gedruckt werden. Die UI zeigt keine Gruppengröße oder geschätzten Gruppen mehr; das historische Datenfeld bleibt für gespeicherte Planungsstände kompatibel.

Die Streichungsauswahl blendet D/M/E für BF und LF sowie die fest vorgesehenen BF G, GK, GEO, SP, ETH, ER, KR, BK und MU aus (schulische Planungspräferenz, keine neue Rechtsregel). Die Vorschau zeigt alle betroffenen Schüler mit entfallenden und verbleibenden Wahlen als Tabelle. Prüfhinweise stehen im Tooltip. Nach bestätigter Übernahme werden eine gemeinsame PDF und eine bearbeitbare Word-Datei (.docx) mit allen betroffenen Schülern unter `Nachwahlboegen` im aktuellen Verwaltungsverzeichnis erstellt. Jeder Schüler beginnt auf einer neuen Seite mit Absage, Auftrag, Eintragstabelle (Fach, Kursart, Halbjahre, ersetztes Fach), Abgabedatum, Unterschrift und verbleibender Wahl; sortiert nach Klasse und Name. **Nachwahlbögen öffnen** öffnet den Ordner. **Nachwahlbögen erneut erstellen** erzeugt die Bögen aus den gespeicherten Streichungsrevisionen erneut; ein Schreibfehler macht die gespeicherte Streichung nicht rückgängig. Die Bögen fordern eine Rückmeldung an; die Regelprüfung entscheidet weiterhin separat, ob die verbleibende Wahl strukturell unvollständig ist.

## M5: Abgleich und Abschluss (28.10.2026)

Unter **ASV-Abgleich** lässt sich der ASV-BW-Export „zz Kursstufe Fächerwahl“ als XLSX oder CSV mit Kursen, Halbjahren und mündlichen Fächern vergleichen. Abweichungen lassen sich exportieren und unter **Kurswahlen** prüfen.

Jahrgangssicherung und Wiederherstellung verwenden den vollständigen Jahrgangstransport. Die Kursplanung exportiert Nachfragezahlen nach CSV/XLSX.

Bedienung, Formate, Backup-/Wiederherstellungsablauf und Schulnetz-Pilotplan: [M5-Abschluss](docs/M5_ABSCHLUSS.md). Synthetisches, bewusst unvollständiges Prüffallsample: `samples/kursabgleich-demo.csv`. Programmpaket, Versionsnummer und Aktualisierung: [BETRIEB.md](docs/BETRIEB.md). Releasevorbereitung: `./scripts/Publish-Release.ps1` (Schülerprogramm immer selbstenthaltend für Windows x64, also ohne .NET-Installation auf Schülerrechnern; Lehrerprogramm frameworkabhängig, mit `-SelfContained` ebenfalls selbstenthaltend; GSM-Vorgaben `schulvorgaben.json` liegen automatisch neben dem Lehrerprogramm, `-Schulvorgaben <Datei>` ersetzt sie, siehe [Lehrerverwaltung](docs/LEHRERVERWALTUNG.md)). Keine Produktivfreigabe und kein Deployment.

## Browser-Testversion für Schülerinnen und Schüler (`Kurswahltest`)

Unter [web/Kurswahltest](web/Kurswahltest/index.html) liegt eine statische Browser-Testversion für zu Hause (Zieladresse `https://gsmzi.github.io/Kurswahl/`). Sie entspricht optisch und fachlich dem Schülermodul, stellt aber **Schritt 0 („Vorinfos“)** voran, in dem Schülerinnen und Schüler ihre Sprachenfolge, Profil- und Religionsangaben sowie eventuelle Sportbefreiungen selbst auswählen. Alle Daten bleiben lokal im Browser (`localStorage`); es findet keine Übertragung ins Netz und keine Abgabe an die Schule statt.

- Desktop-Testmodus derselben Oberfläche: `GsmKurswahl.StudentApp.exe --testversion`
- Fachangebot aktualisieren und statisches Web-Bundle bauen: `./scripts/Publish-Kurswahltest.ps1` (übernimmt `samples/fachangebot-demo.json` oder ein eigenes exportiertes Angebot via `-CatalogPath` nach `web/Kurswahltest/` und `artifacts/kurswahltest/`)
- GitHub-Pages-Bereitstellung: Workflow [deploy-kurswahltest.yml](.github/workflows/deploy-kurswahltest.yml) (in den GitHub-Repository-Einstellungen unter *Settings → Pages → Source* „GitHub Actions“ wählen).
