# Mit Codex auf einem anderen Rechner weiterarbeiten

**Stand 10.12.2026.** M0 bis M4 sind abgeschlossen, einschließlich ausdrücklichem Pausieren und Fortsetzen. Der M5-Kernablauf sowie Zustandsmali, automatische Abläufe, Waffenschaden bei Kränkelnd und Verletzungsstatus aus M6 sind umgesetzt. [Roadmap](ROADMAP.md)

Aus M7 sind die mobile Figurenliste, die erneute Anmeldung mit Rückkehr zur privaten Ansicht und das Fehlerfeedback geprüft. [Verifikation](ROADMAP.md#m7--spieltisch-härtung-und-release-1-abnahme)

## Repository übernehmen

Klone das Repository auf dem anderen Rechner oder öffne deinen vorhandenen Checkout. Prüfe bei einem vorhandenen Checkout zuerst `git status --short` und sichere eigene Änderungen, falls welche vorliegen. Aktualisiere anschließend `main`.

```sh
git switch main
git pull --ff-only origin main
git log -5 --oneline
```

Öffne den Repository-Root in Codex. Dort liegen [`AGENTS.md`](../AGENTS.md), `compose.yaml` und die beiden Arbeitsverzeichnisse `frontend/` und `backend/`. Die Lesereihenfolge führt durch Ziele, Anforderungen, Architektur und Arbeitsregeln. [Lesereihenfolge](../README.md#lesereihenfolge)

### Prompt für die neue Codex-Session

```text
Arbeite im Repository Pathfinder Elements weiter. Lies AGENTS.md, die Übergabe
in docs/CODEX_START_PROMPT.md und die dort verlinkten Anforderungen, Entscheidungen,
offenen Fragen und Roadmap. Prüfe mit git status und git log den tatsächlichen Stand.

TP-Editor, SC-Aktion, NSC-Zielwahl je Angriffsschritt und gemeinsames Undo sind umgesetzt.
Erschüttert und Kränkelnd wirken auf Angriffs- und Rettungswürfe und können
mit Zugbezug ablaufen. Kränkelnd wirkt auf gekennzeichneten Waffenschaden.
Offene Kämpfe lassen sich ausdrücklich pausieren und fortsetzen.
Beachte die Entscheidungen D-042 bis D-045 zu Angriffszielen, Laufzeiten,
Waffenschaden bei Kränkelnd und Statusvorschlägen bei kritischen TP.
Führe die Tests aus und aktualisiere die Roadmap. Arbeite auf Deutsch.
```

## Umgesetzter Stand

| Bereich | Was bereits funktioniert |
| --- | --- |
| M1 · Infrastruktur | ASP.NET Core 10, EF Core und PostgreSQL 17 über Docker Compose. Migrationen beim API-Start, Liveness und Readiness, HTTPS-Proxy, private Cookie-Anmeldung für ein administrativ angelegtes Konto, CSRF-Schutz und PostgreSQL-Backup mit Restore-Test. Der Angular-Client unterstützt Deutsch und Englisch. |
| M2 · Bibliothek | Unter `/library` verwaltet ein angemeldeter GM PC- und Monstervorlagen samt Kampfwerten und geordneten Monsterangriffen. Unterstützt werden Bearbeiten, Archivieren, Wiederherstellen, Löschen und atomarer JSON-Import der Version 1. Besitzerprüfung und Versionsprüfung greifen serverseitig. |
| M3 · Zusammenstellung | Unter `/encounters` lassen sich Vorbereitungen anlegen, umbenennen und wieder öffnen. PCs werden einzeln hinzugefügt, Monster standardmäßig mit Menge 1. Jede Figur hat eine eigene Teilnehmer-ID und lässt sich einzeln entfernen. Namen, Maximal-TP und Archivstatus werden beim Lesen aus der Vorlage übernommen. |
| M3 · Kennzeichnung | Teilnehmer erhalten feste Nummern je Encounter und eine kräftige Standardfarbe. Die Palette wiederholt sich nach acht Einträgen. Jede Farbe lässt sich einzeln ändern und speichern. Entfernen hinterlässt eine Nummernlücke. Die Migration `AddEncounterParticipantMarkers` vergibt Nummern und Farben auch für Bestandsdaten. |
| M3 · Lokale Werte und Kopien | Name und maximale TP lassen sich pro Teilnehmer überschreiben und einzeln auf den Vorlagenwert zurücksetzen. Ändert sich ein lokal überschriebenes Feld in der Bibliothek, zeigt die Teilnehmerliste den aktuellen Vorlagenwert. Vorbereitete Encounter lassen sich mit neuen IDs unter einem eigenen Namen kopieren. Kennzeichnung, lokale Werte und Bibliotheksverweise werden übernommen. |
| M3 · Kampfstart | Start-TP und temporäre TP sind pro Teilnehmer einstellbar. Der Start speichert einen unabhängigen Snapshot. Ein laufender Kampf kann wieder geöffnet werden. Abschluss und Abbruch bleiben in der Historie und erlauben einen neuen Start aus derselben Vorbereitung. |
| M4 · Initiative | Beim neuen Kampf würfelt die API die NSC-Initiative. Der GM erfasst die gemeldeten SC-Gesamtergebnisse. Die Bestätigung speichert die Startreihenfolge samt Entscheidungswürfen. Wiederöffnen erhält Würfe und Reihenfolge. |
| M4 · Zugsteuerung | Runde, aktive Figur und aktuelle Zugfolge sind gespeichert. Der GM kann vor- und zurückschalten, Figuren anspringen und frei umsortieren. Eine Überraschungsrunde lässt sich bei der Initiative mit teilnahmeberechtigten Figuren festlegen. Das Protokoll erfasst bestätigte Zugänderungen. |
| M4 · Abwarten und Bereithalten | Der GM löst beide Aktionen manuell aus. Bereithalten speichert Aktion und Auslöser. Auslösen verschiebt die Initiative. Beim Wiederöffnen bleiben ausstehende Aktionen und unterbrochene Züge erhalten. |
| M4 · Wiederaufnahme und Protokoll | Die Encounter-Übersicht verlinkt aktive und pausierte Kämpfe. Die Kampfansicht pausiert und setzt den gespeicherten Kampf fort und protokolliert beide Übergänge. Sie zeigt bestätigte Zugbefehle und lädt ältere Einträge nach. Bei einem Konflikt lädt der GM den aktuellen Stand ausdrücklich. |
| M5 · Manueller TP-Editor | Nach bestätigter Initiative kann der GM je Figur Schaden, Heilung und TP-Korrekturen bestätigen. Der TP-Stand und der Eintrag mit Ziel und beiden TP-Ständen werden zusammen gespeichert. |
| M5 · SC-Aktion | Während des Zugs eines SC kann der GM für eine andere Figur Schaden, einen Zustand oder beides bestätigen. Der Startkatalog umfasst Erschüttert und Kränkelnd. Das Protokoll erfasst beide Änderungen, die sich gemeinsam rückgängig machen lassen. |
| M5 · NSC-Angriff | Während des Zugs eines NSC wählt der GM eine gespeicherte Sequenz und je Schritt eine andere Figur. Er kann die W20-Werte und den Angriffsbonus je Schritt sowie den Gesamtschaden je Ziel korrigieren. Die gemeinsame Bestätigung schreibt alle zuvor geprüften TP-Änderungen ins private Protokoll. |
| M5 · Undo | Der GM kann im laufenden Kampf den jüngsten rücknehmbaren Protokolleintrag einmal zurücknehmen. Das Log referenziert den ursprünglichen Befehl. |
| Kampfzustände · Manuelle Verwaltung | Gespeicherte Zustände gehören zur Kampffigur und erscheinen neben den TP. Der GM entfernt sie manuell. Entfernen und Undo verwenden denselben Protokollpfad. |
| M6 · Zustandsmali und Laufzeit | Erschüttert und Kränkelnd wirken auf NSC-Angriffe, Kritbestätigungen und Rettungswürfe. Der GM kann den automatischen Ablauf am Zugbeginn oder Zugende einer Bezugsfigur einstellen. Kränkelnd wirkt automatisch auf gekennzeichneten Waffenschaden. |

Archivierte Bibliotheksvorlagen fehlen in der Neuauswahl und bleiben in bestehenden Vorbereitungen und deren Kopien nutzbar. Die restriktiven Fremdschlüssel sind in PostgreSQL vorhanden und blockieren endgültiges Löschen, solange ein Teilnehmer die Vorlage referenziert. Schreibzugriffe auf gespeicherte Vorbereitungen erfordern den aktuellen `ETag` als `If-Match` sowie Sitzung und CSRF-Token. [Datenmodell](DOMAIN_MODEL.md#vorbereitete-encounter-in-m3) · [HTTP-Verträge](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

| Stelle im Code | Einstieg |
| --- | --- |
| Backend | [`Combats/`](../backend/src/PathfinderElements.Api/Combats), [`Encounters/`](../backend/src/PathfinderElements.Api/Encounters), [`Library/`](../backend/src/PathfinderElements.Api/Library), [`Access/`](../backend/src/PathfinderElements.Api/Access), [`Persistence/Migrations/`](../backend/src/PathfinderElements.Api/Persistence/Migrations) |
| Frontend | [`combats/`](../frontend/src/app/combats), [`encounters/`](../frontend/src/app/encounters), [`library/`](../frontend/src/app/library), [`i18n/`](../frontend/src/app/i18n) |
| Tests | [`LibraryApiTests.Encounters.cs`](../backend/tests/PathfinderElements.Api.IntegrationTests/LibraryApiTests.Encounters.cs), [`LibraryTemplateTests.cs`](../backend/tests/PathfinderElements.Api.IntegrationTests/LibraryTemplateTests.cs), [Compose-Persistenztest](../backend/scripts/test-persistence.sh) |

Die Code-Commits umfassen `e69a72e` für die Zusammenstellung und die Fremdschlüssel, `e611dae` für den Test stabiler Teilnehmer-IDs, `ebef34c` für die Kennzeichnung und `68a2880` für lokale Werte und Kopien. Die fachlichen Entscheidungen sind unter [D-028 bis D-033](DECISIONS.md#d-028--archivieren-und-löschen-von-bibliotheksvorlagen--25112026--f) festgehalten.

## Nächste Arbeit

Die Statusvorschläge anhand der Konstitution aus D-045 sind umgesetzt. Der vollständige PF1E-Grundregelwerkskatalog ist in der Figurenansicht verfügbar. Als nächster UI-Punkt in M6 ist das Zustands-Popup je Figur mit deutschen und englischen Erklärungen eingeplant. In M7 ist die Produktionskonfiguration mit Backup, Restore und Migrationsstrategie offen. Die offenen NSC-Sonderfälle stehen in den Fragen zur fachlichen Umsetzung. Der Tracker unter `/` dient weiterhin als Demo. [Entscheidungen](DECISIONS.md#d-045--statusvorschläge-auf-basis-der-konstitution--09122026--f) · [Roadmap](ROADMAP.md#m6--conditions-und-zeitautomatik) · [Offene Fragen](OPEN_QUESTIONS.md)

## Anwendung am neuen Rechner starten

Der dokumentierte lokale Compose-Start wurde unter Linux geprüft. Für das Frontend wurde Node.js 22.17 mit npm 10.9 verwendet. Der Backend-Container bringt die .NET-10-Laufzeit mit. Für native Backend-Tests braucht der Rechner ein .NET-10-SDK. `npm ci` läuft aus `frontend/`, wo das versionierte Lockfile liegt.

Für eine vorhandene lokale `.env` bietet `./start.sh` einen gemeinsamen Start von Compose und Angular über HTTPS. Bei der Ersteinrichtung sind die folgenden manuellen Schritte einschließlich Kontoanlage hilfreich. [Lokaler Start](../README.md#bibliothek-mit-anmeldung)

1. Lege im Repository-Root für ein frisches Datenbank-Volume die lokale `.env` mit `POSTGRES_PASSWORD` an und starte Compose. Bei einem vorhandenen Volume verwende dessen Datenbankpasswort. Erst nach erfolgreichem Start lässt sich die Proxy-IP am API-Container ermitteln. [Compose einrichten](../backend/README.md#lokale-entwicklung-mit-compose)
2. Setze für das lokale HTTPS-Frontend `AUTH_TRUSTED_PROXY` auf die Verbindungsquelle aus Sicht des API-Containers. Beim getesteten Linux-Setup ist das das Gateway der Compose-Bridge. Lege ein Anwendungskonto per CLI an, wenn du mit einer frischen leeren Datenbank startest. Das Konto und sein Passwort dienen dem Browser-Login. [Proxy und HTTPS-Frontend](../README.md#bibliothek-mit-anmeldung) · [Konto einrichten](../backend/README.md#konto-einrichten-und-passwort-zurücksetzen)
3. Starte in `frontend/` mit `npm ci` und `npm run start:library`. Öffne [die Bibliothek](https://localhost:4200/library), melde dich an und wechsle im Menü zu [Encounters](https://localhost:4200/encounters). Wenn Compose einen anderen API-Port als 5080 verwendet, übergib denselben Port beim Frontend-Start als `PATHFINDER_API_PORT`.

Wenn `docker compose` wegen `POSTGRES_PASSWORD` abbricht, richte zuerst die lokale `.env` im Repository-Root ein und starte Compose. Danach zeigt `docker compose ps -q api` die Container-ID. Bei `400` von `/api/auth/csrf` über das HTTPS-Frontend prüfe `AUTH_TRUSTED_PROXY` und ob die API nach der Änderung neu gestartet wurde.

### Vorhandene lokale Daten mitnehmen

Git überträgt Quellcode, Migrationen und Dokumentation. `.env`, PostgreSQL-Volume, Sitzungsschlüssel und die Browser-Sprachwahl gehören zur jeweiligen lokalen Umgebung. Wenn du deine angelegten Vorlagen, Encounters und das Anwendungskonto mitnehmen willst, erstelle auf dem bisherigen Rechner einen PostgreSQL-Dump und stelle ihn in einem frischen Compose-Projekt auf dem Zielrechner wieder her. Der Dump enthält auch Passwort-Hashes und gehört in einen geschützten Übertragungsweg. Mit einem neuen Schlüsselvolume meldest du dich erneut an. [Backup und Restore](../backend/BACKUP_RESTORE.md)

Verwende für den wiederhergestellten Stack denselben Projektnamen bei den nachfolgenden Compose-Befehlen. `docker compose -p <Projektname> port api 8080` zeigt den Host-Port. Diesen gibst du beim Frontend-Start als `PATHFINDER_API_PORT` an, falls der Restore einen dynamischen Port verwendet.

## Verifikation

Für den gemeinsamen M5/M6-Stand liefen 17 Angular-Tests, der Produktionsbuild, 44 Backend-Tests im .NET-10-SDK-Container sowie 29 Tests im isolierten PostgreSQL-Lauf einschließlich Backup und Restore. Chrome prüfte den Produktionsbuild mit echter API und PostgreSQL über HTTPS bei 320, 768 und 1280 px auf Deutsch und Englisch. [Verifikation in der Roadmap](ROADMAP.md#gemeinsame-verifikation-von-m5-und-m6)

Für den TP-Editor in M5 liefen 17 Angular-Tests, der Produktionsbuild, 35 Backend-Tests im Standardlauf und 24 Tests im isolierten PostgreSQL-Lauf einschließlich des parallelen Schadensbefehls. Backup und Restore wurden geprüft. Chromium prüfte den Editor mit simulierten API-Antworten in DE und EN bei 320, 768 und 1280 px.

Zum Abschluss von M4 liefen der Angular-Produktionsbuild, 17 Frontend-Tests, 23 Backend-Tests im Standardlauf und 23 Tests im isolierten Compose-Lauf erfolgreich. Der Chromium-Test über HTTPS prüfte Kampfprotokoll, Wiederaufnahme nach Schließen des Tabs und das manuelle Laden nach einem Konflikt auf Deutsch und Englisch bei 320, 768 und 1280 px.

| Prüfung | Befehl |
| --- | --- |
| Frontend aus `frontend/` | `npm test` sowie `npm run build -- --configuration production` |
| Backend aus `backend/` | `dotnet test PathfinderElements.slnx --configuration Release` |
| PostgreSQL und Restore aus dem Repository-Root | `bash backend/scripts/test-persistence.sh` |

Der Produktionsbuild lädt Schriftdateien von Google Fonts. PostgreSQL-Tests werden im Backend-Standardlauf ohne Testdatenbank übersprungen und im isolierten Compose-Lauf ausgeführt. [Build, Lint und Tests](../README.md#build-lint-und-tests)
