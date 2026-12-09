# DECISIONS — Entscheidungsprotokoll

**Stand:** 09.12.2026 · `F` = vom Auftraggeber festgelegt; `V` = vorgeschlagene, noch zu validierende technische Umsetzung.

| ID | Status | Entscheidung | Begründung / Konsequenz |
| --- | --- | --- | --- |
| D-001 | F | PF1E als einziges Regelwerk im ersten Modul | Keine Vermischung mit PF2E/D&D |
| D-002 | F | Zielgerät Tablet; Smartphone voll nutzbar | Kompakte aufklappbare mobile Liste |
| D-003 | F | PCs und Monster aus Bibliothek in Encounter ziehen, Monsteranzahl Standard 1 | Schnelle Vorbereitung, unabhängige Gegnerinstanzen |
| D-004 | F | Änderungen an Bibliothekseinträgen wirken auf noch nicht gestartete Encounter, **auch Monster** | Weniger Doppelpflege; lokale Overrides brauchen Konfliktregeln |
| D-005 | F | Vorbereitete, pausierte und abgeschlossene Kämpfe sowie Vorlagen unterstützen | Wiederaufnahme und Wiederverwendung |
| D-006 | F | PC-Initiative manuell, NPC-Initiative automatisch; PF1E-Tiebreak, Ausnahme-Override | GM-Kontrolle und Regeln |
| D-007 | F | Rundenzähler, aktiver Zug, Ready, Delay, Überraschungsrunde | PF1E-Kampfmanagement |
| D-008 | F | HP bei Kampfstart unabhängig, Default Max-HP | Keine automatische HP-Übertragung zwischen Kämpfen |
| D-009 | F | PC- und NPC-HP inkl. negativ/temp/heal; Tod-/Stabilitätsentscheid beim GM | Unterstützende Automatisierung, keine Entmündigung |
| D-010 | F | NPCs würfeln Angriff und Schaden automatisch, Ergebnis vor Anwenden korrigierbar | GM kann diskret eingreifen |
| D-011 | F | Vollständige Angriffsfälle für modellierte Angriffe (u. a. mehrere Angriffe und Krits), manuelle Sonderfälle | PF1E-Nutzen ohne unerfüllbare Vollautomatik |
| D-012 | F | Zustände automatisch berechnen, relevante Einzelwerte speichern, Laufzeiten automatisch beenden | Regelkorrekte Auswirkungen soweit modelliert |
| D-013 | F | Undo und einfaches chronologisches Kampfprotokoll | Korrigierbarkeit |
| D-014 | F | Manuelle Eingabe und JSON-Import zunächst ausreichend | Parser beliebiger Statblocks später |
| D-015 | F | Öffentlich erreichbare Anwendung per HTTPS mit Login | Gerätewechsel über Internet |
| D-016 | F | Zunächst genau ein Benutzerkonto, Mehrbenutzer-/SaaS-Fähigkeit für später vorsehen | Schlanke v1 ohne spätere Sackgasse |
| D-017 | F | Deutsch und Englisch | Zwei Sprachen schon beim UI-Design |
| D-018 | F | Keine Pflicht zur Offline-Verfügbarkeit | Zentraler Server genügt |
| D-019 | F | Docker Compose auf eigenem Linuxserver | Einfacher Betrieb |
| D-020 | F | Angular 21 Frontend als bestehende Basis | Modernes Angular/Signals |
| D-021 | F/V | ASP.NET Core 10 Web API + EF Core + PostgreSQL als bevorzugte Architektur | Gemeinsam besprochener und empfohlener Stack; Repository-Audit vor Umsetzung |
| D-022 | V | ASP.NET Core Identity / Cookies auf gleicher Origin; Caddy als HTTPS-Reverse-Proxy | Geringe Browser-/Deployment-Komplexität; Security-Konzept vor Code prüfen |
| D-023 | V | Modulares Monolith-Backend statt Microservices | Verhältnismäßig für 1 Nutzer und später erweiterbar |
| D-024 | V | Append-only-Aktionslog + atomare Combat-Snapshots + gezieltes Undo | Zuverlässige Recovery und Nachvollziehbarkeit; genaue Technik validieren |

### D-025 · Monorepo-Struktur · 23.11.2026 · F

Der Angular-Workspace und das künftige Backend benötigen getrennte Arbeitsverzeichnisse. Die Alternative, Angular im Repository-Root zu belassen und nur das Backend zu gruppieren, würde frontendbezogene und projektweite Konfiguration am selben Ort bündeln. Der freigegebene Aufbau legt Angular unter `frontend/` und ASP.NET Core unter `backend/` ab. npm-Befehle laufen dadurch unter `frontend/`, Compose-Befehle im Root.

### D-026 · Login und Wiederherstellung für Release 1 · 24.11.2026 · F

ASP.NET Core Identity speichert das einzelne Konto in PostgreSQL. Eine sichere Cookie-Sitzung läuft spätestens zwölf Stunden nach der Anmeldung ab. Der Serveradministrator legt das Konto an und setzt das Passwort bei Bedarf über die CLI zurück. Ein Passwort-Reset macht bestehende Sitzungen ungültig. Ein längerer Login wurde zugunsten einer kürzeren Gültigkeit auf gemeinsam genutzten Geräten verworfen. Passwort-Reset per E-Mail würde für das Einzelkonto zusätzlichen Mailbetrieb erfordern. Die UI und die API nutzen im Betrieb dieselbe Origin.

### D-027 · UI-Sprache zur Laufzeit · 25.11.2026 · V

Der Angular-Client bündelt typisierte DE/EN-Textkataloge in einem Build. Ein Angular-Signal hält die UI-Sprache, und Komponenten lesen den aktiven Katalog reaktiv. Damit bleibt der Zustand des laufenden Trackers beim Umschalten im Speicher. Angulars Buildzeit-Lokalisierung erzeugt separate Ausgaben je Sprache. Auch ein Laufzeitkatalog mit Angulars `loadTranslations()` würde für bereits angezeigte Texte einen Neuladevorgang erfordern. [Angular-Dokumentation zu den Locale-Builds](https://angular.dev/guide/i18n/deploy) · [Angular-Dokumentation zu `loadTranslations()`](https://angular.dev/api/localize/loadTranslations)

Die Auswahl gilt pro Browser und Origin. Beim Start hat eine gespeicherte Auswahl Vorrang, danach folgt die erste unterstützte Browsersprache und schließlich Englisch. Das Dokument übernimmt die gewählte Sprache. Formatierungen für künftige Datums- und Dezimalfelder verwenden die aktive Sprache explizit. Stabile IDs, Werte und eingegebene Inhalte bleiben beim Sprachwechsel erhalten. Wie kuratierte Bibliotheksinhalte und weitere PF1E-Regelbegriffe lokalisiert werden, bleibt in OQ-14 für M2 offen.

### D-028 · Archivieren und Löschen von Bibliotheksvorlagen · 25.11.2026 · F

Eine archivierte PC- oder Monstervorlage verschwindet aus der Neuauswahl. Bereits vorbereitete Encounter behalten ihren Verweis und können die Vorlage weiter nutzen. Archivieren ist umkehrbar. Endgültiges Löschen ist möglich, solange kein vorbereiteter Encounter die Vorlage referenziert. Laufende und abgeschlossene Kämpfe verwenden ihre Snapshots.

Der Auftraggeber hat sich für den Erhalt bestehender Verweise entschieden. Ausschließliches Archivieren würde auch bei ungenutzten Vorlagen keinen endgültigen Löschweg bieten. Eine Pflicht zum vorherigen Auflösen aller Referenzen würde auch die reversible Archivierung blockieren. In M3 müssen die Vorlagenreferenzen vorbereiteter Encounter mit einem restriktiven Datenbank-Fremdschlüssel angelegt werden, damit auch paralleles Löschen und Referenzieren konsistent bleibt.

### D-029 · Pflichtfelder für Bibliotheksvorlagen · 25.11.2026 · F

Für die Bibliothek in M2 genügen die Gesamtwerte des Grundmodells. Weitere Basiseinzelwerte und Bonustypen werden in M6 aus dem ersten Zustandskatalog abgeleitet. Wenn für eine Zustandswirkung nötige Angaben fehlen, greift der vereinbarte manuelle Modus. [Grundmodell](DOMAIN_MODEL.md#bibliotheksvorlagen-in-m2) · [OQ-04 und OQ-05](OPEN_QUESTIONS.md)

### D-030 · Versionierter Bibliotheksimport · 25.11.2026 · F

M2 importiert PC- und Monstervorlagen aus JSON mit expliziter Schemaversion. Jeder Eintrag eines neuen Dokuments erhält eine eigene serverseitige ID. Gleiche Namen sind erlaubt und bereits vorhandene Vorlagen bleiben beim Import erhalten. Die API validiert das gesamte Dokument und speichert die Vorlagen zusammen mit dem kontobezogenen Importbeleg in einer Transaktion. Dasselbe Dokument wird pro Konto einmal angelegt. Ein Wiederholungsaufruf meldet den bereits verarbeiteten Import.

Die bestätigte Regel verhindert versehentliche Doppelimporte auch bei Wiederholung einer Netzwerkanfrage. Eine Zuordnung nach Namen wäre wegen erlaubter Namensgleichheit mehrdeutig. Der JSON-Export ist für später vorgesehen. Für M2 deckt das bestehende PostgreSQL-Verfahren Backup und Wiederherstellung ab. [HTTP-Vertrag des Imports](../backend/README.md#versionierter-json-import)

### D-031 · Nummern und Farben für Encounter-Teilnehmer · 25.11.2026 · F

Jeder Teilnehmer erhält beim Hinzufügen eine fortlaufende Nummer je Encounter. Die Nummer ist das dauerhafte Kurzlabel in der Teilnehmerliste. Entfernen hinterlässt eine Lücke und die nächste Vergabe zählt weiter. Die Liste folgt der aufsteigenden Nummer. Damit sind auch gleichnamige Figuren bei gleicher Farbe eindeutig erkennbar.

Die Standardfarben folgen einer kräftigen Palette in fester Reihenfolge. Nach dem achten Eintrag wiederholt sich die Palette. Der GM kann jede Farbe einzeln frei ändern. Das gibt sofort sichtbare Kennzeichen und erlaubt die Zuordnung zu vorhandenen Markern am Tisch. [Farben und HTTP-Vertrag](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

### D-032 · Lokale Teilnehmerwerte in vorbereiteten Encountern · 02.12.2026 · F

Der GM kann den Namen und die maximalen TP eines einzelnen Teilnehmers lokal ändern. Die übrigen Werte folgen der Bibliotheksvorlage. Für jedes gesetzte Feld speichert der Encounter den Vorlagenwert zum Zeitpunkt der letzten lokalen Änderung. Wenn der aktuelle Vorlagenwert davon abweicht, zeigt die Teilnehmerliste den aktuellen Bibliothekswert am betroffenen Feld. Der lokale Wert bleibt wirksam. Wenn der GM ein Feld leert, übernimmt es wieder den aktuellen Bibliothekswert und der Hinweis entfällt.

Der Auftraggeber hat die feldweise Vererbung mit sichtbarem Hinweis gewählt. Sie macht spätere Vorlagenänderungen sichtbar und lässt dem GM die Entscheidung, welche geplanten Werte er weiterverwendet.

### D-033 · Kampfstart und erneutes Vorbereiten · 02.12.2026 · F

Je Vorbereitung läuft höchstens ein Kampf gleichzeitig. Solange er läuft, führt dieselbe Vorbereitung zurück zu diesem Kampf. Der GM kann ihn ausdrücklich abschließen oder abbrechen. Beide Zustände bleiben mit dem gespeicherten Kampf und dem Zeitpunkt erhalten. Ein neuer Start nach Abschluss oder Abbruch erzeugt einen eigenen Kampf mit neuen Teilnehmer-IDs. Dafür gelten wieder die Vorbereitungsdaten und frisch eingegebene Startwerte.

Der Auftraggeber hat das Wiederöffnen des laufenden Kampfs gewählt. So kann der GM zwischen Geräten wechseln und denselben Encounter später erneut verwenden, ohne einen laufenden oder früheren Kampf zu überschreiben.

### D-034 · NSC-Initiative beim Kampfstart · 02.12.2026 · F

Jeder neue Kampf erhält beim Start je NSC einen frischen W20-Wurf mit dem gespeicherten Initiative-Modifikator. Das gilt auch beim erneuten Start aus derselben Vorbereitung. Beim Wiederöffnen eines Kampfs lädt die Anwendung dessen gespeicherte Würfe. Der Auftraggeber hat sich für einen frischen Wurf pro neuem Kampf und eine feste Initiative beim Wiederöffnen entschieden. [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#initiative)

### D-035 · Manuelle Zugfolge · 02.12.2026 · F

Der GM darf alle Figuren frei umsortieren. Die Anzeige kennzeichnet eine Zugfolge, die von der bestätigten Initiative-Reihenfolge abweicht. Initiativeergebnisse, Modifikatoren und Entscheidungswürfe bleiben sichtbar und behalten ihre Werte. Beim Speichern bleiben aktive Figur und Runde erhalten. Der Kampf speichert die Änderung mit der bisherigen und neuen Reihenfolge.

### D-036 · Abwarten und Bereithalten auslösen · 02.12.2026 · F

Der GM beendet Abwarten ausdrücklich nach dem aktuellen Zug. Er erfasst beim Bereithalten die Aktion und ihren Auslöser als Freitext und löst sie ausdrücklich vor dem aktuellen Zug aus. Der unterbrochene Zug wird danach fortgesetzt. Die App speichert die neue Initiativeposition und behält die ursprünglichen Würfe. [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#special-initiative-actions)

### D-037 · Versionskonflikte im Kampf · 02.12.2026 · F

Ein veralteter Kampfbefehl wird abgelehnt. Die Kampfansicht zeigt den Konflikt und lädt den aktuellen Stand auf Klick des GM. Ein bereits bestätigter Befehl mit derselben Request-ID verändert den Kampf bei einer Wiederholung kein zweites Mal.

### D-038 · NSC-Angriff bestätigen und protokollieren · 08.12.2026 · F

Der Auftraggeber hat für den ersten Bestätigungsschritt eine gespeicherte Angriffssequenz gegen ein Ziel gewählt. Der GM kann den gesamten TP-Schaden manuell korrigieren und prüft vor der Bestätigung die alten und neuen aktuellen und temporären TP. Die Wahl ermöglicht die Korrektur von Sonderfällen, ohne für jeden Angriff ein eigenes Ziel erfassen zu müssen. Je Angriff getrennte Ziele und die weitere Automatisierung folgen erst nach Klärung der verbleibenden Fälle in OQ-03.

Das private Kampfprotokoll hält Sequenz, Angreifer, Ziel, bestätigten TP-Schaden und die TP-Änderung fest. Der Auftraggeber hat den endgültigen Eintrag gewählt. Die Alternativen hätten die Korrektur gekennzeichnet oder zusätzlich die ursprünglichen Würfe und Werte gespeichert. Die ursprüngliche Vorschau und verworfene Korrekturen bleiben temporär.

### D-039 · Jüngsten Kampfbefehl rückgängig machen · 08.12.2026 · F

Der GM kann im laufenden Kampf den jüngsten bestätigten Kampfbefehl einmal zurücknehmen. Die Rücknahme stellt den gespeicherten Stand vor dem Befehl wieder her und erzeugt einen eigenen Protokolleintrag. Der ursprüngliche Eintrag bleibt erhalten. Nach einer Rücknahme steht Undo erneut zur Verfügung, sobald der GM einen weiteren Kampfbefehl bestätigt hat. Kampfbeginn, Initiativebestätigung und Kampfende liegen außerhalb der Zugbefehle.

Der Auftraggeber hat diese Grenze gewählt. Ein Stapel mehrerer Rücknahmen oder die Auswahl eines früheren Befehls würde auch Folgeschritte betreffen. Die feste Grenze erlaubt die Korrektur der unmittelbar letzten Aktion und schützt die übrige Historie.

### D-040 · SC-Aktion mit manuell verwalteten Zuständen · 08.12.2026 · F

Der Auftraggeber hat für den SC-Dialog in M5 ein Ziel mit gemeldetem Schaden, einem Zustand oder beidem gewählt. Heilung bleibt im TP-Editor. Die Alternativen hätten Heilung in denselben Dialog aufgenommen oder mehrere Ziele pro Aktion unterstützt. Schaden und Zustand werden gemeinsam bestätigt. Eine Rücknahme stellt den Stand vor beiden Änderungen wieder her.

Der erste auswählbare Katalog besteht aus Erschüttert (`shaken`) und Kränkelnd (`sickened`). Der GM entscheidet über die Wirkung und entfernt die Zustände manuell. Je Figur und Kennung zeigt die App einen aktiven Zustand. Zeit- und Regelautomatik folgen nach Klärung von OQ-04 und OQ-05. [PF1E-Zustände](https://prd.5footstep.de/Grundregelwerk/Anhang/Zust%C3%A4nde)

### D-041 · Angriffs- und Rettungswurf-Mali aus Zuständen · 08.12.2026 · F

Der Auftraggeber hat die Mali auf Angriffs- und Rettungswürfe als ersten automatischen Regelschritt gewählt. Der Server leitet für Erschüttert und Kränkelnd je −2 ab und addiert die Mali der beiden gleichzeitig aktiven Zustände auf −4. Jede aktive Zustandskennung zählt einmal. Für diese Berechnungen genügen die gespeicherten Gesamtwerte. Ein im NSC-Dialog manuell gesetzter Gesamt-Angriffsbonus ersetzt den berechneten Gesamtwert.

Dauer und Waffenschaden bleiben vorerst manuell. Bei Kränkelnd weist die NSC-Vorschau auf den Malus für Waffenschaden hin. Die Alternative hätte zuerst automatische Ablaufzeitpunkte eingeführt. [PF1E-Zustände](https://legacy.aonprd.com/coreRulebook/glossary.html) · [PF1E-Angaben zum Stapeln](https://legacy.aonprd.com/coreRulebook/gettingStarted.html)

### D-042 · Ein Ziel je NSC-Angriffsschritt · 09.12.2026 · F

Eine gespeicherte NSC-Sequenz soll je Angriffsschritt eine Zielauswahl erhalten. Mehrere Schritte dürfen dieselbe Figur treffen, verschiedene Schritte dürfen verschiedene Figuren treffen. Der GM prüft alle TP-Änderungen und bestätigt die Sequenz gemeinsam. Der Auftraggeber hat diese Erweiterung vor Gelegenheitsangriffen oder automatischer Behandlung von Tarnung, Schadensreduktion und Resistenzen gewählt. Deren Umfang bleibt offen.

### D-043 · Zustandsdauer mit Zugbezug · 09.12.2026 · F

Erschüttert und Kränkelnd werden bei Bestätigung sofort wirksam. Für einen befristeten Zustand wählt der GM Rundenzahl, Bezugsfigur und Zugbeginn oder Zugende. Die App berechnet den Ablauf auf der Kampfzeitachse. Der Auftraggeber hat die Eingabe als Dauer und Zugbezug gewählt. Zur Wahl standen außerdem ein direkt eingegebener Ablaufpunkt und ein manueller Ablaufhinweis. Vor der Umsetzung sind die Grenzfälle beim Wechsel der Zugfolge und bei unterbrochenen Zügen in den Akzeptanzfällen zu präzisieren.

### D-044 · Waffenschaden bei Kränkelnd · 09.12.2026 · F

Nach der Zeitautomatik folgt der Waffenschaden bei Kränkelnd als nächste automatische Zustandswirkung. Dazu wird der Waffenschadensanteil separat erfasst. Der Malus soll dann gezielt auf diesen Anteil wirken. Ein erweiterter Zustandskatalog und ein allgemeines Modell weiterer Einzelwerte und Bonustypen waren die anderen Optionen.

### D-045 · Statusvorschläge auf Basis der Konstitution · 09.12.2026 · F

Die App soll anhand erfasster Werte einschließlich Konstitution einen Status für kampfunfähige, sterbende oder tote Figuren vorschlagen. Der GM bestätigt oder korrigiert den Vorschlag. Der Auftraggeber hat diese Unterstützung zwischen einer rein manuellen Statuswahl und einer erweiterten Stabilisierungshilfe gewählt. Die Entscheidung über Stabilisierung und Tod liegt beim GM.

### D-046 · Erreichte Zuggrenzen für den Zustandsablauf · 09.12.2026 · F

Der Auftraggeber hat entschieden, dass der Ablauf der Bezugsfigur an ihrem jeweils aktuellen Initiativeplatz folgt. Zwei Runden ab Runde 3 enden frühestens in Runde 5, sobald der gewählte Beginn oder das Ende des Zugs der Bezugsfigur erreicht wird. Das Fortsetzen eines unterbrochenen Zugs gilt als Fortsetzung desselben Zugs. Beim Anspringen zählen das Ende des verlassenen und der Beginn des gewählten Zugs. Übersprungene Figuren lösen dabei keinen Ablauf aus. Zur Wahl standen außerdem der ursprüngliche Initiativeplatz und das Mitzählen übersprungener Grenzen.

Beim Abwarten wird das Zugende bis zum tatsächlichen Ende des später ausgeführten Zugs verschoben. Ein bereits erreichter Zugbeginn bleibt wirksam. Bereithalten schließt den regulären Zug ab. Beim Auslösen beginnt die bereitgehaltene Aktion, während der laufende Zug unterbrochen wird. Umsortieren, Zurückschalten und Pausieren erzeugen keine Ablaufgrenze. Undo stellt Zustände wieder her, die durch den rückgängig gemachten Befehl abgelaufen sind.

## Regeln für neue Entscheidungen

Neue Architektur-/Fachentscheidungen erhalten fortlaufende IDs mit Datum, Problem, Alternativen, Begründung und Auswirkungen. `V` wird erst nach ausdrücklicher Prüfung in `F` überführt. Kein stillschweigendes Umschreiben früherer Entscheidungen.
