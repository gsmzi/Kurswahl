# Offene Punkte / keine Freigabe

- Nutzerentscheidung 11.11.2026: Das bestätigte Religion/Ethik-Fach in Klasse 10 bestimmt die angebotene Religion (ER nur ER, KR nur KR, ETH keine Religion); Ethik bleibt wählbar. Eine separate Konfession wird nicht erfasst. Dies präzisiert die älteren Aussagen zur freien Religionswahl bei Wechsel. Ergänzende Nutzerentscheidung: Bei unbekannten oder ungeprüften Angaben bleiben ER/KR/ETH vorläufig wählbar, mit Klärhinweis und `needs_review` für gewählte Religion. Lehrerstammdaten und individuelles Profil sollen durch die Beratung vervollständigt beziehungsweise korrigiert und neu verteilt werden. Belegungs-/Prüfungsfreigaben umgehen die Einschränkung bei bestätigtem Fach nicht.

- Vollständiger jahrgangsbezogener GSM-Katalog einschließlich aller LF, W, Sport, NwT und Kooperationen fehlt. Das Sample ist ausdrücklich ein synthetisches Demoangebot; geplante, unbestätigte Optionen bleiben gesperrt.
- Abiturjahrgang 2029 ist ein Demowert. G8/G9, Wahlzeitraum und rechtsgültiger Regelstand sind schulisch zu bestätigen.
- Die in Abschnitt 19 genannten AGVO-/KOE-/Leitfaden-PDFs und die Prozessbeschreibung liegen nicht im Arbeitsverzeichnis. M1 implementiert ausschließlich technische Prüfungen und ausdrücklich spezifizierte Angebotsgrenzen, keine rechtliche Vollvalidierung.
- Individuelle signierte Profile, vertrauenswürdige Schlüssel, schulische Konto-/Home-Zuordnung und Domänenvertrauen fehlen. In M1 immer `needs_review`, eingeschränkte Angebote nicht sicher freigeben. Signaturprüfung M2; Erzeugung/Verteilung M3.
- Italienisch: Sprachbeginn am GSM ist Klasse 8 (Nutzer, 26.12.2026). Ausnahmen, z. B. bei späterem Einstieg, klärt die Oberstufenberatung im Einzelfall.
- Religion/Ethik, Sportersatz und genehmigungsbedürftige Ausnahmen erst nach Quellenprüfung vollständig umsetzen. Kein pauschales BF-Ethik-Verbot wegen fehlender Vorbildung.
- Exakte Home-/Import-/Profilpfade, Rechte und schreibberechtigter Verwaltungsarbeitsplatz fehlen. Keine Laufwerksbuchstaben annehmen.
- Importspalten und anonymisiertes ASV-Muster fehlen. Vorschau und Mapping in M3/M5; keine angenommenen ASV-Feldnamen.
- Schlüsselverwahrung/-rotation, Lehrerberechtigungen, Aufbewahrung, Löschung, Backup, Kontrollbogen/Unterschrift und Nachwahlfristen vor Echtdatenbetrieb klären.
- SMB-Atomizität, Stromausfallverhalten, AppLocker/SmartScreen und Start aus Freigabe müssen im Schulnetzpilot geprüft werden. Lokale Tests ersetzen diesen Pilot nicht.
- Selbstenthaltender Windows-Publish lokal durch fehlende/online nicht abrufbare .NET-10.0.11-Runtimepakete blockiert. Frameworkabhängige Ausgabe benötigt .NET 10. Standalone-Erstellung und Test auf einem Rechner ohne SDK vor Verteilung nachholen.

## Wahlassistent – Grenzen der Vorplanung (25.10.2026)

- Fünf Schritte gemäß Nutzerwunsch (26.10.2026): LF, mündliche Planung, Pflichtbereiche als Einzelfragen, weitere Kurse, Überblick. Die mündlichen Fächer sind ausdrücklich unverbindliche Planungsangaben.
- Englisch ist die einzige bekannte fortgeführte Fremdsprache des Demoangebots. Weitere Sprachen, NwT und persönliche Alternativen erfordern bestätigte Fach-/Laufbahnkonfiguration in M2.
- Kunst/Musik, Religion/Ethik und Naturwissenschafts-Alternativen werden nicht willkürlich automatisch entschieden; sie erscheinen als offene Wahlen. Sport wird vorläufig ergänzt, Befreiung und Ersatz bleiben needs_review.
- Nach LF-/Prüfungswechsel bleiben zusätzliche vorhandene Kurse erhalten und können bewusst abgewählt werden. Fehlende oder mehrdeutige Pflichtangebote werden gemeldet.
- Wahl-Schema v2 speichert plannedOralSubjects. v1 wird ohne Migration abgewiesen und vor Überschreiben geschützt; eine explizite Migration ist nicht implementiert.

## Geführte Oberfläche (26.10.2026)

- Pflichtenheft §7 nennt für nicht wählbare Fächer „vorzugsweise ausgegraut mit verständlicher Begründung“. Auf Nutzerwunsch stehen sie jetzt mit Begründung in einer eingeklappten Liste je Schritt statt ausgegraut zwischen den Optionen. Mit der Oberstufenberatung bestätigen.
- Bei Fragen mit genau einer Antwort ersetzt eine neue Antwort die vorherige, außer diese ist durch Prüfungsplanung oder Pflicht gesetzt. Wer zusätzlich Kunst und Musik belegen möchte, ergänzt das zweite Fach in „Weitere Kurse“.
- Offene Pflichtbereiche blockieren den Weiter-Schritt nicht, damit fehlende Angebote nicht festsetzen; sie bleiben sichtbar. Ob vor einer späteren Abgabe blockiert werden soll, entscheidet M2.
- Reihenfolge und Formulierung der Fragen sind ein Entwurf und mit der Beratungspraxis abzustimmen. Kein Sicht-, DPI- oder Screenreader-Test auf Schulgeräten.
- Voraussetzungsanzeige: In M1 zeigt sie mangels signiertem Profil überall „ungeprüft“. Selbstangaben der Schüler sind bewusst nicht vorgesehen (Pflichtenheft §5). Darstellung von Profilrevision/-stand, `profile_invalid` und Identitätsabweichung folgt mit der Profilprüfung in M2.
- Zweite Fremdsprache statt zweiter Naturwissenschaft (Pflichtenheft §6 Nr.4): in M2 die Frage `PLAN-AREA-SCIENCE` aufteilen in „eine Naturwissenschaft“ und „zweite Naturwissenschaft oder zweite fortgeführte Fremdsprache“, mit Sprachkennzeichnung im Katalog und Freigabe über das Profil.

## Aktualisierung M2 / Nutzerentscheidungen 26.10.2026

Die obigen M1-Einträge sind historisch. Neu entschieden/umgesetzt:

- Erster tatsächlicher Einsatzjahrgang: **2029**. Jahrgang soll im Lehrerprogramm einstellbar sein; Dialog folgt M3, Datenmodell/Katalog sind bereits jahrgangsbezogen.
- LF-Angebote vor Verteilung im Lehrerprogramm auswählbar (M3). Standard laut Nutzer: alle im vorhandenen Katalog LF-fähigen Pflichtfächer angeboten, außer Religion, Ethik, INF, Italienisch. G, BK, MU ergänzt; GK/GEO/W/SP aktiviert. Persönliche Einschränkungen bleiben wirksam. Weitere Fremdsprachen/NwT/Kooperationen sind noch nicht spezifiziert und wurden nicht erfunden.
- Profilprüfung ist implementiert, einschließlich Windows-SID und separater öffentlicher Vertrauenskonfiguration; Signierung/Verteilung bleibt M3. Reale Domänen-/Home-Zuordnung und Installation mit geprüften ACLs fehlen weiterhin. Profiländerungen werden beim Neustart geprüft, kein Live-Reload.
- Fachregeln prüfen die ausdrücklich beschriebenen Belegungsbedingungen, mögliche Prüfungsfächer und eine vorläufige Pflichtanrechnung. Aktuelle AGVO-Volltexte, interne KOE und Freigabe für 2029 müssen noch abgeglichen werden. M2 ist damit **noch nicht fachlich abnahmefähig**; keine Behauptung vollständiger rechtlicher Validierung.
- Religion/Ethik: minimierte signierte administrative Belegungs-/Prüfungsbestätigungen modelliert. Vollständige Ableitung aus Konfession, Halbjahreswechsel und Feststellungsprüfung benötigt belastbare KOE-Fundstellen. Keine erfundenen Sonderregeln; offene Fälle bleiben needs_review.
- Sport: Befreiungshalbjahre und dauerhafte Befreiung getrennt; zusätzliche Ersatzkurse unabhängig von 42 und ohne SIA geprüft. Administrative Zuordnung/Umfang und Sondergenehmigung weiterhin prüfen. Einzelhalbjahre als Sportersatz sind bei der Kurswahl ausgeschlossen (Nutzerfestlegung 29.10.2026, siehe unten).
- Zweite bestätigte fortgeführte Sprache wird als Alternative berücksichtigt. Englische Laufbahn bleibt Annahme des synthetischen Demoangebots; für Produktivbetrieb alle individuellen Sprachlaufbahnen verbindlich importieren und prüfen.
- Prüfungsoptionen enthalten keine automatische BLL-/SIA-Ersetzung. Eine vollständige fachliche BLL-Entscheidung und jahrgangsbezogen bestätigte 40-Kurs-Anrechnung bleiben offen. Zwei mündliche Prüfungsfächer müssen in Schritt 2 geplant werden (Option zum Zurückstellen auf Nutzerwunsch entfernt).
- Kontrollbogen als druckbares, offline erzeugtes HTML implementiert; PDF über Browserdruck. Keine native PDF-Erzeugung, kein getesteter Druckertreiber/Schulbogen und keine Unterschriftenfreigabe.
- Endwahlfenster/Unterrichtsende sind noch nicht konfiguriert; verbindliche Abgabe bleibt gesperrt. Alte Angebots-/Regelversionen werden geschützt abgewiesen; eine explizite Migration bestehender M1-Entwürfe ist noch nicht vorhanden.

## PDF und Sprachauswahl – aktueller Stand (26.10.2026)

Nutzerkorrektur ersetzt den zuvor dokumentierten HTML-/Browserdruck vollständig: nur direkter PDF-Export, keine Druckfunktion, kein HTML-Export. PDF-Renderer in ImportExport; PDF-Bytes werden vor dem Öffnen der Zieldatei erzeugt. Zielendung .pdf zwingend, Wahl-/Profildateien geschützt. Mehrseitiges A4 mit automatischem Umbruch und eingebetteten Schriften; Beispiel mit langen Bezeichnungen/18 Prüfhinweisen gerendert und geprüft.

Französisch und Latein als reguläre zweite Fremdsprachen vom Nutzer bestätigt; beide nach der gewünschten LF-Standardauswahl als LF/BF aufgenommen. Kataloginhalt `demo-2029-v3`, Regelstand `m2-2`. Wahlschema bleibt v2, Katalogschema v1. Alte Versionen werden weiterhin nicht stillschweigend migriert/überschrieben.

Die erste Fremdsprache wird ausdrücklich als Pflichtentscheidung angeboten, wenn kein passendes LF gewählt ist. Keine automatische Festlegung auf Englisch. Erste Naturwissenschaft separat (BIO/CH/PH); danach immer zweite Sprache oder zweite NW einschließlich berechtigtem INF. Italienisch bleibt von administrativer Profil- und Sprachlaufbahnbestätigung abhängig. Dies ersetzt die historisch beschriebene, zu enge Zwei-NW-Frage.

## Abgleich mit AGVO (Stand 04.02.2025) und KOE 2026 (Stand 05.02.2026) am 26.10.2026

- `docs/Rechtsgrundlage AGVO BW GymAbiPrV_BW_2018.pdf` liegt im Repository vor; zudem wurden AOE 2025 und `docs/Kursstufenorganisationserlasse (KOE) 2026_KOE_05.02.2026.pdf` (RP Stuttgart, Stand 05.02.2026) lokal fachlich ausgewertet. Gemäß Pflichtenheft § 19 („nur intern entsprechend schulischem Berechtigungskreis nutzen“) und dem Vermerk auf dem KOE-Deckblatt („ausschließlich für die Hand der Schulleitung und der Oberstufenberatung“) ist die KOE-PDF in `.gitignore` vom öffentlichen Git-Repository ausgeschlossen; die geprüften Regeln sind in `docs/RECHTSQUELLEN.md` mit exakten Kapiteln hinterlegt.
- **Sportersatz (KOE 2026 Kap. 3.4 S. 7):** Jeder zusätzliche Kurs in anderen Basisfächern aus Pflicht- oder Wahlbereich (`Bf` oder `Elective`) ersetzt befreite Sport-Halbjahre; entscheidend sind mindestens 42 Halbjahreskurse ohne SIA sowie die entsprechende Anzahl zusätzlicher Kurse. Einzelhalbjahre sind im Umfang der befreiten Sport-Halbjahre als Sportersatz zulässig. Bei teilweiser oder dauerhafter Sportbefreiung ist Sport weder als LF noch als mündliches Prüfungsfach (AGVO § 21 Abs. 2 Nr. 6) wählbar.
- **Religion/Ethik (AGVO § 21 Abs. 2 Nr. 4–5, KOE 2026 Kap. 3.3 S. 6 & Kap. 8.6.3 S. 35):** Ohne explizite Ausnahmebestätigung ist nur das in Klasse 10 besuchte Fach (`ReligionEthicsGrade10`) als mündliches Prüfungsfach wählbar. Bei einem Wechsel der Belegung gegenüber Klasse 10 oder bei abweichender Prüfungsplanung wird explizit auf die erforderliche Überprüfung/Feststellungsprüfung zu Beginn von HJ 1 hingewiesen (bzw. auf den Ausschluss der mündlichen Prüfung bei Abmeldung Rel -> Ethik in der Kursstufe).
- **Offen für spätere Meilensteine / Produktivbetrieb:** Formelle Bestätigung des Rechtsstands für den Abiturjahrgang 2029 (`M2-RELEASE`), Stundenzahl/Sprachlaufbahn Italienisch, Endwahltermin (§ 14 AGVO), Lehrer-Import/Profilsignierung (M3), Kursplanung (M4) und ASV-Musterdatei/Schulnetzpilot (M5).

## M3 / aktueller technischer Stand 27.10.2026

M3 technisch implementiert: Tabellenimport mit Vorschau/Einzelbestätigung und Wiederholungsschutz, Konto-/SID-/Home-Zuordnung, SQLite-Einzelwriter, append-only Stammdaten/Wahlrevisionen/Wiederherstellung, aktuelle lehrerseitige Prüfung, Nachwahl/Filter, Zertifikatssignierung, Einzel-/Sammelverteilung und Fehlerbericht, Jahrgang/LF-Auswahl für neue Angebotsversionen. Historische Hinweise „folgt M3“ oben sind damit ersetzt. Bedienung und genaue Grenzen: LEHRERVERWALTUNG.md.

Offen bleiben: Echtdatenfreigabe, echte schulische Kontozuordnung und ACL-Prüfung, Zertifikatbereitstellung und Schlüsselrotation/-backup, native Zertifikats- und Schulnetztests, Rechtsfreigabe 2029/Endwahlzeitraum, produktive Nachwahlabschlussfreigabe, Aufbewahrungs-/Löschkonzept, DPI/Screenreader/Schulgerätetest. Weiterhin nur synthetische demo-IDs; keine technische Authentifizierung aus der Bearbeiterkennung. XLSX bewusst auf ein Blatt ohne Formeln begrenzt; Tabellarische Sammelbestätigung; Fehlerzeilen ausgeschlossen. Allgemeiner Tabellenimport ist kein ASV-Adapter. M4/M5 nicht umgesetzt.

## Jahrgangsbezogener Betrieb (Nutzerentscheidung 27.10.2026)

Automatisches Öffnen des ausdrücklich aktiven Jahrgangs und fortsetzbare Einrichtung sind umgesetzt. Standard ist ein lokaler beschreibbarer Benutzer-Datenordner; ein anderer lokaler Ordner (auch neben dem Programm) kann ausdrücklich gewählt und gemerkt werden. Bestehende Verwaltungsdateien werden nur bewusst eingebunden. Bestätigte Importzeilen und Einrichtungsstufe bleiben erhalten; unbestätigte Importvorschauen werden nach Neustart erneut aus der Quelle geladen. Die Aufgabenübersicht verwendet gespeicherte Zustellberichte, keine laufende Prüfung der Schülerordner. Bestehende fachliche Freigabe-/Netzpilot-Grenzen gelten unverändert.

## Vereinfachter Verwaltungsablauf (27.10.2026)

Nutzerauftrag ersetzt die Einzelbestätigung durch vorausgewählte Sammelübernahme und erlaubt automatisches Einsammeln konfliktfreier Schülerwahlen bei geöffneter App. Konto-/SID-Vertrauensanker und einmalige Zertifikats-/Katalogbereitstellung bleiben erforderlich. Ordnernamen allein bestätigen keine Windows-Identität. Kein Hintergrunddienst bei geschlossener Anwendung; native Netz-/Zertifikatprüfung weiterhin offen.

## M3 Review-Korrekturen, Verzicht auf Zertifikats-/SID-Pflicht und Direkt-Navigation in der Verlaufsleiste (27.10.2026)

- **Verzicht auf Zertifikats- und SID-Pflicht (Nutzerentscheidung 27.10.2026):** `profil.json` wird direkt ohne Zertifikatssignatur (`profil.sig`), ohne Windows-Zertifikatsspeicher und ohne Windows-SID-Pflicht erstellt, verteilt und vom Schülerprogramm gelesen. Auch `username` ist beim Tabellenimport optional. Die verbindliche Prüfung findet im Lehrerprogramm (und vor der ASV-Eingabe) ausschließlich gegen den geschützten Lehrerbestand (`verwaltung.db`) statt.
- Persönliche Voraussetzungen (`PriorEducation`) und Abgangsstatus (`DepartureStatus`) sind im Personenbereich (`ShowStudent`) direkt bearbeitbar; relative Schülerordner bleiben beim Speichern unbestätigter Zuordnungen erhalten.
- Die drei Schrittkarten der Verlaufsleiste (`Fächer auswählen`, `Schülerliste importieren`, `Dateien verteilen`) sind direkt anklickbar; die redundanten Sprungbuttons darunter wurden entfernt.
- Offene Rückfrage mit dem Nutzer: Phasenmodell beim Einsammeln vs. Lehrerbearbeitung (Schüler-Wahlphase übernimmt automatisch neuere Schülerstände; ab Lehrer-Bearbeitungsphase ist der Lehrerbestand verbindlich).

### M4-Erprobung

- Zielgruppengröße 24 ist ein änderbarer Demo-Planungsparameter, keine rechtliche oder schulorganisatorische Festlegung. Keine tatsächlichen Parallelgruppen oder automatischen Schienen.
- Wiederherstellung eines Planungsangebots stellt dessen Status wieder her; entfernte Schülerwünsche werden über die vorhandene individuelle Historie bewusst übernommen. Keine automatische Vollbestandsrücksetzung.
- Allgemeine fachliche Freigaben, Schulnetz-/Berechtigungsprüfung und ASV-Musterdatei bleiben offen. Die M4-Planung hebt `needs_review` nicht auf.

## M5 – aktueller Ausbau (28.10.2026)

Die vorherige Beschränkung auf Modelle/Schnittstellen wurde vom Nutzer ausdrücklich aufgehoben. Allgemeiner CSV/XLSX-Abgleich, Einzelübernahme mit Historie, gefilterte Tabellenexporte, manuelle revisionsgebundene Übertragungsvermerke (explizites DB-Schema 3), Backup-Wiederherstellung und Release-Skript sind implementiert. Bedienung/Grenzen: M5_ABSCHLUSS.md.

Offen bleiben: anonymisierte ASV-Musterdatei und Feldsemantik für einen spezifischen Adapter; fachliche Freigabe 2029/Endwahl; reale schulische ACLs und Pilot mit synthetischen Konten; zuständige Personen und verbindliche Backup-/Aufbewahrungs-/Löschfristen; Start des Releasepakets auf Zielgerät ohne SDK, Paketlizenz und vollständige Drittanbieter-Notices vor endgültiger Auslieferung. Der allgemeine Abgleich benötigt vollständige Belegungen je enthaltener Person; ein rein zeilenbasiertes Format kann leere Wahlen nicht darstellen. Neuzugänge werden zuerst über Stammdatenimport angelegt, dann erneut abgeglichen. Sammelentscheidungen sind nicht implementiert; Einzelbestätigung ist der verfügbare Weg. Kein Produktivbetrieb oder ASV-Schreibzugriff freigegeben.

M5-Publish aktualisiert: Selbstenthaltende Windows-x64-Ausgabe beider Apps mit .NET 10.0.14 jetzt erfolgreich erstellt (separate Runtime-Lockdateien). Der historische Hinweis auf nicht verfügbare Runtimepakete ist damit für den lokalen Build ersetzt; Zielgerätetest ohne SDK steht weiterhin aus.

### Schüler-Umwahl und Jahresbelegung (28.10.2026)

Nutzerfestlegung 29.10.2026: ETH, ER und KR schließen sich bei gleichzeitiger Halbjahresbelegung gegenseitig aus. Regel `GSM-RELIGION-EXCLUSIVE` prüft dies unabhängig vom Profil für beide Programme. Zeitlich getrennte Fachwechsel bleiben gesondert nach bestehenden Pflicht-/Prüfungsregeln zu behandeln; keine pauschale Freigabe eines Wechsels. Zusatzkurse dürfen keinen zweiten Religion-/Ethikkurs eröffnen. Änderung einer mündlichen Planung ersetzt eine kollidierende alte Belegung mit sichtbarem Hinweis; geladene Doppelbelegungen bleiben bis zur bewussten Korrektur erhalten.

Religion -> Ethik (28.10.2026): Gewünschter Schülerhinweis auf Antrag zum Austritt und notwendige Feststellungsprüfung ergänzt. Ob und wann diese bei Religionsabmeldung für den konkreten Jahrgang eine mündliche Ethikprüfung ermöglicht, bleibt wegen der bisher dokumentierten KOE-Einschränkung offen. Keine automatische Zulassung daraus. Fortführung des bestätigten Klasse-10-Fachs benötigt keine pauschale zusätzliche Zustimmung; explizite Einschränkungen bleiben wirksam.

Nutzerhinweis „ganzes Halbjahr“ im Kontext GK HJ 1+4 entsprechend der bestehenden Anforderung §6 Nr.12 als vollständiges **Schuljahr** (HJ 1+2 bzw. HJ 3+4) umgesetzt. Bei LF Wirtschaft bleiben GK im ersten und GEO im zweiten Schuljahr einzeln belegbar; GK HJ 3+4 bleibt gekoppelt. Bereits dokumentierte KOE-Sportersatz-Ausnahmen werden beibehalten. Allgemeine fachliche Freigabe für 2029 bleibt offen; kein neuer verbindlicher Gültigkeitsstatus.

Automatisches Entfernen des entsprechenden BF bei LF-Umwahl ist durch die Nutzerentscheidung vom 28.10.2026 freigegeben und wird sichtbar erklärt. Die erneute Prüfungsplanung und Pflichtbelegung bleiben erforderlich. Bestehende fehlerhafte Entwürfe werden beim Laden erhalten und mit `AGVO-SEMESTERS` markiert; keine stille Dateimigration.

Schülertexte am 28.10.2026 berichtigt: Die automatische Regelprüfung ist vorhanden. Die Schüler-Demo hat weiterhin keine verbindliche Abgabefunktion; jahrgangsbezogene fachliche Freigabe und offene persönliche Prüf-/Anrechnungsfragen liegen bei der Oberstufenberatung. Der veraltete Verweis auf spätere Ausbaustufen und technische Statusbegriffe in der Schüleranzeige sind durch konkrete Erläuterungen ersetzt. Interner Status `needs_review` und fachliche Sperren bleiben erhalten.

### Rück-/Vorweg in der Schülerwahl (29.10.2026)

- Fragen in „Pflichtbereiche“ zeigen alle bereits über HJ 1–4 belegten passenden Kurse als gewählt. Ersetzen per Optionsfeld nur, solange genau ein ersetzbarer Kurs belegt ist; sonst Kontrollkästchen ohne implizites Entfernen. Erneute Wahl eines belegten Kurses ändert nichts. Keine Regel- oder Schemaänderung.
- Schritt 1 erlaubt höchstens drei LF; Tausch nur durch vorheriges Abwählen. Wird ein LF, das ein BF ersetzt hatte, wieder abgewählt, stellt die laufende Sitzung das vorherige BF (Halbjahre, ggf. mündliche Planung bei freiem Platz) mit sichtbarem Hinweis wieder her, sofern weiterhin wählbar und konfliktfrei. Diese Erinnerung wird nicht in der Wahldatei gespeichert und endet beim Laden/Neustart (bewusst kein Schemaeingriff).
- Unbekannte Angebotskennungen aus geladenen Entwürfen bleiben erhalten und werden als `OFFER-SELECTION` gemeldet, beantworten aber keine Pflichtbereichsfrage.
- Nutzerfestlegung 29.10.2026: Bei einer zum Zeitpunkt der Kurswahl bekannten Sportbefreiung keine Einzelhalbjahre als Sportersatz. Ersatzkurse werden als ganze Schuljahre gewählt; ein Ersatzkurs mehr schadet nicht. Die KOE-Einzelhalbjahresregelung ist für einen späteren Ausfall während der Kursstufe gedacht. Schülerwahl bietet nur noch Schuljahrespaare an (Ausnahme unverändert GK/GEO bei LF Wirtschaft); `AGVO-SEMESTERS` beanstandet jedes andere Einzelhalbjahr in beiden Programmen. Regelversion bleibt `m2-2` wie bei den übrigen Festlegungen vom 29.10.2026, damit bestehende Entwürfe ladbar bleiben; solche Entwürfe mit Einzelhalbjahren werden beim Laden erhalten und beanstandet, nicht still korrigiert.
- Offen: Ein nachträglicher Sportausfall während der Kursstufe (dort zulässiger Einzelhalbjahres-Ersatz) ist nicht modelliert und bleibt Einzelfall der Oberstufenberatung.

- Geklärt am 29.10.2026: Bei LF Wirtschaft genehmigt das GSM GK HJ 1/3/4 ohne HJ 2 nicht. GK HJ 3/4 setzt HJ 2 voraus; GK mündlich benötigt damit HJ 1-4. Schulische Vorgabe, keine offene Rechtsauslegung. Ältere gegenteilige Angaben sind durch diese Nutzerentscheidung ersetzt.

## Produktivvorbereitung: Datenstrukturen (Nutzerentscheidungen 02.11.2026)

- Kompatibilitätsvertrag umgesetzt (siehe DATEIFORMAT.md): ältere Versionen bleiben lesbar und werden nur im Speicher umgewandelt; frühere Einträge „v1 wird ohne Migration abgewiesen“ sind damit ersetzt.
- Abgabetermin nur als Hinweis; danach sammelt die Beratung abschließend ein und räumt die Wahlordner einschließlich des verteilten Schülerprogramms, nach byte-genauer Archivierung.
- Genehmigte Ausnahmen werden nicht in der Wahl abgebildet, sondern nachgelagert behandelt. Kein Datenmodell dafür.
- G8/G9 und Sportausfall während der Kursstufe werden nicht abgebildet.
- Löschfunktion je Person eingebaut (statt nur Löschung ganzer Jahrgänge). Offen: verbindliche Lösch- und Aufbewahrungsfristen sowie Umgang mit bereits erstellten `.gsm-transfer`-Sicherungen.
- Name und Klasse bleiben im Profil (bestätigt).
- Fachkennungen der AGVO-Fächer sind fest und werden nie umbenannt (bestätigt).
- Altlasten der Signatur entfernt, soweit risikoarm: Profil v2 ohne `keyId`/`accountId`, Arbeitsstand/Transport v2 ohne Zertifikatsfelder, `profile-trust.json` und Signaturschema gelöscht. Bewusst belassen: leeres `signatureBytes` in unveränderlichen Profilzeilen der Lehrerdatenbank sowie das optionale Konto-Feld `accountId` der Stammdaten (wird für die Eindeutigkeitsprüfung verwendet).
- Weiterhin offen und für den Produktivbetrieb Voraussetzung: Entfernen der `demo-`/`isDemo`-Sperren, fachliche Freigabe 2029, Schulnetz-Pilot (Dateirechte, AppLocker für das verteilte Schülerprogramm), Test auf Zielgerät ohne SDK, Backup-/Aufbewahrungskonzept.

## Prüfung und Korrekturen (10.11.2026)

- Sprachlaufbahn: Für den Produktivbetrieb muss die Schülerliste die Spalte `languages` für alle enthalten (z. B. `E,F` oder `E,L`). Ohne Angabe bleiben Französisch und Latein wählbar und erscheinen nur als Klärfall.
- Religion/Ethik: Wechsel gegenüber Klasse 10 ist Hinweis; Lehrerprogramm filtert „Religion/Ethik: Wechsel“ und „Feststellungsprüfung nötig“ und exportiert die Liste. Nach bestandener Feststellungsprüfung „Prüfung freigegeben“ auf Ja setzen, dann entfällt der Hinweis auf die offene Prüfung.
- Erledigt (Nutzerentscheidung 10.11.2026): Die allgemeinen Hinweise `M2-RELEASE`, `AGVO-CREDIT` und `AGVO-ELECTION` sind entfernt. „Fachlich zu klären“ zählt nur noch personenbezogene Klärfälle; „formal gültig“ ist jetzt erreichbar und bedeutet nur: automatische Prüfung ohne Befund. Damit wird auch „Nachwahl abschließen“ (nur bei formal gültig) nutzbar. Ältere Aussagen in dieser Datei, wonach jede Wahl `needs_review` bleibt, sind damit überholt.
- Erledigt (Nutzerentscheidung 05.12.2026): Alle technischen `demo-`- und `IsDemo`-Sperren sowie „Erprobungsbetrieb“-Hinweise in Stammdatenimport (`StudentTableImport`, `ChoiceTableImport`), Profilprüfung (`ProfileReader`, `StudentSettings`), Speicherung (`SqliteAdministrationStore`, `TeacherWorkspace`, `WorkspaceTransfer`) und Schüler-/Lehrerprogramm (`StudentSession`, `MainWindow`, `TeacherWorkspaceShell`, `TeacherWindow`) sind für den Realbetrieb mit regulären 36-stelligen ASV-UUIDs und produktiven Katalogen (`isDemo: false`) aufgehoben; synthetische Muster- und Testdaten im Repository bleiben strikt anonym.

## Kurswahlen im Lehrerprogramm (11.11.2026)

- Umgesetzt nach Nutzerauftrag: Seite „Kurswahlen“ mit Filtern, Bearbeitung im Halbjahresraster (rot/gelb), Kursstreichung direkt aus den Wahlzahlen, PDF-Ausgaben. Sammeländerungen mehrerer Personen (außer Streichung) sind bewusst nicht vorgesehen.
- „Nachwahl abschließen“ ist jetzt ohne Regelverletzung möglich (bisher nur bei „formal gültig“); gelbe Hinweise entscheidet die Beratung.
- Erledigt (26.12.2026): Die ältere Bearbeitung im Schülerbestand ist entfallen; geändert wird nur noch im Raster.
- Offen: Kontrollbogen aus dem Lehrerprogramm ist ein eigenes Layout (nicht identisch mit dem des Schülerprogramms); Abgleich mit dem ASV-Formular steht aus.
- Offen: Ein nach dem abschließenden Einsammeln neu hinzugekommener Schüler ohne archivierte Dateien würde weiter automatisch gelesen; das ist gewollt (Neuzugang), aber im Pilot zu prüfen.

## Startsperre Lehrerprogramm (12.11.2026)

- Nutzerauftrag umgesetzt: Lehrerstart sperrt die mitgelieferte `lehrerprogramm.sperre` im gemeinsamen Programmordner exklusiv und nur lesend für die gesamte Anwendungslaufzeit. Zweiter Start und fehlende/unzugängliche Sperrdatei öffnen keine Verwaltung. Die Testpaket-Starter übergeben die Originalablage, damit auch lokale Programmkopien dieselbe Freigabesperre verwenden. Reine Testdatenvorbereitung ohne Fenster bleibt parallel möglich. Keine Bestands-/Schemaänderung, SQLite bleibt lokal. Unabhängige Programm-/Paketkopien sind getrennt.
- Offen: tatsächlicher SMB-/Schulnetztest mit zwei Rechnern, UNC-/Laufwerksalias, schreibgeschützter Programmablage sowie Verbindungsabbruch und Serverfreigabe nach Rechnerausfall. Bei nachträglichem Verbindungsverlust wird ein laufendes Programm nicht automatisch beendet. Keine Zusammenführung lokaler Bestände und keine Produktivfreigabe durch die Startsperre.

## ASV-Abgleich „zz Kursstufe Fächerwahl“ (Nutzerentscheidung 19.11.2026)

- Umgesetzt auf Basis des bereitgestellten anonymisierten ASV-BW-Musters: Die frühere Seite „Abgleich / Abschluss“ ist zu **ASV-Abgleich** entschlackt (reine Deckungsgleichheitsprüfung ohne manuelle Übertragungs-Abhakliste und ohne doppelte Sicherungs-Buttons; DB-Schema 3/4 mit `transfer_receipts` und die zugrunde liegende Revisions-/Kompatibilitätslogik bleiben unverändert).
- Der ASV-Adapter (`AsvCourseChoiceImport`) wertet `zz Kursstufe Fächerwahl` (.xlsx/.csv) aus: Fächer, Kursarten, Halbjahre 1–4 sowie geplante mündliche Prüfungsfächer (`m1`/`m2`, nicht `z-P-...`) werden gegen den Lehrerbestand verglichen. Da ASV-BW im Kurswahlexport kein Bili-Merkmal führt, gilt intern `BIO bilingual` gegen `BIO` in ASV bei passender Kursart und Halbjahren als deckungsgleich mit sichtbarem Hinweis.
- Klasse-10-Schülerimport über das schuleigene ASV-BW-Exportformat „GSM Export für Kurswahl“ (Adapter `AsvStudentImport`, Nutzerentscheidung 19.11.2026; Details in M5_ABSCHLUSS.md). Brückenkurs: fehlendes `BRK-INF` gilt als „nein“. Sportbefreiungen liefert das Format nicht; ohne Eintrag gilt seit 26.12.2026 „keine Befreiung“ (Nutzerentscheidung). Offen: Religion/Ethik-Freigaben und Windows-Benutzernamen fehlen ebenfalls (bleiben unbekannt bzw. leer); Abgleich mit einem echten Export erst nach Aufhebung der `demo-`-Sperre im Rahmen der Produktivfreigabe.
- Erledigt (Nutzerentscheidung 05.12.2026): Die Rückübernahme von `.gsm-transfer`-Dateien (`WorkspaceTransfer.ImportInto`) aktualisiert bestehende Jahrgänge direkt in der geöffneten Arbeitsmappe (mit automatischer `.gsm-transfer`-Sicherung unter `Sicherungen\`) bzw. fügt neue Jahrgänge hinzu, ohne andere Jahrgänge zu verdrängen. Ebenfalls gehärtet: ASV-Reimport-Erhalt manueller Felder (`MergeForReimport`, Variant-Ordner wie `Muster.Anna2`, Re-Zustellung bei `WindowsUsername`-Änderung), case-insensitive ASV-UUID-Abgleich, XLSX-Leser (`<rPh>`, ausgeblendete Hilfsblätter), CSV-`"-"`-Schutz und XML-Steuerzeichenfilter in Exporten, SMB-Wiederholungen und `.bak`-Sicherung beim Dateiaustausch, SQLite-`busy_timeout=5000`, `±2h`-Toleranz bei `IssuedAt`, `UpdatedAt >= CreatedAt`-Absicherung sowie Erhalt von `StudentApp\appsettings.json` beim Update.
- Erledigt (23.12.2026): Das ASV-Kürzel des Seminarkurses ist `SEMK`, siehe unten. Unbekannte ASV-Fächer werden weiterhin als Abweichung ausgewiesen.

## Schülerordner im pädagogischen Netz (20.11.2026)

- Das GSM-Grundverzeichnis liegt unter „Alle Klassen (M:) → Allgemein“. Vorbelegung und Namensvorschläge sind im [Verteilungsablauf](LEHRERVERWALTUNG.md#gemeinsame-verteilung-und-automatisches-einsammeln) beschrieben.
- Offen bleibt der Schulnetz-Pilot mit einem berechtigten Lehrerkonto. Zu prüfen sind Laufwerkszuordnung, Lese-/Schreibrechte, Bestätigung der abweichenden Ordnernamen und Einsammeln über die gespeicherten Pfade.

## Format 1.0, Betrieb auf U: und Aktualisierung (20.11.2026)

- Umgesetzt (Nutzerentscheidung 20.11.2026): Lehrerseitige Datenformate neu als Format 1.0 ohne Rückwärtskompatibilität zu Entwicklungsständen (Datenbank mit Formatkennung, ohne Übertragungsvermerke, ohne SID-Feld und Signaturrest). Vorhandene Entwicklungs-/Testbestände lassen sich nicht mehr öffnen und müssen neu angelegt werden; Testpakete erzeugen ihre Stände ohnehin frisch.
- Umgesetzt: Lokale Ordner der Stationen im pädagogischen Netz sind wegen Selbstheilung unbrauchbar. Verwaltungsbestand darf jetzt auf Netzlaufwerken liegen (Rollback-Journal, kein WAL); das Paket für das pädagogische Netz wird auf U: entpackt.
- Offen (Pilot): SQLite auf U: bei Verbindungsabbruch, Abmeldung und Neustart der Station; Dauer von Verteilung/Einsammeln mit Datenbank auf U:; Kontingent auf U: (Paket inkl. Schülerprogramm ca. 200 MB).
- Umgesetzt: Versionsnummer 1.0.x (seit 12.12.2026 je Programmpaket um eins weitergezählt, vorher Commitzahl), Programmpaket `GSM-Kurswahl-<Version>.zip` mit `Aktualisieren.cmd` (siehe [BETRIEB.md](BETRIEB.md)).
- Offen (Pilot): Start des Lehrerprogramms über die Freigabe auf `vrwapp01` (AppLocker, SmartScreen, Geschwindigkeit, Startsperre von zwei Rechnern aus).
- Offen (Pilot): Speichern in `\\vrwapp01\GSM-Kurswahl\daten` mit Recht „Ändern“ nach der Korrektur vom 14.12.2026 bestätigen. Der Fehler war „Access to the path is denied“, die Korrektur war ein Rückfallweg ohne ReplaceFile; seit 23.12.2026 ist er der einzige Weg. Zu prüfen: Programmordner übernehmen, Abgabetermin und Fachauswahl ändern, danach Neustart.
- Offen: Die Browser-Testversion zeigt keine Programmversion (eigenständige Webseite, unverändert).


## Ausbaustufe M6: Online-Kurswahl mit LDAP-Anmeldung (27.11.2026)

- Konzept erstellt: [M6_ONLINE_ANMELDUNG.md](M6_ONLINE_ANMELDUNG.md). Nicht beauftragt und nicht umgesetzt; Version 1 bleibt ohne Server, Webserver und LDAP-Anmeldung.
- Offen (Schule/Netzwerkbetreuung): Verzeichnissystem, LDAPS/StartTLS und Zertifikat, Base-DN, Gruppen je Jahrgang, stabiles Kontoattribut für die Zuordnung zur Schüler-ID, nur lesendes Dienstkonto.
- Offen (Betrieb): Hosting (Schulserver oder Dienstleister), Erreichbarkeit nur im Schulnetz oder auch von außen, Zuständigkeit für Updates und Sicherung.
- Offen (Freigaben): Schulleitung, Datenschutzbeauftragte(r), Verarbeitungsverzeichnis, ggf. Datenschutz-Folgenabschätzung, Information von Schülern und Eltern.
- Offen: Desktop-Schülerprogramm als Rückfallebene parallel erhalten (Empfehlung ja) und Umgang mit Wahlen aus beiden Wegen.

## Fachangebot: Literatur und Theater (09.12.2026)

- Die AGVO-Fundstellen sind ausgewertet (siehe `RECHTSQUELLEN.md`, Abschnitt „Literatur und Theater“). Danach ist LuT ein zweistündiges Basisfach des Wahlbereichs, kein Leistungsfach und kein Ersatz für Bildende Kunst oder Musik. Als mündliches Prüfungsfach ist es möglich, deckt dabei aber kein Aufgabenfeld ab.
- Umgesetzt (Nutzerfreigabe 09.12.2026): LuT steht im Demo-Fachangebot `demo-2029-v5` als zweistündiges Basisfach in HJ 1–4 und ist als mündliches Prüfungsfach ohne eigenes Aufgabenfeld möglich (`CATALOG-LUT`).
- Erledigt (Nutzerangabe 23.12.2026): Das Fachangebot passt so, LuT bleibt damit bei HJ 1–4.
- Offen (ASV): Fachkürzel für LuT im ASV-Export. Bis dahin ordnet der ASV-Abgleich LuT keinem Fach zu.
- Erledigt (Nutzerangabe 23.12.2026): Es fehlen keine weiteren Fächer (gefragt war z. B. nach Spanisch, NwT, Philosophie).
- Umgesetzt (Nutzerentscheidung 09.12.2026): **Latein wird nicht als Leistungsfach angeboten.** Das Angebot `L-LF` ist aus dem Demo-Fachangebot entfernt (`demo-2029-v6`); Latein bleibt als dreistündiges Basisfach erhalten. Dafür gibt es keine feste Regel: Im Lehrerprogramm lässt sich das Angebot je Jahrgang wieder anpassen.

## Religion nach Ethik in Klasse 10 und alphabetische Listen (09.12.2026)

- **Umgesetzt (Religion):** Nach Ethik in Klasse 10 sind ER und KR wählbar. Es gibt keinen Konfessionskommentar, aber einen Hinweis auf Ummeldung und Feststellungsprüfung. Die Rechtsprüfung steht in `RECHTSQUELLEN.md`.
- **Offen:** Das Programm speichert die Konfession nicht. Ob die gewählte Religion der Religionszugehörigkeit entspricht bzw. ob eine Zustimmung der Religionsgemeinschaft nötig ist (AGVO § 11 Abs. 2), klärt die Oberstufenberatung bei der Ummeldung.
- **Umgesetzt (Anzeige):** Alle Fächerlisten der Schülerwahl sind in beiden Programmen und in der Browserversion geordnet: Deutsch, Mathematik, dann alphabetisch. Bei gleichem Fach steht LF vor BF/Wahlfach/Seminar und normal vor bilingual. Das betrifft:
  - mündliche Prüfungsfächer,
  - Pflichtbereichsfragen,
  - weitere Kurse und eigene Kurse,
  - nicht wählbare Angebote,
  - mögliche mündliche Kombinationen,
  - Religion/Ethik in den Vorinfos.

  Ausnahme ist die LF-Wahl mit ihrer eigenen Gruppierung. Druckbögen, Lehrerprogramm-Tabellen und „Dein Plan“ behalten ihre bisherige Reihenfolge.

## Fachangebot für Abitur 2029 (13.12.2026)

- Umgesetzt auf Grundlage des Nutzerauftrags zur GSM-Fächervorstellung vom 26.11.2026: `demo-2029-v7` enthält `VKM-BF` als zweistündiges Basisfach des Wahlbereichs. Die GSM-Webseite bestätigt das grundsätzliche Angebot in der Kursstufe. [Fördern und Fordern am GSM](https://gsm-sha.de/foerdern-und-fordern/)
- Nutzerentscheidung 13.12.2026: VKM kann im ersten Jahr (HJ 1+2) oder in beiden Jahren (HJ 1–4) belegt werden. Für die mündliche Prüfung ist die Belegung beider Jahre erforderlich. Die Fächervorstellung vom 26.11.2026 liegt nicht als Datei im Repository vor.
- Offen (ASV): Fachkürzel für VKM anhand eines anonymisierten Exports „zz Kursstufe Fächerwahl“ bestätigen. Der ASV-Abgleich behandelt auch einen gleichlautenden Eintrag `VKM` bis dahin als Abweichung. Die interne Kennung `VKM` gilt für Kurswahl und Planung.
- Bestätigt am 13.12.2026: Italienisch wird für Abitur 2029 als Basisfach angeboten. Der Katalog führt `I-BF` auf `offered`. Die Profilprüfung gilt weiterhin.

## Auslandsschüler (14.12.2026)

- Umgesetzt nach Nutzerauftrag: Erkennung über „Ausland“ im Klassennamen, Handeintrag der Klasse-10-Angaben, Schutz vor Überschreiben durch unbekannte Importwerte und Übernahme aus dem Vorjahrgang über die Schüler-ID (siehe `LEHRERVERWALTUNG.md`).
- Geklärt (Nutzerangabe 14.12.2026): Die ASV-ID bleibt nach dem Auslandsjahr gleich; die Vorjahresübernahme über die Schüler-ID ist damit tragfähig.
- Entschieden (Nutzerentscheidung 14.12.2026): Auslandsschüler werden von der gemeinsamen Verteilung ausgenommen; unter „Einzelfälle“ sind sie vorab abgewählt, lassen sich dort aber gezielt auswählen.

## Ablaufhinweise und Ausdrucke (22.12.2026)

- Umgesetzt nach Nutzerauftrag: Der Ablauf erklärt sich über aufklappbare Hinweise im Lehrerprogramm; dazu Merkblatt für Schüler, überarbeiteter Nachwahl- und Kontrollbogen, Begriffserklärungen im Schülerprogramm und in der Browser-Testversion (siehe `LEHRERVERWALTUNG.md`).
- Entschieden (Nutzerentscheidung 22.12.2026): Den Nachwahlbogen unterschreibt nur die Schülerin oder der Schüler; eine Unterschrift der Erziehungsberechtigten ist nicht vorgesehen. PDF und Word sind bereits so aufgebaut.
- Entschieden (Nutzerangabe 23.12.2026): Um ASV kümmert sich die Oberstufenberatung. Das Programm erklärt nur den Abgleich mit dem ASV-Export und überträgt nichts nach ASV.
- Offen (Pilot): Merkblatt und Schülertexte mit Schülern erproben; Papierdruck und der Weg `M:\Allgemein` → Klasse → persönlicher Ordner auf einem Schulrechner prüfen.

## Entscheidungen vor dem Einsatz (23.12.2026)

- **Schulnetz:** Nach Angabe des Nutzers getestet, es klappt. Die oben als „Pilot“ offenen Punkte zu Start, Verteilung und Einsammeln gelten damit als erprobt. Ein eigenes Protokoll mit Version und Umfang (z. B. Verbindungsabbruch, zwei Rechner gleichzeitig) liegt hier nicht vor.
- **Regeln und Termin:** Wahltermin für Abitur 2029 ist der 05.03.2027. Für Regelstand und Freigabe ist die Oberstufenberatung verantwortlich. Der Termin gilt nur für diesen Jahrgang und wird im Lehrerprogramm eingetragen, nicht im Code.
- **Aufbewahrung:** Ein Jahrgang bleibt gespeichert, bis er das Abitur abgeschlossen hat (Abitur 2029: bis Sommer 2029). Das Programm löscht keinen Jahrgang von selbst. Täglich und vor jeder Rückübernahme aus dem pädagogischen Netz entsteht eine Sicherung unter `Sicherungen`. Seit 23.12.2026 (Nutzerauftrag) bleiben davon alle der letzten 30 Tage und danach je Monat die letzte lesbare. Selbst gespeicherte Dateien löscht das Programm nie. Das Update-Skript hebt drei Programmstände ohne Schülerdaten auf.
- Offen: Nach dem Abitur gibt es keine Funktion, die einen ganzen Jahrgang samt Sicherungen löscht, nur „Person löschen“. Von Hand gespeicherte Transportdateien, Pakete und PDF kennt das Programm nicht; sie müssen getrennt gelöscht werden. Spätestens Sommer 2029 nötig.
- **ASV-Kürzel:** Anhand des vom Nutzer bereitgestellten Exports „zz Kursstufe Fächerwahl“ vom 23.12.2026 geprüft (76 Zeilen, Namen und ASV-IDs leer, nicht eingecheckt; ersetzt eine zuerst irrtümlich ausgewertete andere Datei). Alle Zeilen sind lesbar. Enthalten sind BIO, BK, CH, D, E, ETH, F, G, GEO, GK, INF, L, M, MUS, PH, PSYCH, REV, RRK, SEMK, SPO und WI.
- **Seminarkurs erledigt:** ASV schreibt `SEMK` (3 Stunden, HJ 1 und 2). Der Abgleich ordnet es dem Seminarkurs des Fachangebots zu, solange es genau einen gibt (derzeit SIA). Bei mehreren bleibt es eine sichtbare Abweichung.
- **Italienisch erledigt:** Ein zweiter Export (KS1, 77 Zeilen, ebenfalls ohne Namen und ASV-IDs) enthält `I` (3 Stunden, HJ 1–4). Der Abgleich ordnet es ohne Änderung zu; kein Kürzel dieser Datei ist unbekannt.
- Offen: Kürzel für LuT und VKM. Sie stehen erst im Export, wenn der erste Kurs in ASV eingetragen ist. Bis dahin ist nichts zu tun: Der Abgleich zeigt ein unbekanntes Kürzel als Abweichung an und ändert keine Kurswahl. LuT passt ohne Änderung, falls ASV `LUT` verwendet; `VKM` wird bewusst erst nach Bestätigung zugeordnet.

## Gelbe Hinweise abhaken (23.12.2026)

- Umgesetzt nach Nutzerauftrag: Gelbe Hinweise lassen sich mit Begründung als geklärt markieren (siehe `LEHRERVERWALTUNG.md`). Anlass: Sportbefreiung, Wochenstunden und Religionswechsel blieben auch nach der Klärung dauerhaft gelb.
- Bewusst ausgenommen: Regelverletzungen und Hinweise, die nur auf einer fehlenden Angabe beruhen.
- Offen (Schule): Soll ein Wechsel gegenüber Klasse 10 ohne geplante mündliche Prüfung in diesem Fach überhaupt noch gelb werden? Derzeit ja; er lässt sich jetzt abhaken.

## Schutz vor Datenverlust (23.12.2026)

- Umgesetzt: fünf bei der Prüfung gefundene Lücken (siehe `LEHRERVERWALTUNG.md` und `TESTPROTOKOLL.md`).
- Umgesetzt (Nutzerauftrag 23.12.2026): tägliche automatische Sicherung des Lehrerbestands und Zurückholen im Programm, auch bei beschädigter oder fehlender `verwaltung.db`.
- Offen (Schule): Gelöschte Personen bleiben in den täglichen Sicherungen, danach in einer je Monat, bis der Jahrgang endgültig gelöscht wird. Reicht das für das Löschkonzept, oder sollen Sicherungen beim Löschen einer Person ebenfalls bereinigt werden?
- Offen (Schule): Wird `\\vrwapp01\GSM-Kurswahl\daten` von der Serversicherung erfasst? Die automatischen Sicherungen liegen im selben Ordner und helfen nicht, wenn das Laufwerk ausfällt.

## Durchsicht des ganzen Programms (26.12.2026) – Fehler behoben, übrige Vorschläge offen

Alle Punkte unter „Fehler“ wurden mit erfundenen Personen nachgespielt, siehe `TESTPROTOKOLL.md`.

**Fehler (Nutzerauftrag 26.12.2026: alle vier beheben)**

Stand 26.12.2026: Alle vier sind behoben, durch Tests abgesichert und mit nachgebauter ASV-Liste von der Importseite bis zur Nachwahl erneut durchgespielt. Offen: Programmpaket (1.0.34 enthält die Fehler noch) und der Test mit einer echten ASV-Datei.

- Speichern: Ist die Datei woanders offen, folgt auf kurze Wiederholungen das frühere Verfahren.
- Sport: Ohne Eintrag gilt „keine Befreiung“ (`AcademicRules.WithSportDefault`), auch für schon importierte Personen. Gespeicherte Angaben bleiben unverändert. „Dauerhaft“ ohne Halbjahre bleibt zu klären.
- „Fertig“ heißt in beiden Programmen: keine rote Regelverletzung. Nicht fertige Wahlen behalten beim abschließenden Einsammeln ihren Ordner, außer sie werden ausdrücklich mitgeräumt.
- Nachwahl entsteht nur durch Kursstreichung oder Vormerkung der Beratung.
- Beim Durchspielen zusätzlich gefunden und behoben: widersprüchlicher nächster Schritt nach dem abschließenden Einsammeln; Vorschau, Importergebnis und Datensatzkontrolle lagen auf kleinen Bildschirmen außer Sicht; bilinguale Schüler mit Biologie als mündlichem Fach wurden an die Beratung verwiesen, obwohl sie nur die Kursvariante wählen müssen; Teststände enthielten mehr Angaben als ein ASV-Export.

Ursprüngliche Befunde:

- **Speichern in 1.0.34 zu empfindlich:** Hält ein anderes Programm die Datei gerade offen (Virenscanner, Einsammeln), lehnt der neue Dateiaustausch das Speichern nach rund 0,6 s ab. 1.0.33 speicherte dann sofort. Es geht nichts verloren. Erprobte Abhilfe: zuerst umbenennen; nur bei Ablehnung `File.Replace` als Rückfall (`AdministrationFile`, `AtomicFileCommitter`). Den Test `TargetIsThereAtEveryMomentOfAReplacement` entsprechend anpassen.
- **Sportbefreiung fehlt nach dem ASV-Import bei allen:** Das Format liefert sie nicht. Folge: LF Sport ist für niemanden wählbar, und jede Wahl bleibt „fachlich zu klären“. Die Importkontrolle meldet trotzdem „bei allen angegeben“. Vorschlag: Sport in Importkontrolle und Übersicht aufnehmen, dazu ein Sammelbefehl „keine Sportbefreiung bei allen ohne Angabe“ und Ausnahmen einzeln. Teststände mit einer Liste wie aus ASV aufbauen; bisher steht dort „keine“ und verdeckt den Fehler.
- **Angefangene Wahlen gelten als vorhanden:** Hat jede Person etwas gespeichert, meldet die Übersicht „Alle Kurswahlen sind da“ und schlägt das Räumen vor. Dabei verlieren auch Personen mit unvollständiger Wahl ihren Ordner. Vorschlag: unvollständige Wahlen nennen und ihre Ordner stehen lassen, außer man schließt sie ausdrücklich ein. Im Schülerprogramm soll das grüne Schild erst bei vollständiger Wahl „wird eingesammelt“ sagen.
- **Jede Regelverletzung zählt als Nachwahl:** Mitten in der Wahl erscheinen angefangene Wahlen als offene Nachwahlen. Nach dem Einsammeln überspringt die Übersicht Schritt 6 und schlägt Nachwahlbögen vor, auch ohne Kursstreichung.

**Arbeitserleichterung und Verständlichkeit**

- Fehlermeldungen des Betriebssystems erscheinen englisch („Access to the path is denied“). Vorschlag: verständlicher deutscher Text; das Schülerprogramm versucht das Speichern von selbst erneut.
- Zweites Fenster des Schülerprogramms: Die Meldung verlangt „Entwurf vorher sichern“, eine solche Funktion gibt es nicht. Vorschlag: zweiten Start abfangen.
- Wahl durch die Beratung eintragen: rund zwölf Kurse einzeln. Vorschlag: Knopf „Pflichtkurse ergänzen“.
- Kursplanung: berechnete Gruppenzahl anzeigen, kleine Kurse hervorheben, Überschneidungen (479 Zeilen mit Kennungen wie `BIO-BF`) lesbar machen.

**Kleinigkeiten**

- Laufzeit im Programmpaket von .NET 10.0.14 auf 10.0.16 anheben (zwei Sicherheitsupdates seit November). NuGet-Pakete ohne bekannte Lücken.
- Ordner mit umschriebenen Umlauten („Mueller.Joerg“) werden nicht vorgeschlagen. Offen (Schule): Wie heißen die Ordner im pädagogischen Netz?
- Bei 1366 × 768 zeigt „Kurswahlen bearbeiten“ nur vier Personen.
- Neuer Jahrgang: Angebot des Vorjahrs übernehmen, Vorgabe nicht fest auf 2029.
- Startsperre: anzeigen, wer das Programm geöffnet hat.

## Rückmeldung zu Bedienung und Ablauf (26.12.2026) – 25 Punkte behoben, zwei bewusst unverändert

Die Rückmeldung nannte 27 Punkte. Alle wurden am Programm geprüft, fast alle mit erfundenen Personen nachgestellt. Nutzerauftrag 26.12.2026: alle berechtigten beheben. Dazu kam auf Rückfrage: Das Profil „Italienisch“ trägt bei der Eingabe von Hand auch „I“ bei den Sprachen ein. Die Regel bleibt: Nur dieser Eintrag bestätigt die Sprache, nicht das Profil allein. Beschreibung in `LEHRERVERWALTUNG.md`, Ergebnisse in `TESTPROTOKOLL.md`.

**Bewusst unverändert**

- **Nachwahlbögen auch bei weiterhin gültiger Wahl.** Die Person erfährt so, dass ihr Kurs entfällt, und kann freiwillig neu wählen.
- **Programmordner aus `schulvorgaben.json` geht dem Paketordner vor.** Die eingecheckte Vorgabe ist relativ (`..\StudentApp`) und passt in beiden Netzen. Nur ein von Hand eingetragener fester Pfad kann im anderen Netz fehlen; dann wird nichts verteilt und der Pfad genannt.

**Offen**

- Updatepaket 1.0.35 mit diesen Änderungen liegt seit 27.12.2026 im Tauschordner, installiert ist noch 1.0.34. Das Testpaket `2026-12-26_08-02` enthält die Fehler noch.
- Schulnetz: Verteilen bei vollem Laufwerk ist nicht erprobt. `M:` ohne Verbindung ist nur mit einem nicht erreichbaren Ordner nachgebildet.
