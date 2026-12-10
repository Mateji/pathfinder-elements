# ROADMAP — Iterative Entwicklung mit Codex

**Version:** 0.2 · **Stand:** 10.12.2026 · **Status:** M0 bis M4 abgeschlossen, einschließlich ausdrücklichem Pausieren und Fortsetzen. Der M5-Kernablauf sowie Zustandsmali, Ablaufzeitpunkte, Waffenschaden bei Kränkelnd und Verletzungsstatus aus M6 sind geprüft. Aus M7 sind Figurenliste, Sitzungsprüfung und Fehlerfeedback umgesetzt. [Codex-Übergabe](CODEX_START_PROMPT.md)

**Arbeitstakt:** Jeder Meilenstein in kleine, einzeln reviewbare Aufgaben zerlegen. Vor jedem Meilenstein Repository auditen und offene fachliche Fragen klären. Keine „implementiere das ganze Projekt“-Aufträge.

## M0 — Bestandsaufnahme und Testsockel

- [x] Angular-Projektstruktur, vorhandene `EncounterStore`/Component/Services, Scripts, JSON-Demos und Git-Status prüfen.
- [x] Bestehendes MVP lokal bauen und dokumentieren, was funktioniert und was fehlt.
- [x] Test-/Lint-/Build-Konventionen und Entwickler-Dokumentation festlegen.
- [x] Dokumentationskonflikte und abweichenden Ist-Zustand benennen, nicht unkontrolliert überschreiben.

**Abnahme:** Reproduzierbarer Frontend-Build, klare Bestandsliste, minimaler M1-Umsetzungsplan.

**Vorbereitung vor M1, geprüft am 23.11.2026.** Angular liegt unter `frontend/`. Dort liefen `npm ci` und `npm run build -- --configuration production` erfolgreich. Der Build benötigt für das eingebundene Schrift-Stylesheet Zugriff auf Google Fonts. Im Chromium-Test des Produktionsbuilds lieferte der Encounter-Request neun Teilnehmer. Die Reihenfolge, die aktive Markierung beim Vor- und Zurückschalten sowie das RK-Symbol aus dem SVG-Sprite wurden geprüft. `docker compose config` validierte den Platzhalter im Root.

**Entwicklerkonventionen, festgehalten am 25.11.2026.** Das README dokumentiert Build, gezieltes Linting und Testläufe für Frontend, Backend und PostgreSQL. Neue Tests decken die Akzeptanzfälle des jeweiligen Features ab. [Build, Lint und Tests](../README.md#build-lint-und-tests)

**Dokumentationsabgleich am 08.12.2026.** README und Übergabe erfassten den Stand bis zum manuellen TP-Editor in M5. Die Architekturübersicht ordnet den lokalen HTTPS-Entwicklungsproxy, die Caddy-Vorlage für API-Routen und den statischen UI-Build der Zieltopologie ein. Bei Konflikten zwischen Tabs gilt D-037. [Architektur](ARCHITECTURE.md) · [Datenmodell](DOMAIN_MODEL.md) · [FR-07](REQUIREMENTS.md#fr-07-kampf-speichern-protokoll-undo)

Der Angular-Produktionsbuild, 17 Frontend-Tests und die Compose-Konfigurationsprüfung waren erfolgreich. Für den Backend-Testlauf fehlte lokal das .NET-10-SDK, für den PostgreSQL-Testlauf der Zugriff auf den Docker-Daemon.

## M1 — Infrastruktur, Login, Persistenz

- [x] ASP.NET Core 10 Web API als modularen Monolithen initialisieren.
- [x] PostgreSQL + EF Core-Migrationen + Docker Compose + lokale Entwicklung einrichten.
- [x] HTTPS-Reverse-Proxy-Integration mit existierendem Serverkonzept vorsehen.
- [x] Login für 1 administrativ angelegtes Konto, serverseitige Autorisierung, Ownership-Konzept.
- [x] Grundlegende API-/Integrationstests, Healthcheck, Backup-/Restore-Runbook.
- [x] DE/EN-i18n-Technik entscheiden und Grundgerüst etablieren.

**Abnahme:** Private API über Login geschützt; App + DB per Compose reproduzierbar; Beispielentität persistiert über Container-Neustart; i18n-Testschirm in beiden Sprachen.

**Schritt 1, geprüft am 23.11.2026.** Release-Build der Backend-Solution im SDK-Container mit .NET 10.0.404 erfolgreich. Ein Integrationstest startet den API-Host und prüft für `GET /health/live` HTTP 200 mit leerem Antwortkörper. Der Angular-Produktionsbuild lief ebenfalls erfolgreich.

**Schritt 2, geprüft am 23.11.2026.** Compose startete die API und PostgreSQL 17 mit frischem benanntem Volume. Die API wendete die erste EF-Core-Migration an. Der automatisierte Test schrieb einen synthetischen Datensatz und las ihn nach Neuerstellung des DB-Containers wieder aus. Während des Datenbankstopps lieferten Readiness HTTP 503 und Liveness HTTP 200, nach dem Neustart lieferte Readiness wieder HTTP 200. Der Backend-Release-Build, der Liveness-Integrationstest und der Angular-Produktionsbuild waren erfolgreich.

**Schritt 3, geprüft am 24.11.2026.** Die [Caddy-Vorlage](../deploy/caddy/pathfinder.caddy) nutzt den bestehenden API-Loopback-Port. Im lokalen Test mit Caddy, API, PostgreSQL und vertrauenswürdig eingebundener lokaler Caddy-CA lieferte HTTP eine Weiterleitung (308) auf HTTPS. Über HTTPS antwortete Liveness mit 200 und Readiness mit 404. Direkt am lokalen API-Port lieferte Readiness weiterhin 200. Compose-Konfiguration, Backend-Release-Build, Liveness-Integrationstest und Angular-Produktionsbuild waren erfolgreich. Domain, Caddy-Betriebsort und öffentlicher Zertifikatstest bleiben Teil der Servereinrichtung. [HTTPS-Einrichtung](../backend/README.md#https-mit-caddy-auf-dem-linux-host)

**Schritt 4, geprüft am 24.11.2026.** ASP.NET Core Identity schützt die API standardmäßig. Anmeldung und Abmeldung verlangen einen CSRF-Token. Die Cookie-Sitzung läuft spätestens nach zwölf Stunden ab. Ein lokaler HTTPS-Test über Caddy und PostgreSQL bestätigte die Kontoanlage per CLI, die Ablehnung eines zweiten Kontos, die Sitzung nach Neuerstellung des API-Containers und den Widerruf der alten Sitzung nach Passwort-Reset. Alle fünf Backend-Integrationstests und der Angular-Produktionsbuild liefen erfolgreich. Das [Ownership-Konzept](ARCHITECTURE.md#ownership-für-private-ressourcen) dokumentiert die Besitzerprüfungen für kommende Fachendpunkte. Die Angular-Demo hat weiterhin keine Login-Maske. [Konto und HTTP-Vertrag](../backend/README.md#konto-einrichten-und-passwort-zurücksetzen)

**Schritt 5, geprüft am 24.11.2026.** Der [Backup- und Restore-Ablauf](../backend/BACKUP_RESTORE.md) ist dokumentiert. Der Compose-Test stellte einen synthetischen Datensatz und ein Identity-Konto in einem frischen PostgreSQL-Volume wieder her. Liveness und Readiness lieferten danach HTTP 200. Beim vorherigen Ausfall der Quelldatenbank lieferte Readiness HTTP 503 und Liveness HTTP 200. Alle sechs Backend-Integrationstests und der Angular-Produktionsbuild waren erfolgreich. Backup-Zeitplan und Aufbewahrung bleiben in OQ-15 offen.

**Schritt 6, geprüft am 25.11.2026.** Der Initiative-Tracker dient als DE/EN-Testschirm. Im Chrome-Test des Produktionsbuilds wechselten die UI-Texte, der Seitentitel und die Dokumentsprache bei der Sprachwahl. Die neun Demo-Teilnehmer und der aktive Zug blieben beim Umschalten erhalten. Nach einem Neuladen stellte der Browser die Sprachwahl wieder her. Bei 320 px Breite waren beide Sprachen ohne horizontales Scrollen bedienbar. Die Sprachwahl funktionierte über die Tastatur. Der Angular-Produktionsbuild, sieben Angular-Tests und sechs Backend-Integrationstests waren erfolgreich. [Technische Entscheidung](DECISIONS.md#d-027--ui-sprache-zur-laufzeit--25112026--v)

## M2 — Bibliothek

- [x] PC- und Monster-Modelle mit kampfrelevanten Feldern präzisieren. Die vorhandenen [Gesamtwerte](DOMAIN_MODEL.md#bibliotheksvorlagen-in-m2) genügen als Pflichtfelder für M2. OQ-05 folgt mit dem Zustandskatalog in M6.
- [x] CRUD und sicheres Archivieren/Löschen, owner-geschützte Endpunkte.
- [x] Angriffsdefinitionen und Vorlagenwerte; Import aus versioniertem JSON. [D-030](DECISIONS.md#d-030--versionierter-bibliotheksimport--25112026--f)
- [x] Responsive Formular-/Listen-UI in DE/EN, Tests und Datenvalidierung.

**Abnahme:** 3 PCs und Goblins/Ork anlegen, speichern, ändern, importieren, nach Neustart wieder öffnen.

**Grundmodell, geprüft am 25.11.2026.** Die EF-Migration `AddLibraryTemplates` ergänzt je eine Tabelle für PC- und Monstervorlagen. Der PostgreSQL-Test speicherte beide Typen über EF Core, las sämtliche Werte in einem neuen Kontext und prüfte Fremdschlüssel und Max-HP-Constraint. Besitzer, IDs und Kampfwerte blieben nach Neuerstellung des DB-Containers und nach Restore in ein frisches Volume erhalten. Der Angular-Produktionsbuild und sieben Frontend-Tests liefen erfolgreich. Elf Backend-Tests liefen im Standardlauf, der PostgreSQL-Test im Compose-Lauf. [Akzeptanzfälle des Grundmodells](REQUIREMENTS.md#fr-01-bibliothek-von-pcs-und-monstern)

**Bibliotheks-API, geprüft am 25.11.2026.** Beide Vorlagentypen unterstützen Anlegen, Listen, Lesen, Ändern, Archivieren, Wiederherstellen und endgültiges Löschen. Die Tests deckten Cookie-Sitzung, CSRF-Schutz, Besitzerisolation, Versionskonflikte und die Löschsperre mit einem PostgreSQL-Testverweis ab. Das Upgrade vorhandener Vorlagen erhielt IDs und Werte und ergänzte eine Version. 13 Backend-Tests liefen im Standardlauf, acht Tests im isolierten Compose-Lauf. Die Caddy-Konfiguration, der Angular-Produktionsbuild und sieben Frontend-Tests wurden erfolgreich geprüft. Die Anbindung echter Encounter-Referenzen nach D-028 folgt in M3. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-bibliothek)

**Angriffssequenzen, geprüft am 25.11.2026.** Monstervorlagen speichern geordnete Nah-, Fern- und natürliche Angriffe samt Krit- und Schadenswerten. Alte API-Clients können Grundwerte ändern und die Angriffe erhalten. Die Migration bestehender Vorlagen, der PostgreSQL-Containerwechsel und der Restore wurden geprüft. Der Angular-Produktionsbuild, sieben Frontend-Tests, 13 Backend-Tests im Standardlauf und neun Tests im isolierten Compose-Lauf waren erfolgreich. [Angriffssequenzen](../backend/README.md#angriffssequenzen)

**JSON-Import, geprüft am 25.11.2026.** Die API importiert kompakte oder formatierte JSON-Dokumente der Version 1 mit PC- und Monstervorlagen. PostgreSQL verhindert parallele Doppelimporte pro Konto. Automatisierte Tests bestätigten gemischte Importe mit Angriffssequenzen, die Ablehnung ungültiger Dokumente ohne Teildaten und die getrennte Verarbeitung desselben Dokuments für zwei Konten. Der Angular-Produktionsbuild, sieben Frontend-Tests, 14 Backend-Tests im Standardlauf und zwölf Tests im isolierten Compose-Lauf waren erfolgreich. Die Caddy-Konfiguration wurde validiert. [HTTP-Vertrag des Imports](../backend/README.md#versionierter-json-import)

**Bibliotheksoberfläche, geprüft am 25.11.2026.** Der Chrome-Test über HTTPS und Compose legte drei PCs und einen Goblin mit geordneter Angriffssequenz an. Er prüfte Änderungen, das Archiv, Wiederherstellung, die Bestätigung beim Löschen und den JSON-Dateiimport von Ork und Goblin-Späher. Ungültige Dateien und Wiederholungen wurden angezeigt. Beim Sprachwechsel und bei einem Versionskonflikt blieb der Formularentwurf erhalten. Nach Neustart der PostgreSQL-Testdatenbank ließen sich die Vorlagen wieder öffnen. Die Bedienung in DE/EN wurde bei 320 und 768 px sowie auf Laptop-Breite geprüft. Der Angular-Produktionsbuild, 13 Frontend-Tests, 14 Backend-Tests im Standardlauf und das gezielte Biome-Linting waren erfolgreich. [Bibliothek lokal starten](../README.md#bibliothek-mit-anmeldung)

## M3 — Encounter-Vorbereitung

- [x] Encounter aus PCs/Monstern zusammenstellen; Mengenfunktion Default 1.
- [x] Stabile einzelne Teilnehmerinstanzen mit Farbkennzeichnung und festen Nummern. [D-031](DECISIONS.md#d-031--nummern-und-farben-für-encounter-teilnehmer--25112026--f)
- [x] Bibliotheksreferenzen, feldweise Konfliktregel und Kopieren vorbereiteter Encounter zur Wiederverwendung. [D-028](DECISIONS.md#d-028--archivieren-und-löschen-von-bibliotheksvorlagen--25112026--f) · [D-032](DECISIONS.md#d-032--lokale-teilnehmerwerte-in-vorbereiteten-encountern--02122026--f)
- [x] Start-TP und temporäre TP je Teilnehmer, persistenter Kampfstart und erneutes Vorbereiten. [D-033](DECISIONS.md#d-033--kampfstart-und-erneutes-vorbereiten--02122026--f)

**Abnahme:** 3 PCs + 4 Goblins + 1 Ork; alle Goblins einzeln identifizierbar; Änderung einer Vorlage aktualisiert den vorbereiteten Encounter kontrolliert.

**Zusammenstellung, geprüft am 25.11.2026.** Der Chrome-Test über HTTPS legte einen Encounter mit drei PCs, vier Goblins und einem Ork an. Er prüfte die Standardmenge 1, den Sprachwechsel bei offener Eingabe, das Umbenennen, Wiederöffnen und einzelne Entfernen bei 320, 768 und 1280 px. Die PostgreSQL-Tests prüften acht verschiedene Teilnehmer-IDs, aktuelle Bibliothekswerte, Archivierung und Löschsperre über die realen Fremdschlüssel. Sie prüften außerdem Besitzerisolation, CSRF und konkurrierende Änderungen. 13 Frontend-Tests, Angular-Produktionsbuild, 15 Backend-Tests im Standardlauf, 15 Tests im Compose-Lauf und die Caddy-Validierung waren erfolgreich. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

**Teilnehmerkennzeichnung, geprüft am 25.11.2026.** Chrome zeigte acht verschiedene Standardfarben und die Nummern 1 bis 8. Eine frei gewählte Farbe blieb nach dem Wiederöffnen gespeichert. Beim Entfernen eines Goblins blieben IDs, Nummern und Farben der übrigen Figuren erhalten. Teilnehmer 9 erhielt wieder die erste Farbe. Der Farbeditor war bei 320, 768 und 1280 px auf Deutsch und Englisch bedienbar. PostgreSQL prüfte das Upgrade leerer und befüllter Encounters, die Validierung der Farbe, Besitzerisolation, CSRF und Versionskonflikte. 13 Frontend-Tests, Angular-Produktionsbuild, 15 Backend-Tests im Standardlauf und 15 Tests im Compose-Lauf waren erfolgreich. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

**Lokale Werte und Kopien, geprüft am 02.12.2026.** Chromium prüfte über HTTPS mit PostgreSQL zwei Goblins, lokale Werte und Hinweise nach Vorlagenänderungen, Kopieren, Rücksetzen in der Kopie und Wiederöffnen. Die Oberfläche wurde auf Deutsch und Englisch bei 320, 768 und 1280 px auf horizontales Überlaufen geprüft. PostgreSQL bestätigte das Upgrade vorhandener Teilnehmer, neue IDs in Kopien, erhaltene Archivverweise, Besitzerisolation, CSRF und die Ablehnung veralteter Versionen. Der Angular-Produktionsbuild, 14 Frontend-Tests, 15 Backend-Tests im Standardlauf und 17 Tests im isolierten Compose-Lauf einschließlich Backup und Restore waren erfolgreich. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

**Kampfstart, geprüft am 02.12.2026.** Chromium startete über HTTPS und PostgreSQL einen Encounter mit drei SCs, vier Goblins und einem Ork. Ein Goblin startete bei −2 TP und 4 temporären TP, ein anderer bei 0 TP. Der Test prüfte Neuladen, Wiederöffnen, Abschluss, Abbruch, Historie und frische Standardwerte beim erneuten Start. Startformular und Kampfansicht wurden auf Deutsch und Englisch bei 320, 768 und 1280 px geprüft. PostgreSQL bestätigte stabile Snapshots nach Änderungen an Vorlagen und Teilnehmerliste, Besitzer- und CSRF-Schutz sowie Duplikatschutz bei parallelen Starts und wiederholten Requests. Der Angular-Produktionsbuild, 15 Frontend-Tests, 16 Backend-Tests im Standardlauf, 20 Tests im isolierten Compose-Lauf und die Caddy-Validierung waren erfolgreich. [HTTP-Vertrag](../backend/README.md#http-vertrag-des-kampfstarts)

## M4 — Kampfablauf und zuverlässige Wiederaufnahme

- [x] Automatische NSC-Initiative, manuelle SC-Ergebnisse und PF1E-Regel für Gleichstände. [D-034](DECISIONS.md#d-034--nsc-initiative-beim-kampfstart--02122026--f)
- [x] Aktive Figur, Rundenzähler, Vor- und Zurückschalten, Anspringen, manuelle Zugfolge und Überraschungsrunde. [D-035](DECISIONS.md#d-035--manuelle-zugfolge--02122026--f)
- [x] Abwarten und Bereithalten mit manuellem Auslösen, gespeicherten Unterbrechungen und dynamischer Initiativefolge. [D-036](DECISIONS.md#d-036--abwarten-und-bereithalten-auslösen--02122026--f)
- [x] Initiative und Zugbefehle transaktional speichern. Laufende Kämpfe nach Schließen des Tabs aus der Encounter-Übersicht wieder öffnen.
- [x] Kampfprotokoll der bestätigten Zugbefehle mit Zeit, Runde und Figur. Duplikatschutz und manuelles Nachladen bei Versionskonflikten. [D-037](DECISIONS.md#d-037--versionskonflikte-im-kampf--02122026--f)
- [x] Kampf ausdrücklich pausieren und aus der Encounter-Übersicht am gespeicherten Stand fortsetzen. [FR-07.1](REQUIREMENTS.md#fr-07-kampf-speichern-protokoll-undo)

**Abnahme:** Kampfrunden inklusive Ready/Delay korrekt; Tab schließen/neu öffnen setzt am letzten bestätigten Stand fort.

**Initiative, geprüft am 02.12.2026.** Der deterministische Regeltest prüfte einen Dreiergleichstand mit erneutem Wurf nur für die verbliebenen Gleichstehenden. Im Browser erfasste der GM die Gesamtergebnisse für drei SCs und bestätigte die Initiative mit fünf automatisch gewürfelten NSCs. Ein zweiter Tab zeigte einen Versionskonflikt und übernahm nach dem Aktualisieren die gespeicherte Reihenfolge. Neuladen erhielt die Würfe. Ein neuer Kampf aus derselben Vorbereitung erhielt eigene Würfe. Die Oberfläche wurde auf Deutsch und Englisch bei 320, 768 und 1280 px geprüft. Der Angular-Produktionsbuild, 16 Frontend-Tests, 17 Backend-Tests im Standardlauf und 21 Tests im isolierten PostgreSQL-Compose-Lauf waren erfolgreich. [HTTP-Vertrag](../backend/README.md#initiative-bestätigen)

**Zugsteuerung, geprüft am 02.12.2026.** Chromium prüfte mit drei SCs und fünf NSCs den Übergang von der Überraschungsrunde in Runde 1, Vor- und Zurückschalten, Anspringen, manuelle Zugfolge und Wiederöffnen. Ein zweiter Tab zeigte einen Versionskonflikt und konnte den gespeicherten Stand nachladen. Beide Sprachen wurden bei 320, 768 und 1280 px geprüft. PostgreSQL bestätigte das Upgrade laufender und beendeter Bestandskämpfe sowie einen einzigen Zustandswechsel und Protokolleintrag bei wiederholtem Request. Der Angular-Produktionsbuild, 17 Frontend-Tests, 19 Backend-Tests im Standardlauf und 22 Tests im isolierten Compose-Lauf waren erfolgreich. [HTTP-Vertrag](../backend/README.md#zugbefehle)

**Abwarten und Bereithalten, geprüft am 02.12.2026.** Regeltests prüften den neuen Platz in der Folgerunde, das Verfallen am nächsten regulären Zug und verschachtelte Unterbrechungen. PostgreSQL prüfte das gespeicherte Bereithalten, das Fortsetzen nach Neuladen und die Wiederholung desselben Auslösebefehls. Chromium prüfte Aktion, Auslöser, Auslösen und Fortsetzen auf Deutsch und Englisch bei 320, 768 und 1280 px. Produktionsbuild, 17 Frontend-Tests, 23 Backend-Tests im Standardlauf und 23 Tests im isolierten PostgreSQL-Compose-Lauf waren erfolgreich. [HTTP-Vertrag](../backend/README.md#zugbefehle)

**Wiederaufnahme und Protokoll, geprüft am 02.12.2026.** Chromium öffnete einen laufenden Kampf nach Schließen des Tabs aus der Encounter-Übersicht am zuletzt bestätigten Zug. Ein veralteter Befehl im zweiten Tab wurde abgelehnt. Der GM konnte den aktuellen Stand gezielt laden. Das Protokoll zeigte Initiative, Zugwechsel und Abschluss auf Deutsch und Englisch bei 320, 768 und 1280 px. PostgreSQL prüfte Besitzerisolation, die laufende Liste nach dem Abschluss und das lückenlose Nachladen über 32 Befehle. Der Produktionsbuild, 17 Frontend-Tests, 23 Backend-Tests im Standardlauf und 23 Tests im isolierten PostgreSQL-Compose-Lauf waren erfolgreich. [HTTP-Vertrag](../backend/README.md#laufende-kämpfe-und-kampfprotokoll)

**Pausieren und Fortsetzen, geprüft am 09.12.2026.** Chrome prüfte den Produktionsbuild mit echter API und PostgreSQL über HTTPS auf Deutsch und Englisch bei 320, 768 und 1280 px. Der Browserdurchlauf deckte die Pause vor Initiativebestätigung, die Rückkehr über die Encounter-Übersicht, die erhaltene aktive Figur, die Reihenfolge im Log und die wieder verfügbare Rücknahme ab. Der Integrationstest prüft zusätzlich Besitz und CSRF, konkurrierende Wiederholungen, gesperrte Spielbefehle und Kampfstarts sowie die erhaltenen TP, Zustände und Zugunterbrechungen. Der Angular-Produktionsbuild, 18 Frontend-Tests, 44 Backend-Tests im Standardlauf und 30 Tests im isolierten PostgreSQL-Lauf waren erfolgreich. Der Compose-Lauf prüfte auch Backup und Restore in einem separaten Projekt. [Akzeptanzfälle](REQUIREMENTS.md#fr-07-kampf-speichern-protokoll-undo) · [HTTP-Vertrag](../backend/README.md#kampf-pausieren-und-fortsetzen)

## M5 — Kampfaktionen, HP, Undo

- [x] Aktuelle/maximale/temporäre/negative HP, Heilung und direkter HP-Editor.
- [x] PC-Aktion: ein Ziel, bestätigter Schaden und/oder manuell verwalteter Zustand (D-040).
- [x] NPC-Aktion: Vorschau, Korrektur von Angriffs- und Bestätigungswürfen, Angriffsbonus und Gesamtschaden sowie Bestätigung einer Sequenz gegen ein Ziel (D-038).
- [x] Ein Ziel je NSC-Angriffsschritt mit gemeinsamer Prüfung aller TP-Änderungen. [D-042](DECISIONS.md#d-042--ein-ziel-je-nsc-angriffsschritt--09122026--f)
- [ ] NSC-Sonderfälle nach Klärung der verbleibenden Punkte aus OQ-03.
- [x] Jüngsten Kampfbefehl rückgängig machen, inklusive exakter Wiederherstellung und eigenem Protokolleintrag (D-039).
- [x] Regeltests für Angriff, Krits, Schaden und Undo sowie Browserprüfung des M5-Kernablaufs bei Smartphone-, Tablet- und Laptop-Breite.

**TP-Editor (07.12.2026).** Nach der Initiativebestätigung öffnet ein Klick auf die TP einer Figur den Editor. Schaden, Heilung und manuelle Korrekturen werden mit Ziel und beiden TP-Ständen protokolliert. [Akzeptanzfälle](REQUIREMENTS.md#fr-04-hp-heilung-und-kampfunfähigkeit)

**SC-Schaden (08.12.2026).** Im Zug eines SC kann der GM eine andere Figur auswählen und gemeldeten Schaden bestätigen. Das Protokoll nennt die handelnde Figur und das Ziel. Aktionen gegen sich selbst und Aktionen außerhalb des aktuellen Zugs bleiben offen. [Akzeptanzfälle](REQUIREMENTS.md#fr-05-angriff--schaden--würfelengine) · [Offene Fragen](OPEN_QUESTIONS.md)

Der Angular-Produktionsbuild, 17 Frontend-Tests, 35 Backend-Tests im .NET-10-SDK-Container und 25 Tests im isolierten PostgreSQL-Lauf waren erfolgreich. Der Compose-Lauf prüfte auch Backup und Restore. Chrome prüfte Zielwahl, Abbruch, Wiederholung nach einem Speicherfehler und Protokoll mit simulierten API-Antworten auf Deutsch und Englisch bei 320, 768 und 1280 px.

**NSC-Angriffsvorschau (08.12.2026).** Der GM wählt im Zug eines NSC eine modellierte Sequenz und eine andere Figur als Ziel. Die Vorschau würfelt die gespeicherten Schritte in Reihenfolge und zeigt RK, Kritbestätigung und Schadensanteile. Sie arbeitet lesend. [Akzeptanzfälle](REQUIREMENTS.md#fr-05-angriff--schaden--würfelengine) · [HTTP-Vertrag](../backend/README.md#nsc-angriffsvorschau)

**NSC-Bestätigung (08.12.2026).** Der GM kann den Gesamtschaden korrigieren, die TP-Änderung für das Ziel prüfen und den Angriff bestätigen. Das private Protokoll speichert das bestätigte Ergebnis. Der Integrationstest deckt die lesende Prüfung, die Bindung an die Kampfversion und die parallele Wiederholung ab. [D-038](DECISIONS.md#d-038--nsc-angriff-bestätigen-und-protokollieren--08122026--f) · [Akzeptanzfälle](REQUIREMENTS.md#fr-05-angriff--schaden--würfelengine)

**Undo (08.12.2026).** Im Protokoll kann der GM den jüngsten rücknehmbaren Befehl einmal zurücknehmen. Das Backend stellt je nach Befehl beide TP-Vorräte, den vorherigen Zugstand oder den vorherigen Zustandssatz wieder her und erzeugt einen Protokolleintrag. Der Integrationstest deckt einen unterbrechenden Zug, beide TP-Vorräte, parallele Wiederholungen und ältere Logeinträge ab. [D-039](DECISIONS.md#d-039--jüngsten-kampfbefehl-rückgängig-machen--08122026--f) · [HTTP-Vertrag](../backend/README.md#jüngsten-kampfbefehl-rückgängig-machen)

**NSC-Wurfkorrektur (08.12.2026).** Der GM kann pro Angriff den Angriffs-W20, Bestätigungs-W20 und Gesamtbonus korrigieren. Die Vorschau berechnet den betroffenen Treffer, Krit und Schaden neu und behält die übrigen Würfe bei. [Akzeptanzfälle](REQUIREMENTS.md#fr-05-angriff--schaden--würfelengine) · [HTTP-Vertrag](../backend/README.md#nsc-angriffsvorschau)

**Ziel je NSC-Angriffsschritt (09.12.2026).** Der GM kann ein gemeinsames Ziel vorgeben und einzelne Schritte umleiten. Die Prüfung zeigt den korrigierbaren Gesamtschaden je Ziel und beide TP-Vorräte. Bestätigung und Undo speichern die Ergebnisse aller Ziele gemeinsam. Der PostgreSQL-Test prüft individuelle RK, wiederholte Zielzuweisungen, unveränderte Würfe bei Korrekturen, veraltete Prüfnachweise, parallele Wiederholung und Undo. Chrome prüfte Vorschau, Wechsel der Zielzuordnung, Abbruch, Bestätigung, Protokoll und Rücknahme mit echter API und PostgreSQL über HTTPS auf Deutsch und Englisch bei 320, 768 und 1280 px. Der Produktionsbuild, 21 Frontend-Tests, 44 Backend-Tests im Standardlauf und 31 Tests im isolierten PostgreSQL-Lauf waren erfolgreich. Der Compose-Lauf prüfte auch Backup und Restore. [Akzeptanzfälle](REQUIREMENTS.md#fr-05-angriff--schaden--würfelengine) · [HTTP-Vertrag](../backend/README.md#nsc-angriff-bestätigen)

**Grundlage für Kampfzustände (08.12.2026).** Der Kampf-Snapshot kann Zustände speichern, anzeigen, entfernen und eine Entfernung rückgängig machen. Der API-Test verwendet einen synthetischen gespeicherten Zustand. [Datenmodell](DOMAIN_MODEL.md#gespeicherte-kampfzustände)

**SC-Aktion mit Zustand (08.12.2026).** Im SC-Dialog können Erschüttert oder Kränkelnd allein oder zusammen mit Schaden für dasselbe Ziel bestätigt werden. Der Integrationstest deckt die gemeinsame Speicherung und Rücknahme, doppelte Requests und eine Aktion ohne Schaden ab. [D-040](DECISIONS.md#d-040--sc-aktion-mit-manuell-verwalteten-zuständen--08122026--f) · [HTTP-Vertrag](../backend/README.md#sc-aktion-mit-zustand)

**Abnahme:** Gesamter Beispielkampf spielbar, beliebiger NPC-Schadenswert vor Bestätigung korrigierbar; Abbruch ohne Zustandsänderung; Undo stellt konsistent wieder her.

## M6 — Conditions und Zeitautomatik

- [x] Angriffs- und Rettungswurf-Mali für Erschüttert und Kränkelnd aus den gespeicherten Gesamtwerten berechnen (D-041).
- [x] Zustandsdauer für Erschüttert und Kränkelnd anhand von Rundenzahl und Zugbezug automatisch beenden. [D-043](DECISIONS.md#d-043--zustandsdauer-mit-zugbezug--09122026--f) · [D-046](DECISIONS.md#d-046--erreichte-zuggrenzen-für-den-zustandsablauf--09122026--f)
- [x] Waffenschadensanteile separat erfassen und den Malus durch Kränkelnd ableiten. [D-044](DECISIONS.md#d-044--waffenschaden-bei-kränkelnd--09122026--f)
- [x] Alle 34 Zustände des PF1E-Grundregelwerks in DE/EN erfassen. Direkte Kampfwertänderungen und manuell zu prüfende Sonderfälle sind im [Domänenmodell](DOMAIN_MODEL.md#zustandskatalog-des-grundregelwerks) abgegrenzt.
- [ ] **Zustands-Popup je Kampffigur.** Ein hervorgehobener Button an einer Figur mit aktivem Zustand öffnet per Klick, Touch oder Tastatur ein Popup. Es listet die aktiven Zustände dieser Figur einschließlich bestätigtem Verletzungsstatus auf und erklärt jeden Zustand in der gewählten Sprache. Öffnen und Schließen erhalten den Kampfstand.
- [x] Statusvorschläge für Kampfunfähigkeit, Sterben und Tod anhand erfasster Werte einschließlich Konstitution. Der GM bestätigt oder korrigiert. [D-045](DECISIONS.md#d-045--statusvorschläge-auf-basis-der-konstitution--09122026--f)

**Grundregelwerkskatalog (10.12.2026).** Geprüft wurden Angriff und Kritbestätigung, RK je Angriffsart, kombinierte Furcht- und Haltegriffzustände sowie das Setzen eines Zustands bei der aktiven Figur einschließlich Wiederholung und Undo. Erfolgreich waren der Angular-Produktionsbuild, 23 Angular-Tests, 48 Backend-Regel- und Integrationstests im Standardlauf und 35 Tests mit PostgreSQL sowie Backup und Restore. Chromium prüfte Auswahl, Bestätigung und Anzeige mit simulierten API-Antworten auf Deutsch und Englisch bei 320, 768 und 1280 px.

**Zustandsmali (08.12.2026).** Der Server berücksichtigt Erschüttert und Kränkelnd im Angriff, bei der Kritbestätigung und in den angezeigten Rettungswurf-Modifikatoren. Der GM kann den Angriffsbonus korrigieren. Waffenschaden und Dauer werden manuell geführt. Die Regel- und Integrationstests prüfen die Addition, die Korrektur und die Neuberechnung nach Undo. [D-041](DECISIONS.md#d-041--angriffs--und-rettungswurf-mali-aus-zuständen--08122026--f) · [HTTP-Vertrag](../backend/README.md#wirksame-rettungswurf-modifikatoren)

**Zustandsdauer und Waffenschaden (09.12.2026).** Bei befristeten Zuständen legt der GM Rundenzahl, Bezugsfigur und Zugbeginn oder Zugende fest. Ein Zugbefehl protokolliert die dabei abgelaufenen Zustände. Undo stellt sie beim Rücknehmen dieses Befehls wieder her. In der Monstervorlage kann der GM einen Waffenschadensanteil pro Angriff kennzeichnen. Die Vorschau berücksichtigt Kränkelnd an diesem Anteil und kennzeichnet unbestimmte Fälle für die manuelle Prüfung. Chrome prüfte beide Abläufe mit echter API und PostgreSQL über HTTPS auf Deutsch und Englisch bei 320, 768 und 1280 px. Der Angular-Produktionsbuild, 21 Frontend-Tests, 46 Backend-Tests im Standardlauf und 33 Tests im PostgreSQL-Compose-Lauf einschließlich Backup und Restore waren erfolgreich. [Akzeptanzfälle](REQUIREMENTS.md#fr-06-zustände-und-zeitliche-effekte)

**Verletzungsstatus (10.12.2026).** Der GM erfasst die Konstitution je Kampffigur und bestätigt oder korrigiert den TP-basierten Vorschlag. Der PostgreSQL-Test prüft Wiederöffnen, Wiederholung, Korrektur, Protokoll und Undo. Erfolgreich waren der Angular-Produktionsbuild, 23 Frontend-Tests, 46 Backend-Tests im Standardlauf und 34 Tests mit PostgreSQL einschließlich separatem Backup/Restore. Chromium prüfte mit simulierten API-Antworten die Korrektur von „Tot“ auf „Stabil“ und die ausdrückliche Bestätigung bei 320, 768 und 1280 px auf Deutsch und Englisch.

**Abnahme:** Definierter Zustand verändert einen berechneten Kampfwert testbar und läuft genau zum richtigen Zeitpunkt aus.

### Gemeinsame Verifikation von M5 und M6

Am 08.12.2026 liefen der Angular-Produktionsbuild, 17 Frontend-Tests, 44 Backend-Tests im .NET-10-SDK-Container und 29 Tests im isolierten PostgreSQL-Lauf erfolgreich. Der Build lief nach einer Korrektur am Platzhalter für den optionalen Kritbestätigungswurf. Biome prüfte sechs Frontend-Dateien. Der Compose-Lauf prüfte auch Backup und Restore.

Chrome prüfte den Produktionsbuild über einen lokalen HTTPS-Proxy mit echter API und einer isolierten PostgreSQL-Datenbank. Auf Deutsch und Englisch bei 320, 768 und 1280 px wurden Kampfstart, Initiative, SC-Aktionen mit und ohne Schaden, Zustandsmali, NSC-Wurfkorrektur und Bestätigung, Undo, Wiederöffnen und Historie geprüft. Weitere Szenarien umfassten den TP-Editor, das manuelle Entfernen eines Zustands, Bereithalten mit Unterbrechung, das Laden nach einem Versionskonflikt sowie Anmeldung und Abmeldung. Der Browserdurchlauf verwendete synthetische Daten.

## M7 — Spieltisch-Härtung und Release-1-Abnahme

- [x] Kompakte Figurenliste für Smartphone und Tablet, kontrastreiche Teilnehmernummern und ausreichend große Touchflächen. [FR-08](REQUIREMENTS.md#fr-08-ui--bedienung--mehrsprachigkeit)
- [x] An- und Abmeldung, Rückkehr zur privaten Ansicht und Fehlerfeedback auf Deutsch und Englisch. [FR-08](REQUIREMENTS.md#fr-08-ui--bedienung--mehrsprachigkeit)
- [ ] Sichere Docker-Produktionskonfiguration, Backup/Restore-Test und Migrationsstrategie.
- [ ] Umfangreiche End-to-End-Sitzung mit gespeichertem und wieder aufgenommenem Kampf.

**Figurenliste, geprüft am 09.12.2026.** Die Kampfzeile zeigt die aktuelle Initiative, normale RK und beide TP-Vorräte. Temporäre TP erscheinen bei einem Wert über null. Würfeldetails und weitere Verteidigungswerte lassen sich mit Touch oder Tastatur öffnen. Die Teilnehmernummer steht in der Vorbereitung, im Startformular und im Kampf auf einer kontrastreichen Fläche neben der gespeicherten Farbe. Chrome prüfte den Produktionsbuild über HTTPS mit isolierter API und PostgreSQL auf Deutsch und Englisch bei 320, 768 und 1280 px. Der Durchlauf deckte gleichnamige Gegner mit weißen und schwarzen Markern, den Sprachwechsel bei geöffneten Details, die Touchflächen, den TP-Editor und das Anspringen einer bestimmten Figur ab. Der Angular-Produktionsbuild, 19 Frontend-Tests und 44 Backend-Tests im Standardlauf waren erfolgreich. [Akzeptanzfälle](REQUIREMENTS.md#fr-08-ui--bedienung--mehrsprachigkeit)

**Sitzung und Fehlerfeedback, geprüft am 09.12.2026.** Chrome prüfte den Produktionsbuild über HTTPS mit isolierter API und PostgreSQL auf Deutsch und Englisch bei 320, 768 und 1280 px. Der Durchlauf deckte die Ablehnung anonymer Kampf- und Protokollanfragen, die Abmeldung in einem anderen Tab, die erneute Anmeldung mit Rückkehr zum selben Kampf oder Encounter und das Entfernen der privaten Bibliotheksdaten aus der Ansicht ab. Eine im Browser simulierte verlorene Speicherantwort nach erfolgreicher Verarbeitung führte zu einem Hinweis. Die Wiederholung derselben Request-ID erzeugte genau einen Protokolleintrag. Ein Versionskonflikt erforderte das ausdrückliche Nachladen. Der Angular-Produktionsbuild, 21 Frontend-Tests und 44 Backend-Tests im Standardlauf waren erfolgreich. [Akzeptanzfälle](REQUIREMENTS.md#fr-08-ui--bedienung--mehrsprachigkeit)

**Abnahme:** Vollständiger Durchlauf von Encounter-Vorbereitung bis Kampfende mit Mobilgerät, ohne verlorene bestätigte Aktionen.

## Release 1 anschließend (nicht Bestandteil der Abnahme)

Begegnungsgenerator, Battlemaps/Dungeonmaps, Fremdstatblock-Parser, öffentliches Multi-User-Onboarding, Abrechnung und SaaS-Admin, Offline-Funktion.

## Definition of Done für jedes Arbeitspaket

- [ ] Akzeptanzfälle erfolgreich und ohne Regression.
- [ ] Build/Test-Läufe tatsächlich ausgeführt; Ergebnisse dokumentiert.
- [ ] Fachliche Änderungen in Requirements/Domain Model nachgezogen.
- [ ] Backend-Migrationen/API-Verträge bei Bedarf aktualisiert.
- [ ] Sicherheit, Besitzerisolation, DE/EN und mobile Bedienbarkeit entsprechend Betroffenheit geprüft.
- [ ] Kein irrelevanter Refactor; nachvollziehbarer Diff und Commit.
