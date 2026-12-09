# Pathfinder Elements — Projektspezifikation v0.2

**Stand:** 19.11.2026 · **Status:** Arbeitsfassung, fachliche Anforderungen weitgehend abgestimmt · **Regelwerk:** Pathfinder First Edition (PF1E)

Die Angular-21-Anwendung unter `frontend/` enthält die Tracker-Demo, die Bibliothek, die Encounter-Vorbereitung und den gespeicherten Kampf. Unter `backend/` liegt die ASP.NET Core 10 Web API. Für die lokale Entwicklung startet Docker Compose die API und PostgreSQL. [Backend starten und testen](backend/README.md)

Die Übergabe dokumentiert den Funktionsstand, den nächsten Arbeitsschritt und die Übernahme lokaler Daten. [Mit Codex weiterarbeiten](docs/CODEX_START_PROMPT.md)

## Tracker-Demo lokal starten

Im Repository-Root beginnen und den Entwicklungsserver starten:

```sh
cd frontend
npm ci
npm run start:tracker
```

Der Initiative Tracker ist unter `http://localhost:4200/` erreichbar. Der Produktionsbuild läuft aus `frontend/` mit `npm run build -- --configuration production`.

Im Tracker lässt sich die UI-Sprache direkt zwischen Deutsch und Englisch umschalten. Die Auswahl bleibt in diesem Browser gespeichert. Ohne gespeicherte Auswahl startet der Tracker in der ersten unterstützten Browsersprache, sonst auf Englisch.

Neue UI-Texte in den DE/EN-Sprachkatalogen unter `frontend/src/app/i18n/` ergänzen. [Lokalisierung](docs/DECISIONS.md#d-027--ui-sprache-zur-laufzeit--25112026--v)

### Bibliothek mit Anmeldung

Mit einer eingerichteten `.env` startet `./start.sh` PostgreSQL, die API und das HTTPS-Frontend. Das Skript verwendet standardmäßig das Compose-Gateway für den lokalen Proxy und erkennt den veröffentlichten API-Port. Für ein abweichendes Setup kannst du `AUTH_TRUSTED_PROXY` als Umgebungsvariable beim Aufruf setzen. Zusätzliche Argumente gehen an Angular, etwa `./start.sh --port 4201`. Das Frontend läuft im Vordergrund. Beende es mit Strg+C und beende bei Bedarf das Backend separat mit `docker compose down`.

Für den manuellen Start legst du bei einem frischen Stack zuerst `POSTGRES_PASSWORD` in der lokalen `.env` an. Starte dann API und PostgreSQL im Repository-Root. Unter Linux mit Compose-Bridge ermittelst du die Verbindungsquelle des HTTPS-Proxys am laufenden API-Container. [Compose starten](backend/README.md#lokale-entwicklung-mit-compose)

```bash
(
    set -eu
    api_container=$(docker compose ps -q api)
    if [ -z "$api_container" ]; then
        printf '%s\n' 'Starte zuerst den Compose-Dienst api.' >&2
        exit 1
    fi
    docker inspect --format '{{range .NetworkSettings.Networks}}{{.Gateway}}{{end}}' "$api_container"
)
```

Trage die ausgegebene IP als `AUTH_TRUSTED_PROXY` in `.env` ein. `docker compose up -d api` übernimmt den Wert. Prüfe die IP erneut, wenn du das Compose-Netz neu erstellst. Bei einer frischen Datenbank legst du nun das Anwendungskonto für die Browser-Anmeldung an. [Konto einrichten](backend/README.md#konto-einrichten-und-passwort-zurücksetzen)

Starte anschließend aus `frontend/` die HTTPS-Konfiguration. Sie leitet API-Aufrufe an `127.0.0.1:5080` weiter. Bei einem abweichenden Compose-Port kann `PATHFINDER_API_PORT` für diesen Start gesetzt werden.

```sh
cd frontend
npm ci
npm run start:library
```

Liegt dein lokal vertrauenswürdiges Zertifikat unter `~/.config/pathfinder-elements/tls/localhost.pem` und der Schlüssel daneben unter `localhost-key.pem`, verwende im letzten Schritt `npm start`. Für andere Zertifikatspfade verwende `npm run start:library -- --ssl-cert /pfad/zertifikat.pem --ssl-key /pfad/schluessel.pem`.

Öffne [https://localhost:4200/library](https://localhost:4200/library) und melde dich mit dem administrativ angelegten Konto an. Im Menü erreichst du auch den Tracker. Wenn Port 4200 belegt ist, startet `npm start -- --port 4201` den Server mit deinem lokalen Zertifikat auf Port 4201.

Unter **Encounters** kannst du mit derselben Anmeldung PCs und Monster hinzufügen und den Kampf starten. Im Startformular sind die Start-TP und temporären TP pro Teilnehmer einstellbar. Du kannst einen Kampf in der Kampfansicht pausieren und später über die Liste offener Kämpfe wieder öffnen und fortsetzen. Die Vorbereitung führt auch zur Historie der abgeschlossenen oder abgebrochenen Kämpfe. Für ein vorhandenes Compose-Projekt baut `docker compose up --build -d api` die API neu und wendet beim Start die ausstehenden Migrationen an. [Encounter-Vorbereitung öffnen](https://localhost:4200/encounters)

In der Bibliothek kannst du PC- und Monstervorlagen anlegen, bearbeiten, archivieren, wiederherstellen, löschen und aus einer JSON-Datei importieren. Die Angriffssequenzen gehören zum Monsterformular. [JSON-Beispiel](backend/README.md#versionierter-json-import)

Nach bestätigter Initiative kannst du die TP jeder Figur bearbeiten. Im Zug eines SC erfasst du Schaden und/oder einen Zustand für ein Ziel. Im Zug eines NSC kannst du die Würfe prüfen, den Gesamtschaden korrigieren und die TP-Änderung bestätigen. Im Kampfprotokoll kannst du den jüngsten rücknehmbaren Befehl einmal zurücknehmen. Die Kampfansicht zeigt die Verteidigungswerte einschließlich der wirksamen Rettungswürfe. [Kampfaktionen und Verifikation](docs/ROADMAP.md#m5--kampfaktionen-hp-undo)

## Build, Lint und Tests

| Bereich | Verzeichnis | Befehle |
| --- | --- | --- |
| Angular-Tests (Vitest) | `frontend/` | `npm test` |
| Angular-Produktionsbuild | `frontend/` | `npm run build -- --configuration production` |
| Biome-Lint für geänderte Frontend-Dateien | `frontend/` | `npm exec -- biome lint --vcs-use-ignore-file=false <Dateien>` |
| Backend-Release-Build und xUnit-Tests mit .NET 10 | `backend/` | `dotnet test PathfinderElements.slnx --configuration Release` |
| Migration, Persistenz und Restore mit PostgreSQL 17 | Repository-Root | `backend/scripts/test-persistence.sh` |

Frontend-Specs liegen als `*.spec.ts` neben dem getesteten Code. Beim gezielten Biome-Lauf ersetzt die Dateiliste den Ignore-Filter, weil `.gitignore` im Repository-Root liegt. Backend-Tests liegen unter `backend/tests/`. Der Compose-Test verwendet eigene Projekte, Volumes und synthetische Daten. Er gehört zur Prüfung von Änderungen an Migrationen, Persistenz oder Backups. [Backend und Persistenztest](backend/README.md#automatischer-persistenztest)

Die Tests decken unter anderem Bibliothek, Besitzerprüfung, Kampfzustand, bestätigte Aktionen und Undo ab. Der gemeinsame M5/M6-Durchlauf verwendete zusätzlich den Produktionsbuild in Chrome mit einer echten API und einer isolierten PostgreSQL-Datenbank. [Ergebnisse der Verifikation](docs/ROADMAP.md#gemeinsame-verifikation-von-m5-und-m6)

## Lesereihenfolge

1. [`AGENTS.md`](AGENTS.md) — dauerhafte Arbeitsanweisungen für Codex
2. [`docs/VISION.md`](docs/VISION.md) — Ziele, Nutzerproblem und Produktgrenzen
3. [`docs/REQUIREMENTS.md`](docs/REQUIREMENTS.md) — prüfbare funktionale und nichtfunktionale Anforderungen
4. [`docs/DOMAIN_MODEL.md`](docs/DOMAIN_MODEL.md) — konzeptionelle Domänenobjekte und Invarianten
5. [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — verbindliche technische Entscheidungen und Grenzen
6. [`docs/DECISIONS.md`](docs/DECISIONS.md) — begründete Entscheidungen
7. [`docs/OPEN_QUESTIONS.md`](docs/OPEN_QUESTIONS.md) — fachliche/technische Unklarheiten, die nicht geraten werden dürfen
8. [`docs/ROADMAP.md`](docs/ROADMAP.md) — phasenweise Umsetzung und Definition of Done
9. [`docs/CODEX_START_PROMPT.md`](docs/CODEX_START_PROMPT.md) — aktueller Stand und Startprompt für eine neue Codex-Session

**Statuskennzeichnung:** `FESTGELEGT` = vom Auftraggeber entschieden; `VORSCHLAG` = zu prüfende Umsetzung; `OFFEN` = vor Umsetzung entscheiden. Anforderungen mit `MUSS` sind für den beschriebenen Zielumfang verpflichtend; die Roadmap bestimmt, wann sie umgesetzt werden.

## Ziel für Release 1

Ein mobil bedienbarer, serverseitig persistierter PF1E Combat Manager: PC-/Monsterbibliothek, Encounter-Vorbereitung, vollständige Initiativeabläufe inklusive Ready/Delay/Überraschungsrunde, HP-/Angriffsverwaltung mit GM-Kontrolle, ausgewählte automatische Zustände, Kampfprotokoll, Undo, Login, Deutsch/Englisch und sichere Wiederaufnahme.

## Leitprinzip

> Automatisiere eindeutige PF1E-Regeln; überlasse Sonderfälle und endgültige Entscheidungen dem GM. Jede bestätigte Zustandsänderung muss nachvollziehbar und rückgängig machbar sein.

**Keine Funktion für andere Spielleiter und keine SaaS-Abrechnung in Release 1.** Das Datenmodell soll mehrere Besitzer/Konten später ermöglichen.
