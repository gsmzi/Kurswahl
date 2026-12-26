# Lehrerverwaltung – M3

Stand: 27.10.2026. Technischer Erprobungsbetrieb ausschließlich mit synthetischen `demo-`-IDs und Demo-Katalog. Kein Schulnetzpilot und keine Freigabe für Echtdaten. Das Starten der Lehrer-EXE ist keine Autorisierung: Schutz von Datenbank und Installationsverzeichnis erfolgt durch administrativ geprüfte Betriebssystemrechte. Die manuelle Bearbeiterkennung dient im Demoablauf der Nachvollziehbarkeit, nicht der Authentifizierung.

## Start und Bestand

`dotnet run --project src/GsmKurswahl.TeacherApp -c Release --no-build --no-restore`

Beim ersten Start führt die Einrichtung durch Fachauswahl, Schülerliste und gemeinsame Verteilung. Danach öffnet sich automatisch die Aufgabenübersicht des zuletzt aktiven Jahrgangs. Angefangene Einrichtungen werden beim gespeicherten Schritt fortgesetzt. Der vollständige Ablauf und die Standardablage sind unten unter **Jahrgangsbezogener Einstieg und Einrichtung** beschrieben.

SQLite liegt im Verwaltungsnetz lokal, im pädagogischen Netz im persönlichen Laufwerk U: (lokale Stationsordner werden durch die Selbstheilung zurückgesetzt). Eine exklusive Begleitdateisperre schützt gegen zwei schreibende Verwaltungsprozesse, auch von verschiedenen Rechnern. Im Schülerbestand lassen sich Name/Klasse/ID, Prüfstatus und Nachwahl kombinieren. `invalid` führt zu Nachwahlbedarf; offene Freigaben bleiben `needs_review`. Bestätigte Änderungen werden sofort im Lehrerbestand gespeichert.

## Startsperre bei gemeinsamer Programmablage (12.11.2026)

Der Start der Lehrer-EXE hält vor dem Öffnen eines Verwaltungsbestands eine exklusive Dateisperre auf `lehrerprogramm.sperre` im Programmordner. Die Datei wird beim Build und Publish mitgeliefert. Auch bei verschiedenen Benutzern oder Rechnern, die dieselbe Programmablage verwenden, kann nur eine Instanz starten. Beim zweiten Start erscheint „Das Lehrerprogramm wird bereits verwendet“ mit der Aufforderung, die andere Instanz zu schließen. Die zweite Instanz öffnet weder die Verwaltung noch die automatische Sammlung.

Die Sperrdatei wird nur gelesen: Ein geschützter Programmordner mit Leserechten genügt. Sie wird weder beschrieben noch gelöscht; sie enthält keine Personen-, Konto- oder Rechnernamen. Ihre bloße Existenz bedeutet keine Belegung. Beim regulären Ende wird der offene Dateihandle freigegeben; auch ein Prozessabbruch hinterlässt deshalb keine dauerhaft belegte Sperrdatei. Nach einem Rechner- oder Netzwerkausfall kann die Freigabe durch den Dateiserver verzögert sein. Keine Datei löschen oder ersetzen, um eine laufende Sperre zu umgehen.

Fehlende Sperrdatei, fehlende Leserechte oder eine nicht erreichbare Freigabe verhindern den Start mit einer eigenen Hinweismeldung. Die Sperre wird nicht stillschweigend lokal ersetzt. Zur Wiederherstellung bei geschlossener Anwendung den vollständigen Programmordner einschließlich Sperrdatei bereitstellen. Aktualisierungen erst nach Schließen aller Instanzen durchführen.

Geltungsbereich ist genau die gemeinsame Programmablage. Getrennte Kopien der Lehrerprogramme haben getrennte Sperren. Auch Demo-/Testfenster (`--test-stage`, `--demo-80`) erwerben die Startsperre vor dem Öffnen. Die Testpaket-Starter übergeben am Ende der Argumente `--startsperre "<gemeinsamer _system/TeacherApp-Ordner>"`: Damit sperren die lokalen Programmkopien aller Kollegen dieselbe Originaldatei auf der Freigabe. Ein fehlender/unzugänglicher Originalordner wird nicht durch eine lokale Sperre ersetzt. Die reine Testdatenvorbereitung ohne Fenster bleibt parallel möglich, ebenso das Schülerprogramm. Die vorhandene Datenbanksperre gilt weiter. SQLite liegt weiterhin lokal, auch wenn das Programm auf dem Tauschlaufwerk liegt. Die Startsperre überträgt keine Bestände zwischen Benutzern/Rechnern und führt keine Stände zusammen.

Vor dem Einsatz im Schulnetz prüfen: zwei Rechner starten dieselbe Ablage (auch über UNC und zugeordneten Laufwerksbuchstaben); zweiter Start wird abgewiesen; Beenden und erzwungenes Prozessende erlauben einen erneuten Start; Leserechte ohne Schreibrechte genügen. Verhalten bei Freigabe-/Verbindungsunterbrechung mit der Schul-IT erproben. Die Startsperre setzt korrekt durchgesetzte Dateifreigabesperren des Servers voraus und ersetzt weder Dateirechte noch den bestehenden Netzwechselablauf. Ein bereits geöffneter Prozess wird bei späterem Verlust der Verbindung zur Programmablage nicht automatisch beendet. Noch kein Schulnetz-Pilotnachweis.

## Klasse-10-Import

CSV: UTF-8, Semikolon, Kopfzeile; Anführungszeichen und eingebettete Zeilenumbrüche unterstützt. XLSX: genau ein Blatt, keine Formeln, nur Werte; gemeinsame/inline Zeichenfolgen und lückenhafte Zellbereiche unterstützt. Es handelt sich um einen allgemeinen Tabellenadapter, nicht um einen ASV-Adapter. Grenzen: 8 Millionen CSV-Zeichen, 16 MB entpackte XLSX-Daten, höchstens 10000 Datensätze, XLSX höchstens 100 Spalten. Mehrblattdateien und Formeln werden ausdrücklich abgewiesen.

Spaltenzuordnung über deutsch beschriftete Auswahllisten: rechts die passende Spaltenüberschrift der geladenen Tabelle wählen. Gleichnamige technische Spalten werden vorgeschlagen; optionale Angaben können ohne Zuordnung bleiben. Pflichtfelder sind mit * markiert, Tooltips erläutern Bedeutung und Werte. Die technischen Feldnamen in der folgenden Tabelle dienen nur als Referenz. Pflichtfelder: `studentId`, `class`, `year` sowie `name` oder beide Felder `firstName` und `lastName`. Weitere Zielfelder:

| Felder | Bedeutung/Werte |
| --- | --- |
| firstName, lastName, folder | Vor-/Nachname für `Klasse/Nachname.Vorname`; `folder` überschreibt optional den Schülerordnernamen innerhalb der Klasse. |
| username, home | Optionales schulisches Benutzerkonto; optional expliziter Wahlordner statt der Ableitung aus Namen. |
| italian, bridge, imp, bilingual | ja/nein bzw. yes/no, true/false, 1/0; leer/unknown/unbekannt bleibt unbekannt |
| religion | ETH, ER, KR oder leer |
| sport | Kommagetrennte Halbjahre 1–4; leer, unknown oder `keine`/`none` bedeutet: keine Befreiung (Nutzerentscheidung 26.12.2026) |
| languages | Bestätigte fortgeführte Sprachlaufbahnen als kommagetrennte Fachkennungen |
| religionPermission, religionExamPermission | Minimierte administrative Bestätigungen für Belegung/Prüfung; keine Ableitung aus dem Namen des Fachs |
| permanentSport | Dauerhafte Sportbefreiung ja/nein; leer/unknown bedeutet nein. Bei „ja“ ohne Halbjahre bleibt der Ersatzbedarf zu klären |
| departure | aktiv, voraussichtlich, bestaetigt; ohne sensible Begründung |

Die tabellarische Vorschau wählt alle fehlerfreien Zeilen vor. Eine gemeinsame Bestätigung übernimmt sie, auch beim Nachimport. Geänderte Felder sind gelb markiert; Tooltip zeigt bisherigen und vorgeschlagenen Stand. Fehler bleiben ausgeschlossen. Bei gleichbleibender Herkunft werden nachträgliche Verwaltungskorrekturen geschützt. Inhaltlich unveränderte Zeilen erzeugen auch in geänderten Dateien keine Revision. Bereits aufgelöste Ordner bleiben bei unverändertem relativen Ziel erhalten. Änderungen an Konto/Ordner heben die Zuordnungsbestätigung auf. Wahlhistorien bleiben erhalten. Falls einzelne Speicherungen scheitern, nennt die Anzeige Teilerfolge und abgelehnte Personen; keine behauptete Gesamttransaktion.

`samples/klasse10-demo.csv` enthält synthetische Vor-/Nachnamen und einen abweichenden Ordnernamen. Eine Windows-SID oder Zertifikatseinrichtung wird nicht benötigt. Home bezeichnet den vorhandenen persönlichen Ordner; er wird nie erzeugt. Darunter legt die Verteilung den eigenen Unterordner `Kurswahl` an (siehe **Ordneraufbau im persönlichen Ordner**).

### Sportbefreiung (Nutzerentscheidung 26.12.2026)

Der ASV-Export enthält keine Sportbefreiungen. Ohne Eintrag gilt deshalb „keine Befreiung“; niemand muss das anklicken. Nur Befreite werden eingetragen:

- Nach dem Import **Datensätze kontrollieren → Öffnen → Sportbefreiung**: befreite Halbjahre, z. B. `3, 4`, und bei Bedarf „Dauerhaft: Ja“. Die Kontrolle zeigt die Spalte „Sport befreit“ und nennt alle Eingetragenen.
- Am besten vor dem Verteilen, denn das Schülerprogramm liest die Angabe aus dem Profil. Nach einem späteren Eintrag braucht die Person neue Schülerdateien.
- Ein erneuter Import der ASV-Liste lässt den Eintrag stehen.
- Merkblatt und Schülerprogramm (Schritt „Pflichtbereiche“) bitten Befreite, sich vor dem Weiterwählen zu melden.

Gespeichert bleibt „ohne Eintrag“; erst die Prüfung setzt den Standard ein (`AcademicRules.WithSportDefault`). Bereits importierte Personen brauchen daher keinen neuen Import, und gelieferte Dateien veralten nicht. Der Standard gilt nur für den geprüften Bestand, nicht für ungeprüfte Profile.

### Auslandsschüler (14.12.2026)

Nutzerentscheidung 14.12.2026: Personen, deren Klasse den Begriff „Ausland“ enthält (Groß-/Kleinschreibung egal), sind Auslandsschüler. Sie waren im Vorjahr in Klasse 10 und haben dort bereits gewählt; der aktuelle ASV-Export liefert für sie nur den Namen. Die Oberstufenberatung fragt Änderungswünsche per Mail ab.

Form im ASV-Export „GSM Export für Kurswahl“ (anonymisierte Musterdatei vom 14.12.2026): Klasse „Auslandsaufenthalt“, Klassengruppe „1“, Profil vorhanden (I, IMP oder NWT), Unterrichtsfächer leer. Das Profil wird deshalb übernommen; Religion/Ethik, Sprachen und Brückenkurs bleiben ebenso wie der bilinguale Zug (Klassengruppe „1“ ist weder „bili“ noch „reg“) unbekannt und werden im Bereich „Auslandsschüler“ nachgetragen. Im Profil-Auswahlfeld steht NWT für „anderes Profil“.

- Im Importschritt erscheint dafür der Bereich „Auslandsschüler: Klasse-10-Angaben nachtragen (Anzahl)“. Er öffnet sich von selbst, solange Angaben fehlen. Je Person lassen sich Profil (Italienisch, IMP, anderes Profil), bilingualer Zug, Religion/Ethik Klasse 10, Sprachen und Brückenkurs direkt eintragen und speichern (neuer Stand des Datensatzes mit Bearbeiter und Zeitpunkt). Beim Profil Italienisch trägt das Programm „I“ bei den Sprachen sichtbar mit ein (Nutzerentscheidung 26.12.2026: Italienisch beginnt am GSM in Klasse 8). Trifft das bei einer Person nicht zu, wird es dort wieder gelöscht und bleibt gelöscht. Sind noch keine Sprachen eingetragen, kommt „I“ erst mit den anderen dazu; allein würde es Französisch und Latein sperren. In den Personendetails gilt dasselbe. „Kurswahl erfassen →“ öffnet die Person im Kurswahlraster; „Alle Details“ führt zu den übrigen Angaben (Sportbefreiung, Freigaben, Abgängerstatus).
- Erneuter Import: Bei Auslandsschülern überschreiben leere (unbekannte) Importwerte keine bekannten Angaben. Ein bekannter Importwert ersetzt weiterhin den bisherigen Wert. Für alle anderen Schüler gilt das bisherige Verhalten.
- Übernahme aus dem Vorjahr: Wird Abitur *Jahrgang − 1* in derselben Jahrgangsverwaltung geführt, bietet der Bereich „Aus Abitur … übernehmen …“ an. Die Zuordnung erfolgt ausschließlich über die Schüler-ID (keine Namenszuordnung). Die Vorschau zeigt je Person, welche unbekannten Angaben ergänzt werden und ob die Vorjahreswahl übernommen wird; erst „Übernahme bestätigen“ schreibt. Bereits bekannte Angaben des aktuellen Jahrgangs bleiben stehen. Die Vorjahreswahl wird nur übernommen, wenn im aktuellen Jahrgang noch keine Wahl erfasst ist; sie wird als Lehreränderung mit Herkunftsangabe gespeichert. Angebote, die es nicht mehr gibt, die gestrichen oder dieses Jahr in Schritt 1 nicht ausgewählt sind, sowie nicht mehr angebotene Halbjahre entfallen und werden gemeldet. Der Vorjahrgang selbst bleibt unverändert; eine Wiederholung erzeugt keine weiteren Revisionen.
- Verteilung (Nutzerentscheidung 14.12.2026): Auslandsschüler haben keinen Wahlordner im Schulnetz und werden von der gemeinsamen Verteilung ausgenommen; die Vorschau nennt ihre Anzahl. Unter „Einzelfälle“ sind sie abgewählt, können dort aber bei Bedarf gezielt ausgewählt werden. Die ASV-ID bleibt nach dem Auslandsjahr gleich (Nutzerangabe), sodass die Vorjahresübernahme sie findet.

## Gemeinsame Verteilung und automatisches Einsammeln

Im pädagogischen Netz ist **Alle Klassen (M:) → Allgemein** der GSM-Austeilordner. Das veröffentlichte Lehrerprogramm und daraus erzeugte Netzwechselpakete schlagen unter **Wahl organisieren → Schülerdateien verteilen** `M:\Allgemein` vor. Darunter liegen direkt die Klassen, etwa `10A`, und darunter die persönlichen Ordner. Beispiel mit frei erfundenem Konto `M:\Allgemein\10A\probe.testa`. Ein anderes Grundverzeichnis lässt sich im selben Schritt auswählen. Ein gemeinsames Grundverzeichnis aus bereits bestätigten Pfaden hat beim Öffnen des Jahrgangs Vorrang.

**Ziele prüfen und gemeinsame Verteilung vorbereiten** zeigt die vollständigen Zielpfade. Für aus dem Import abgeleitete Ordner sucht das Programm nur innerhalb der hinterlegten Klasse und vergleicht Namen ohne Beachtung der Groß- und Kleinschreibung. Der ASV-Import verwendet Familienname und Rufname.

| Anzeige | Vorgehen |
| --- | --- |
| **Bereit** | Der abgeleitete Name passt eindeutig oder ein explizit hinterlegter Ordner wurde gefunden. Zielpfad vor der Sammelbestätigung prüfen. |
| **Vorschlag** | Eine eindeutige Namensvariante wurde gefunden, etwa `probe.testa2` oder `probe.testademo` zu Rufname `Testa`. Auch ein im Ordner fehlender zweiter Vorname aus der Importliste wird erkannt. Den Pfad mit dem tatsächlichen Schulkonto abgleichen und einzeln anhaken. |
| **Offen** | Mehrere mögliche Ordner (z. B. `probe.testa` und `probe.testa2`), ein doppelt zugeordnetes Ziel oder ein nicht erreichbarer bzw. unzulässiger Pfad. Wenn der richtige Ordner vorhanden ist, im Dropdown **Ordner auswählen …** den passenden freien Ordner derselben Klasse wählen. Bei schon im Import gemeldeten Namensdubletten die tatsächlichen Ordner in der Importtabelle angeben. |

Eine Auswahl blendet denselben Ordner in den anderen Dropdowns aus. Die Sammelbestätigung verteilt `profil.json` für die bereiten Ziele, angehakten Vorschläge und gewählten Ordner. Die absoluten bestätigten Schülerpfade werden gespeichert und beim Einsammeln wiederverwendet. Offene Zeilen werden übersprungen. Fehlt der persönliche Ordner tatsächlich, muss er im Schulnetz bereitgestellt werden. Ist ein vorhandener Ordner nicht in der Liste, lässt sich sein vollständiger Pfad im **Schülerbestand → Konto und Wahlordner** hinterlegen. Die Zuordnung zum Schulkonto bestätigt die Beratung anhand der Zielpfade.

Die technischen Einzelfunktionen für einzelne Profile und den Verteilungsbericht sind eingeklappt. Erfolgreiche Gesamtausgabe führt direkt zur Übersicht; „Später verteilen“ erlaubt eine Unterbrechung mit sichtbarer Restaufgabe.

Bei geöffneter App werden bestätigte Schülerordner beim Start, nach der Verteilung und alle 60 Sekunden gelesen. Neue konfliktfreie Wahlen werden mit Herkunft und vollständiger Revision übernommen, auch wenn die fachliche Prüfung Hinweise enthält. Fachliche Hinweise bleiben in der Schülerübersicht; Übernahme ist keine Freigabe. Lehreränderungen, abweichende Dokument-IDs und alte Schülerrevisionen werden nicht automatisch überschrieben. Unter „Kurswahlen einsammeln“ sind Konflikte und Lesefehler sichtbar, mit manueller Konfliktentscheidung. Bei geschlossener App läuft kein Dienst.

## Profilerzeugung und Verteilung (ohne Zertifikats-/SID-Pflicht)

Auf Zertifikatssignierung (`profil.sig`), Windows-Zertifikatsspeicher, öffentliche Prüfschlüssel (`profile-trust.json`) und Windows-SID-Zuordnung wird verzichtet. Das Lehrerprogramm erzeugt pro Person eine fortlaufende Profilrevision (`profil.json`) im geschützten Bestand und verteilt diese in den bestätigten Wahlordner.

Unter „Einzelne Profile und Verteilungsbericht“ lassen sich Profile auch gezielt einzeln erstellen („1 · Neue Profile erstellen“) und zustellen („2 · Profile an Wahlordner verteilen / erneut zustellen“). Eine Wiederholung benötigt keine neue Profilversion und erzeugt keine Wahlrevision. Änderungen der Vorbildung machen die alte Ausgabe unbrauchbar; erneut erstellen und höhere Revision verteilen. Verteilungsbericht dauerhaft pro Person/Revision: `verteilt`, `nicht_gefunden`, `Zugriff_verweigert`, `Profil_abweichend`, `veraltet`.

Der Austausch benutzt eine temporäre Datei im Zielverzeichnis, eine kooperative Verteilungssperre (`.profil.lock`) und einen Vergleich des vorgefundenen Inhalts. Defekte, fremde oder unbekannt versionierte Profile werden nicht überschrieben. Wahl-Dateien (`aktuell.json`) werden beim Verteilen nicht verändert.

## Einsammeln, Korrektur und Nachwahl

Die Sammelvorschau liest `aktuell.json` aus jedem bestätigten Verzeichnis. Herkunft, Schüler-ID, Jahrgang und Kontozuordnung müssen übereinstimmen. Die Anwendung nutzt ausschließlich aktuelle Vorbildung aus dem Verwaltungsbestand; auch ein gültiges altes Profil kann diese nicht ersetzen. Eine administrativ bestätigte Herkunft ist hier eine geschützte Zuordnung, keine zusätzliche LDAP- oder Onlineprüfung. Das Schulnetz muss diesen Vertrauensanker durch ACLs absichern.

Vorschau zeigt Fehler, bereits übernommene Inhalte und Konflikte. Nach Lehreränderungen sowie bei abweichender Dokument-ID oder alten Schülerrevisionen ist eine ausdrückliche Konfliktentscheidung nötig. Ein erneutes Einlesen desselben Inhalts erzeugt keine neue Wahlrevision. Änderungen des Bestands seit Vorschau blockieren die Übernahme. Teilerfolge im Sammellauf bleiben erhalten, die Ergebnisanzeige nennt abgelehnte Personen.

Im Personenbereich lassen sich neben Kontozuordnung und Ordner auch sämtliche persönlichen Voraussetzungen (`PriorEducation`: Italienisch-Profil, Informatik-Brückenkurs, IMP, durchgehend bilingual, Religion/Ethik Klasse 10, Belegungs-/Prüfungsgenehmigung Religion/Ethik, befreite Sport-Halbjahre, dauerhafte Sportbefreiung, fortgeführte Fremdsprachen) sowie der Abgangsstatus (`DepartureStatus`) direkt bearbeiten und speichern. Die Kurswahl selbst wird seit 26.12.2026 nur noch an einer Stelle geändert, im Raster unter **Kurswahlen bearbeiten** („Kurswahl im Raster bearbeiten →“). Der frühere zweite Editor im Personenbereich ist entfallen; er speicherte Regelverletzungen ohne Rückfrage und ließ eine Nachwahl offen. Die ursprüngliche Schülerabgabe bleibt als eigener Snapshot erhalten. Historie zeigt Quelle, Bearbeiter, Zeit, Anlass, geplante mündliche Prüfungsfächer und Halbjahresunterschiede. Wiederherstellen erstellt eine neue Revision mit Verweis auf den vorher aktiven Stand. Aktuelle Validierung und Nachwahlbedarf werden beim Anzeigen aus dem derzeitigen Stammdaten- und Katalogstand neu berechnet. Offene Konflikte beim Einsammeln werden auch auf der Jahrgangsübersicht gemeldet und lassen sich in „Kurswahlen einsammeln“ gezielt übernehmen oder zugunsten des Lehrerstands verwerfen. Ein verworfener Konflikt steht als eigener Stand in der Historie. Dieselbe Schülerdatei wird deshalb nicht noch einmal vorgelegt, auch nicht nach einem Neustart oder im anderen Netz; ändert die Person ihre Wahl erneut, erscheint sie wieder.

Eine Nachwahl entsteht durch eine Kursstreichung oder wird von der Beratung mit Begründung und Frist vorgemerkt. Eine Regelverletzung allein ist seit 26.12.2026 keine Nachwahl; sie wird in Schritt 6 berichtigt. Die Beratung kann eine Nachwahl abschließen, sobald die Wahl keine Regelverletzung mehr enthält. Gelbe Prüfhinweise bleiben sichtbar. Verbindliche Endwahlabgabe bleibt bis zur geklärten Termin-/Freigabekonfiguration gesperrt.

## Angebot vor der Ausgabe

Die Fachauswahl erfolgt im Einrichtungsassistenten und wird im aktuellen Jahrgang gespeichert. Unter „Jahrgang verwalten“ kann das aktuelle Fachangebot angesehen und unverändert für die Schülerinstallation exportiert werden. Solange keine Verwaltungswahlen vorliegen, kann die Fachauswahl erneut geöffnet werden. Mit bestehenden Wahlen bleibt dieser Weg gesperrt; kontrollierte spätere Angebotsänderungen gehören zu M4.

## Datenformat und Sicherung

Format 1.0 (20.11.2026): SQLite mit `PRAGMA application_id` „GSKW“ und `user_version=1`, Rollback-Journal (`journal_mode=DELETE`, `synchronous=FULL`) statt WAL, damit der Bestand auch auf U: sicher liegt. Entwicklungsdatenbanken vor 1.0, unbekannte Versionen und fremde Dateien werden unverändert abgewiesen; keine automatische Migration. Tabellen: `students` (vollständige Stammdaten je Version), `revisions` (vollständige Wahl-Snapshots samt Herkunft und Änderungen), `reselections` (Nachwahlereignisse), `profiles` (ausgestellte exakte Bytes), `distributions` (Verteilungsereignisse je Person), `planning_snapshots`, `planning_decisions`, `collected_files`, `program_deliveries`, `deletions`. Details: [DATEIFORMAT.md](DATEIFORMAT.md#format-10-der-lehrerseite-20112026). UPDATE/DELETE-Trigger schützen diese Tabellen im normalen Betrieb; sie ersetzen keine ACLs und keinen forensischen Vertrauensanker.

Interne Stammdatenstruktur `StudentRecord.schemaVersion=1` (Format 1.0: `displayName`, Konto `windowsUsername`, kein SID-Feld), unabhängig von Wahlschema 2, Katalogschema 3 und Profilschema 2. Bestehende Austauschschemata unverändert. Domänenmodelle und gemeinsamer JSON-Vertrag liegen ohne Dateisystem in Domain; AdministrationStorage hängt nur von Domain ab. SQLite wird nur vom Lehrerprogramm referenziert.

Vor Sicherung Anwendung schließen; konsistenten Bestand (bevorzugt über „Jahrgang sichern“) in den geschützten Backupbereich kopieren und Wiederherstellung an separater Kopie prüfen. Die Datenbank darf auf einem Netzlaufwerk liegen, aber nie von zwei Programmen gleichzeitig geöffnet werden; kein automatischer Datenbankersatz. Aufbewahrung/Löschung, Rechte, Schuldomänen-/SMB-Verhalten sowie native Bedienung/DPI/Screenreader sind noch im Betriebsprozess zu bestätigen. Kein Deployment durch diesen Entwicklungsschritt.

## Orientierung in der Oberfläche (27.10.2026)

Die unter **Hilfe** erreichbare Dateiorientierung erklärt den Ablauf sowie Herkunft, Inhalt und Verwendung aller Dateien. Aufklappbare Hilfen unterscheiden Schülerlisten (.xlsx/.csv), Fachangebot (.json), lokalen Lehrerbestand (.db), persönliche Profile (profil.json), Kurswahlen (aktuell.json), PDF-Kontrollbogen und technische Einrichtungsdateien. Eine eigene Hilfe ordnet die vorhandenen Testdateien zu.

Die Arbeitsbereiche sind über die Aufgabenübersicht und Jahrgang verwalten erreichbar. Jede Import-/Ausgabeseite erklärt die Aufgabe vor den nummerierten Aktionen. Dateidialoge filtern passende Endungen; die Inhalts-/Schemaprüfung bleibt maßgeblich, weil verschiedene JSON-Dateien dieselbe Endung haben. Tooltips ergänzen die sichtbaren Hinweise an Aktionen, Spaltenauswahl und Kontozuordnung; zentrale Erklärungen sind auch ohne Maus aufklappbar erreichbar.

## Jahrgangsbezogener Einstieg und Einrichtung (27.10.2026)

Ablauf ab dem ersten Start:

1. Beim ersten Start Jahrgang (Vorschlag 2029) und synthetische Bearbeiterkennung bestätigen. Das mitgelieferte Fachangebot dient als Ausgangspunkt; keine Katalogdateiauswahl nötig.
2. Leistungsfächer auswählen und bestätigen.
3. Schülerliste laden, tabellarische Vorschau prüfen und alle gewünschten Zeilen gemeinsam übernehmen.
4. Laufwerk wählen, Ziele gemeinsam prüfen und Schülerdateien verteilen. Danach öffnet sich die Übersicht. Weitere Wahlen werden automatisch eingesammelt.

Nach Abschluss öffnet sich automatisch die **Übersicht des aktiven Abiturjahrgangs**. Sie zeigt Schülerzahl, aktuelle erfolgreiche Profilzustellungen laut letztem Bericht, eingelesene Wahlen, Nachwahlen und Klärungsfälle. „Als Nächstes“ priorisiert offene Zuordnungen, fehlende/überholte Profile, Zustellprobleme und ausstehende Kurswahlen. Daneben bleiben Schülerprofile bereitstellen, Kurswahlen einsammeln, Schülerbestand bearbeiten und Schülerliste aktualisieren direkt erreichbar. Eine frühere erfolgreiche Zustellung wird nach neuerem Fehler oder Vorbildungskorrektur nicht als aktueller Erfolg gezählt; die Anzeige ist keine Live-Prüfung der Schülerordner.

**Unterbrechen:** Jahrgang, Fachauswahl, bestätigte Importe, Zuordnungen und Einrichtungsstufe bleiben erhalten. Nach Neustart öffnet sich der gespeicherte Schritt. Noch nicht bestätigte Importvorschauen werden absichtlich nicht übernommen; zum Fortsetzen die Quelldatei erneut laden. Bereits übernommene Zeilen bleiben erhalten und werden über den vorhandenen Wiederholungsschutz erkannt.

**Speicherort:** Standard ist der lokale Benutzer-Datenordner `LocalApplicationData/GSM-Kurswahl/Lehrerverwaltung`. Darin verwaltet die App `workspace.json` und pro neuem Jahrgang `Abitur-<Jahr>/verwaltung.db`. Das vollständige aktive Fachangebot ist im Arbeitsstand gespeichert. Unter **Einstellungen** lässt sich ein anderes vorhandenes Verzeichnis wählen, auch ein beschreibbarer Ordner neben dem Programm oder auf einem Netzlaufwerk. Diese Auswahl wird in `location.json` im Standardordner für den nächsten Start gemerkt. Es werden dabei keine Daten verschoben oder kopiert. Netzlaufwerke (z. B. U:) sind seit Format 1.0 zugelassen; das Paket für das pädagogische Netz legt den `Arbeitsstand` im Paketordner auf U: an.

**Bestehender M3-Bestand:** Unter Einstellungen einmalig „Vorhandenen Lehrerbestand einbinden“ wählen, bisherigen Katalog und vorhandene lokale Datenbank zuordnen. Die Datenbank bleibt am bisherigen Ort; Historie und Profile bleiben erhalten. Der Assistent führt ab der Schülerliste zur Überprüfung und zum Abschluss; vorhandene Personen müssen nicht erneut importiert werden. Ein bereits registrierter Jahrgang wird nicht ersetzt.

**Jahrgang verwalten:** Zwischen vorhandenen Jahrgängen wechseln oder einen weiteren anlegen. Der aktive Jahrgang wird ausdrücklich gespeichert und nicht aus dem Kalenderjahr berechnet. Das aktuelle Fachangebot ist einsehbar und unverändert für die Schülerinstallation exportierbar. Eine erneute Fachauswahl ist nur möglich, solange für diesen Jahrgang keine Verwaltungswahlen vorliegen; danach bleibt der spätere kontrollierte Angebotsänderungsablauf erforderlich. Eine exportierte Datei überschreibt keine vorhandene Datei. In der Schülerinstallation den `catalogPath` auf genau diesen Katalog setzen, damit Angebotsversionen übereinstimmen.


**Fehler:** Ein fehlender registrierter Lehrerbestand, ein defekter oder unbekannt versionierter Arbeitsstand, gesperrte Datenbank oder unerreichbarer gemerkter Speicherort erzeugt eine sichtbare Fehlerseite. Es wird kein leerer Ersatzbestand angelegt. Daten und Einstellungen werden nicht stillschweigend repariert. Bei konkurrierender Änderung des Arbeitsstands ist ein Neustart nötig.

## Gestaltung und Verlaufsanzeige (27.10.2026)

Die Lehreroberfläche verwendet eine helle Gestaltung mit klaren Arbeitsflächen, farbig hervorgehobenen Hauptaktionen, Fachkacheln und Kennzahlenkarten. Die grafische Verlaufsleiste zeigt **Fächer auswählen → Schülerliste importieren → Dateien verteilen** und ist direkt anklickbar, um ohne zusätzliche Navigationsbuttons darunter zwischen den drei Schritten zu wechseln. Der aktuelle Schritt, erledigte Schritte und offene Zustellungen sind jeweils mit Text und Symbol gekennzeichnet; das Anklicken wechselt die Ansicht, überspringt aber keine Bestätigung. Eine verschobene oder fehlgeschlagene Verteilung wird nicht als erledigt dargestellt. Fachliche Freigaben bleiben davon getrennt. Einstellungen und Hilfe behalten den bestehenden Einrichtungsstand; die aktive Seite ist in der Navigation hervorgehoben.

Die nächste Aufgabe steht in der Übersicht vor den Kennzahlen, damit sie auch in kleinen Fenstern sichtbar bleibt. Weitere Inhalte bleiben scrollbar. Die helle Farbgestaltung gilt nur im Lehrerfenster, nicht global für das Schülerprogramm.

## Abgabetermin, Programmverteilung, abschließendes Einsammeln und Löschen (02.11.2026)

- **Abgabetermin** (Fächer auswählen, seit 22.12.2026 auch auf der Einsammelseite, jederzeit änderbar): reiner Hinweis. Er wird mit der nächsten Verteilung in die Kopie `fachangebot.json` des Wahlordners geschrieben und im Schülerprogramm angezeigt; nach dem Termin erscheint ein Hinweis, gesperrt wird nichts. Der geschützte Katalog bleibt unverändert.
- **Schülerprogramm mitverteilen** (optional, Fächer auswählen): vollständiger Pfad des veröffentlichten Schülerprogramms. Bei jeder Verteilung wird es nach `Kurswahl\Programm` kopiert; jede Datei wird mit Prüfsumme in der Lehrerdatenbank vermerkt. Daneben entsteht die Startdatei `Kurswahl\Kurswahl starten oder weiterführen.bat`, die das Programm mit `--wahlordner` auf `Kurswahl\Daten` startet; `appsettings.json` muss nicht angepasst werden. Fremde oder veränderte Dateien (auch eine veränderte Startdatei) werden nicht überschrieben (`Programm_abweichend`). **Beliefert ist nur, wer Profil, Fachangebot und Programm hat** (seit 26.12.2026): Lässt sich das Programm bei einer Person nicht kopieren (gesperrt, verändert, kein Speicherplatz), steht sie mit dem Grund unter „Nicht vollständig beliefert“ (bei veränderten Dateien auch, was im Schülerordner zu löschen ist; nie der Ordner `Daten` mit der Wahl), und die Übersicht bleibt bei Schritt 3, bis eine spätere Verteilung klappt. Lässt sich das Programm gar nicht lesen, wird nichts verteilt. Ob Programme aus Home-Ordnern starten dürfen (AppLocker/SmartScreen), ist im Schulnetz-Pilot zu prüfen.
- **Abschließend einsammeln und Schülerordner räumen** (Kurswahlen einsammeln, ausdrückliche Bestätigung): liest zuerst alle neuen Wahlen ein. Ordner von Personen ohne Wahl (seit 22.12.2026) und mit nicht fertiger Wahl (seit 26.12.2026) bleiben stehen, bis sie mit je einem eigenen Haken einbezogen werden. Hat die Beratung die Wahl selbst schon geändert, wird der Ordner geräumt. Blieb etwas liegen, z. B. wegen einer gesperrten Datei, räumt das nächste abschließende Einsammeln nach. Personen im Auslandsjahr werden nicht mitgezählt. Je Person werden danach `aktuell.json`, `aktuell.json.bak`, `profil.json` und `fachangebot.json` byte-genau archiviert (`collected_files`); erst nach bestätigter Archivierung werden sie gelöscht, außerdem leere Sperrdateien, die unveränderten eigenen Programmdateien und die unveränderte Startdatei; danach werden die leeren Ordner `Daten` und `Kurswahl` entfernt. Nicht geräumt wird bei nicht eingesammelter Wahl oder offenem Konflikt (vorher übernehmen oder verwerfen), bei nicht erreichbarem Ordner oder fehlendem Schreibrecht. Eigene Dateien der Schüler bleiben liegen und werden gemeldet. Einmal archivierte und geräumte Personen werden beim späteren automatischen Einsammeln übersprungen; nachträgliche Änderungen erfolgen ausschließlich im Lehrerprogramm.
- **Person löschen** (Personenbereich, Löschgrund und Bestätigung): entfernt die Person vollständig aus dem Lehrerbestand des Jahrgangs, einschließlich Wahlhistorie, Profile, Zustellberichte, Nachwahlvermerke, Archiv- und Programmeinträge sowie aus gespeicherten Planungsständen. Es bleibt nur ein Protokolleintrag ohne Name und Schüler-ID. Wahlordner werden nicht verändert. Zuvor erstellte Sicherungen (`.gsm-transfer`), auch die täglichen automatischen, enthalten die Person weiterhin und müssen gemäß Löschkonzept behandelt werden.

## Ordneraufbau im persönlichen Ordner (02.11.2026)

Der hinterlegte Ordner ist der vorhandene persönliche Ordner (Home) der Person. Die Verteilung legt darin selbst an:

```
<persönlicher Ordner>\Kurswahl\
├─ Kurswahl starten oder weiterführen.bat   (nur bei mitverteiltem Programm)
├─ Programm\                                (Schülerprogramm, nur bei mitverteiltem Programm)
└─ Daten\                                   (profil.json, fachangebot.json; aktuell.json schreibt das Schülerprogramm)
```

Die Schüler sehen auf oberster Ebene nur die Startdatei; Programm und Daten liegen in Unterordnern. Das Einsammeln liest `Kurswahl\Daten\aktuell.json`. Das abschließende Räumen entfernt den Ordner `Kurswahl` vollständig, sofern er danach leer ist; fremde oder veränderte Dateien bleiben samt ihrer Ordner liegen und werden gemeldet. Wird das Programm direkt aus `Kurswahl\Programm` gestartet, findet es `Kurswahl\Daten` selbst, sofern dort ein Profil liegt. Ordner oder Dateien werden nicht versteckt; die Schreibrechte im persönlichen Ordner bleiben unverändert (Schüler können die Dateien technisch ändern, das Lehrerprogramm vertraut ihnen nicht).

Bestände vor dieser Änderung (Dateien direkt im persönlichen Ordner, Programm in `Kurswahl-Programm`) werden nicht mehr gefunden oder geräumt; es gab keinen Produktivbetrieb. Ältere Programmverteilungsdatensätze bleiben lesbar.

## Schulvorgaben und eigenständiges Schülerprogramm (02.11.2026)

- **Schulvorgaben:** Die mit dem Lehrerprogramm veröffentlichte `schulvorgaben.json` (Schema `schemas/school-defaults.v1.schema.json`) enthält für das GSM `M:\Allgemein` als Grundverzeichnis (`distributionRoot`, vollständiger Pfad) und `..\StudentApp` als Ordner des Schülerprogramms (`studentProgramDirectory`, absolut oder relativ zum Lehrerprogramm). Ein im Jahrgang gespeicherter Programmordner hat Vorrang. Bei einer fehlerhaften oder unbekannt versionierten Datei meldet das Programm den Fehler und überspringt die Vorgaben. Die eingecheckte Datei liegt unter `src/GsmKurswahl.TeacherApp/schulvorgaben.json`. `scripts/Publish-Release.ps1 -Schulvorgaben <Datei>` ersetzt sie bei Bedarf. Das portable Testpaket erzeugt eigene synthetische Verteilungsvorgaben.
- **Nur eigenständiges Schülerprogramm:** Programmordner werden nur übernommen und verteilt, wenn sie die .NET-Laufzeit mitbringen (`hostfxr.dll` und `includedFrameworks` in `GsmKurswahl.StudentApp.runtimeconfig.json`). Ein frameworkabhängiger Build, z. B. `src\GsmKurswahl.StudentApp\bin\Release\net10.0`, wird mit Hinweis abgelehnt, weil Schülerrechner sonst eine .NET-Installation bräuchten. Das Release-Skript veröffentlicht das Schülerprogramm deshalb immer selbstenthaltend für Windows x64 (Ordner `StudentApp`, ca. 100 MB je Schülerordner).

## Fortschrittsanzeige bei langen Dateivorgängen (02.11.2026)

Gemeinsame Verteilung, Einzelzustellung („An Wahlordner zustellen“) und abschließendes Einsammeln mit Räumen laufen je Person im Hintergrund. Über der Statuszeile zeigen ein Fortschrittsbalken und ein Text „x von n: Name“ samt geschätzter Restzeit den Stand. Währenddessen sind Navigation und Seite gesperrt, das automatische Einsammeln pausiert und das Fenster lässt sich nicht schließen, damit nichts anderes gleichzeitig auf den Lehrerbestand zugreift. Läuft gerade ein automatisches Einsammeln, wird der Start mit Hinweis abgelehnt. Das Schülerprogramm (ca. 100 MB) wird je Lauf nur einmal eingelesen und geprüft; die Dauer bestimmt danach vor allem das Kopieren ins Netz (Größenordnung: ein Jahrgang mit 85 Personen ≈ 8,5 GB). Das minütliche automatische Einsammeln liest nur kleine Dateien und zeigt keinen Balken.

## Religion/Ethik-Wechsel und Feststellungsprüfungen (10.11.2026)

Im Schülerbestand bietet der Prüfstand-Filter zusätzlich „Religion/Ethik: Wechsel“ (anderes Fach als in Klasse 10 belegt) und „Feststellungsprüfung nötig“ (gewechseltes Fach ist mündlich geplant, Prüfungsfreigabe im Bestand noch unbekannt). Die Spalte „Hinweise“ nennt den Fall je Person. Die Schaltfläche „Liste Religion/Ethik-Wechsel und Feststellungsprüfungen (XLSX) …“ exportiert Name, Klasse, Schüler-ID, Fach in Klasse 10, Belegung, mündliche Planung und Feststellungsprüfung ja/nein. Grundlage sind ausschließlich Lehrerbestand und aktive Wahl; die Liste ist eine Planungshilfe, keine Zulassung. Enthält Angaben zum Religionsunterricht: nur intern verwenden.

## Wahlergebnisse mit Prüfstand (10.11.2026)

Die Tabelle „Wahlergebnisse“ zeigt zusätzlich die mündliche Planung und den Prüfstand je Person (farbig; „· Nachwahl“, „· FP ETH“ für eine nötige Feststellungsprüfung). Der Mauszeiger auf dem Prüfstand zeigt alle Hinweise im Klartext. Neben der Suche filtert eine Auswahlliste nach Regelverletzung, fachlich zu klären, formal gültig, Nachwahl offen und Feststellungsprüfung nötig; die Kopfzeile nennt die Anzahl je Prüfstand.

## Kurswahlen im Lehrerprogramm (Nutzerauftrag 11.11.2026)

Nach dem abschließenden Einsammeln gibt es keine externe Wahl mehr; alles läuft im Lehrerprogramm. Die Seite **Kurswahlen** (bisher „Wahlergebnisse“) ist dafür der zentrale Ort.

- **Liste und Filter:** alle Personen des Jahrgangs, auch ohne Wahl. Filter kombinierbar: Suche, bisherige Klasse (aus den Stammdaten), Prüfstand (ohne Wahl, unvollständige Kurswahl, Regelverletzung, fachlich zu klären, formal gültig, Nachwahl offen, Feststellungsprüfung nötig), Kurs und Halbjahr. „Unvollständig“ bedeutet: keine Wahl, fehlende Pflichtbelegung/Kurszahl oder keine zwei mündlichen Fächer geplant.
- **Einzelne Wahl:** Name anklicken. Rechts erscheint die Wahl als Halbjahresraster (Leistungsfächer; Basis-, Wahl- und Seminarkurse), darüber Kurszahl, Wochenstunden und die Warnungen in zwei Stufen: **rot** = Regelverletzung, **gelb** = Besonderheit, die die Beratung klärt. Kurse per Haken je Halbjahr ändern, mit ✕ entfernen, über „Kurs hinzufügen“ ergänzen; ein Leistungsfach ersetzt das gleichnamige Basisfach. Das Programm verhindert keine Eingabe; eine Wahl mit roter Warnung wird nur nach ausdrücklichem „Trotz Regelverletzung speichern“ gespeichert. Speichern verlangt eine Begründung und legt einen neuen Stand an; die Schülerwahl bleibt in der Historie.
- **Nachwahl:** Personen mit offener Nachwahl über den Filter anzeigen, Nachwahlbögen für alle in einer PDF drucken (auch für angezeigte Personen mit Regelverletzung), die Nachwahl direkt eintragen. Auf jedem Bogen stehen alle gestrichenen Kurse, auf die noch nicht reagiert wurde, auch nach mehreren Streichungen und Zwischenständen. Einen Bogen bekommt auch, wer einen Kurs verloren hat, ohne nachwählen zu müssen; so erfährt die Person davon. Dieselben Bögen gibt es als Word-Datei. Beim Speichern ohne Regelverletzung wird die Nachwahl abgeschlossen (abwählbar). Abschluss ist jetzt ohne Regelverletzung möglich; gelbe Hinweise blockieren nicht mehr.
- **Kurs kommt nicht zustande:** In der Kursplanung steht neben jeder Wahlzahl eines streichbaren Kurses ein ✕. Es zeigt die Betroffenen und die Folge je Person; nach Bestätigung wird der Kurs bei allen entfernt und das Angebot gesperrt. Vorher sichert das Programm automatisch einen Planungsstand „Vor Streichung …“, über den sich das Angebot unter „Gespeicherte Stände“ wiederherstellen lässt. Der bisherige Weg über „Angebot ändern“ (Simulation, mehrere Angebote, Szenarien) bleibt.
- **Drucken:** „Übersicht (PDF)“ (eine Zeile je angezeigter Person), „Kontrollbögen (PDF)“ (eine Seite je Person, ohne Unterschriftenzeile; die endgültige Bestätigung erfolgt auf dem ASV-Formular), „Kurslisten (PDF)“ (gewählter Kurs/Halbjahr oder alle Kurse, je Kurs eine Seite), „Nachwahlbögen (PDF)“. Gedruckt wird immer die aktuell gefilterte Gruppe; die PDF öffnet sich zum Drucken. Die Dateien enthalten personenbezogene Daten.
- **Offene Bearbeitung:** Geht während der Bearbeitung eine neue Schülerwahl derselben Person ein, bleibt die Eingabe stehen und ein Hinweis erscheint. „Verwerfen“ zeigt den neuen Stand. Eine angefangene Klärung („Was wurde geklärt?“) bleibt auch dann erhalten, wenn die Seite neu gezeichnet wird.
- **Einsammeln:** Bis zum abschließenden Einsammeln liest das Programm die Schülerordner weiter automatisch (Zwischenstand jederzeit sichtbar). Für abschließend eingesammelte Personen (Dateien im Lehrerbestand archiviert) werden die Ordner nicht mehr gelesen.
- **Rückwechsel ins Verwaltungsnetz (`.gsm-transfer`):** Beim Öffnen einer Transportdatei in einer geöffneten Arbeitsmappe wird der betroffene Abiturjahrgang direkt in diese Arbeitsmappe übernommen (`WorkspaceTransfer.ImportInto`). Übrige Jahrgänge bleiben unverändert erhalten; ist der Jahrgang bereits vorhanden, legt das Programm vor dem Ersetzen automatisch eine `.gsm-transfer`-Sicherung im Unterordner `Sicherungen` ab. Nur ohne bestehende Arbeitsmappe (oder bei lokal geöffneten Transportpaketen im pädagogischen Netz) wird ein eigener lokaler Arbeitsordner angelegt.

## Ablauf erklärt sich im Programm (Nutzerauftrag 22.12.2026)

Der Ablauf soll ohne gesonderte Dokumentation verständlich sein. Die Hinweise stehen deshalb im Lehrerprogramm; diese Datei beschreibt nur, wo.

- **Übersicht:** „Als Nächstes · Schritt x von 8“ nennt genau eine Aufgabe mit Knopf (`TeacherWorkflow.Next`), dazu den Abgabetermin. Darunter steht der ganze Ablauf aufklappbar mit Netzangabe, erledigten Schritten und „Sie sind hier“.
- **Menü während der Einrichtung (23.12.2026):** Übersicht, Kurswahlen bearbeiten, Kursplanung und ASV-Abgleich stehen von Anfang an grau im Menü. Ein Satz darunter nennt, wann sie sich öffnen: nach dem Verteilen aller Schülerdateien oder über „Später verteilen · Übersicht öffnen“. Dieser Knopf steht in Schritt 3 neben der Netzauswahl, unabhängig vom gewählten Netz. **Kurswahlen bearbeiten** öffnet sich schon, sobald Schüler importiert sind, damit sich Wahlen von Auslandsschülern früh eintragen lassen. Die Kacheln für Schritt 4 und 5 öffnen sich erst nach der ersten Verteilung.
- **Eine Quelle für den Stand:** „Als Nächstes“, der Ablauf auf der Übersicht und die fünf Kacheln rechnen seit 26.12.2026 mit demselben Schritt und widersprechen sich nicht mehr. Bis zum Abgabetermin gilt die Wahl als offen, auch wenn schon alle gespeichert haben; ändert sich dann etwas (Vorbildung, Termin, Angebot), fordert die Übersicht zum erneuten Verteilen auf.
- **Verwaltungsnetz:** Sind die Schülerordner nicht erreichbar, meldet das Programm das einmal auf der Einsammelseite statt jede Minute als Warnung. Es schlägt dort weder Verteilen noch Einsammeln noch Räumen vor. Mit einem Zwischenstand rät es, hier noch nichts zu ändern.
- **Jede Seite:** oben „So geht’s · Schritt x von 8“ zum Aufklappen. Ob es offen ist, merkt sich das Programm bis zum Schließen. Die Schritte selbst stehen einmal in `TeacherGuide.cs` und erscheinen gleichlautend in Übersicht, Seiten und Hilfe.
- **Verteilen:** Zuerst wählen, in welchem Netz man gerade arbeitet; danach erscheint nur der passende Teil. Dort liegt auch das **Merkblatt für Schüler** (eine Seite PDF: Ordner, Startdatei, Termin, Begriffe).
- **Einsammeln:** Die Karte **Stand der Wahlen** zeigt je Klasse fertig, noch nicht fertig und fehlend und führt zu den Personen. „Fertig“ heißt: Es fehlt nichts und keine Regel ist verletzt. Dieselbe Bedeutung hat das Schild im Schülerprogramm („Gespeichert · wird von der Oberstufenberatung eingesammelt“, sonst „Gespeichert · noch nicht fertig“). Solange jemand nicht fertig ist, meldet das Programm nicht „Alle Kurswahlen sind da“. Sie aktualisiert sich mit dem minütlichen Einlesen, also auch im pädagogischen Netz. Vor dem Abgabetermin schlägt das Programm kein Räumen vor.
- **Termin verlängern:** neues Datum wählen, dann „Erneut verteilen“. Angefangene Wahlen bleiben erhalten; bereits abschließend eingesammelte Personen und Auslandsschüler werden dabei ausgelassen, damit kein geräumter Ordner ohne seine Wahl neu entsteht.
- **Zwischenstand mitnehmen:** Die Transportdatei lässt sich jederzeit speichern und im Verwaltungsnetz öffnen. Sie ersetzt dort den Jahrgang (mit automatischer Sicherung). Solange die Wahl läuft, im Verwaltungsnetz deshalb nichts ändern.

## Automatische Sicherungen (Nutzerauftrag 23.12.2026)

Das Programm sichert den Jahrgang von selbst unter `Sicherungen` im Verwaltungsverzeichnis (`TransferBackups`):

- **Täglich:** einmal an jedem Tag, an dem der Jahrgang geöffnet ist, meist direkt beim ersten Öffnen. Bleibt das Programm über Nacht offen, prüft es alle 30 Minuten, ob die Sicherung des neuen Tages fehlt. Ein Bestand ohne Personen wird nicht gesichert. Am ersten Tag entsteht die Sicherung innerhalb einer Minute nach dem Import, spätestens beim Schließen.
- **Vor dem Ersetzen:** bevor eine Transportdatei oder eine ältere Sicherung den Jahrgang ersetzt.

Jede Sicherung wird vor dem Ablegen geprüft (Prüfsumme und SQLite-Integritätsprüfung). Ein beschädigter Bestand wird nie als Sicherung gespeichert, sondern gemeldet. Klappt die Sicherung nicht, öffnet sich der Jahrgang trotzdem; Übersicht und Einstellungen zeigen den Grund und **Erneut sichern**.

**Zurückholen:** Unter **Einstellungen → Netzwechsel & Sicherung → Früheren Stand … zurückholen** stehen alle automatischen Sicherungen des Jahrgangs mit Datum. **Ansehen …** zeigt zuerst, was durch das Zurückholen verloren ginge. Ist `verwaltung.db` beschädigt oder weg, bietet das Programm beim Öffnen die letzte lesbare Sicherung an. Die beschädigte Datei bleibt als `Abitur-<Jahr>-beschaedigt-<Zeit>-<Kennung>.db` unter `Sicherungen` liegen; auch ein übrig gebliebenes SQLite-Journal wandert dorthin, damit es nicht auf die zurückgeholte Datenbank angewendet wird. Ist der Bestand nur gesperrt, nicht erreichbar oder neuer als das Programm, wird nichts angeboten.

**Grenze:** Verloren gehen kann, was seit der letzten Sicherung geändert wurde, also höchstens die Arbeit seit der Sicherung dieses Tages. Die Sicherungen liegen auf demselben Laufwerk wie der Bestand. Gegen den Ausfall des Laufwerks hilft nur eine Kopie an einem anderen Ort („Jahrgang sichern …“) oder die Serversicherung der Schule.

Beim ersten Öffnen am Tag dünnt das Programm die Sicherungen aus:

- Alle Sicherungen der letzten 30 Tage bleiben, danach je Abiturjahrgang und Monat nur die letzte.
- Gelöscht wird erst, wenn der aktuelle Bestand geöffnet ist und die verbleibende Sicherung des Monats nachweislich lesbar ist. Ist keine lesbar, bleibt alles liegen.
- Eine Sicherung bleibt immer, wenn sie etwas enthält, das im aktuellen Bestand fehlt (z. B. nach dem versehentlichen Übernehmen einer alten Datei). Bewusst gelöschte Personen zählen dabei nicht.
- Betroffen sind nur Dateien mit dem automatischen Namen `Abitur-<Jahr>-taeglich-<Zeit>-<Kennung>.gsm-transfer` oder `Abitur-<Jahr>-vor-Netzwechsel-<Zeit>-<Kennung>.gsm-transfer`. „Jahrgang sichern“ und andere selbst gespeicherte Dateien bleiben unberührt.
- Anzahl und Größe stehen unter **Einstellungen → Netzwechsel & Sicherung**. Gemessen mit 80 synthetischen Personen: rund 0,15 MB je Sicherung.

## Gelbe Hinweise als geklärt markieren (Nutzerauftrag 23.12.2026)

Unter **Kurswahlen bearbeiten** steht bei jedem gelben Hinweis einer Person, wie er sich erledigen lässt:

- **Fehlende Angabe eintragen →** Der Hinweis besteht nur, weil etwas über die Person unbekannt ist (Sprachen, Informatik, Religion/Ethik in Klasse 10, Halbjahre einer dauerhaften Sportbefreiung). Er verschwindet, sobald die Angabe eingetragen ist. Abhaken geht hier nicht: Unbekannt bleibt unbekannt.
- **Als geklärt markieren …** Für besprochene Sonderfälle, z. B. Sportersatz, Wochenstunden, Wechsel von Religion und Ethik. Eine kurze Begründung ist Pflicht. Der Hinweis zählt dann nicht mehr als offen und steht mit Datum, Bearbeiter und Begründung unter „Geklärte Hinweise“. Dort lässt er sich wieder öffnen.

Eine Klärung gilt genau für den gespeicherten Stand. Ändern sich Wahl oder Vorbildung, geht der Hinweis wieder auf. Regelverletzungen lassen sich nicht abhaken. Übersicht, Filter und Kontrollbogen zählen nur noch offene Hinweise; der Filter „Mit geklärten Hinweisen“ zeigt die übrigen. Die Prüfregeln selbst sind unverändert, das Schülerprogramm ist nicht betroffen.

## Bestätigte Abgänger (26.12.2026)

Wer den Status „Bestätigt“ hat, zählt nirgends mehr mit: keine Schülerdateien, keine Erinnerung an eine fehlende Wahl, keine Nachwahl und kein Bogen, keine Kursliste, keine Zahl auf der Übersicht. Die Übersicht nennt die Anzahl daneben („dazu 1 bestätigter Abgänger“), Kurslisten vermerken, wie viele nicht aufgeführt sind. Hat jemand davon noch gewählt, wird die Wahl eingelesen und aufbewahrt; die Meldung nennt das („60 neue Wahlen, davon 3 von bestätigten Abgängern“). Beim abschließenden Einsammeln wird der Ordner mitgeräumt; ist er mit dem Konto schon gelöscht, stört das nicht.

Gespeichert bleibt alles. Die Person steht weiter in **Kurswahlen bearbeiten**; wird der Status zurückgenommen, zählt sie wieder, auch eine offene Nachwahl ist dann wieder da. Eine Kursstreichung gilt auch für Abgänger, nur ohne Aufforderung zur Nachwahl. Voraussichtliche Abgänger zählen überall normal; nur die Kursplanung kann sie ausblenden.

## Schutz vor Datenverlust (Prüfung vom 23.12.2026)

- **Eingetipptes verschwindet nicht ohne Nachfrage (26.12.2026):** Personendetails, Auslandsschüler-Karten, Kurswahlraster und angefangene Klärungen fragen vor jedem Verlassen der Seite, vor dem Wechsel der Person und vor dem Schließen. Meist lässt sich direkt in der Frage speichern. Ein Test klickt auf jeder dieser Seiten jeden Knopf und jede Kachel an (`UnsavedInputTests`).
- **Ältere Transportdatei:** Vor dem Ersetzen vergleicht das Programm beide Stände. Fehlen in der Datei Änderungen des jetzigen Bestands, erscheint eine rote Warnung mit Anzahl und Datum; übernommen wird erst nach einem eigenen Haken.
- **Neue Dateien nach dem Räumen:** Wer nach dem abschließenden Einsammeln einzeln neue Dateien bekommt, zählt wieder als wählend. Liegt in einem geräumten Ordner doch noch eine geänderte Wahl, erscheint sie als Konflikt zur Entscheidung und wird nicht mehr übergangen.
- **Fehlende Wahldatei:** Bricht das Netz genau beim Ersetzen der Wahldatei ab, bringt das Schülerprogramm den Vorgang zu Ende. Ist nur noch die Sicherung `aktuell.json.bak` da, lädt es diese mit Hinweis. Auch das Lehrerprogramm liest sie und meldet die Person. Ein Ordner wird nicht geräumt, solange diese Sicherung nicht im Bestand ist.
- **Austausch von Dateien:** Lehrer- und Schülerprogramm kopieren den alten Stand nach `.bak` und benennen die fertig geschriebene neue Datei in einem Schritt um. Bis 1.0.33 nutzten sie das Windows-Verfahren mit zwei Schritten; ein Abbruch genau dazwischen ließ die Datei ganz fehlen. Hält ein anderes Programm die Datei gerade offen, z. B. ein Virenscanner, lehnt Windows das Umbenennen ab. Nach kurzen Wiederholungen (zusammen höchstens eine Drittelsekunde) nutzt das Programm dann wieder das frühere Verfahren; 1.0.34 lehnte das Speichern in diesem Fall ab.
- **Beschädigter oder fehlender Bestand:** Das Programm bietet beim Öffnen die letzte automatische Sicherung an (siehe „Automatische Sicherungen“).
- **Fehlende Jahrgangsverwaltung:** Fehlt `workspace.json`, obwohl daneben Datenbank oder Sicherung liegen, bietet das Programm die Wiederherstellung an statt eines leeren Neuanfangs.
