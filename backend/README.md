# Backend

Die ASP.NET Core 10 Web API stellt einen Liveness-Endpunkt bereit. `GET /health/live` antwortet mit HTTP 200 und leerem Body, sobald der API-Host Anfragen verarbeiten kann.

`GET /health/ready` prüft über EF Core, ob eine PostgreSQL-Verbindung möglich ist. Erfolg ergibt HTTP 200, eine fehlende Konfiguration oder nicht erreichbare Datenbank HTTP 503. Beide Antworten haben einen leeren Body.

## Lokale Entwicklung mit Compose

Im Repository-Root für ein neues Volume einmalig ein Passwort in der von Git ignorierten `.env` hinterlegen. Die Befehle legen die Datei an, falls sie fehlt. Ist sie schon vorhanden, prüfe vor dem Start den Eintrag `POSTGRES_PASSWORD`. Bei einem bereits initialisierten Volume verwende das zugehörige Passwort.

```sh
if [ ! -e .env ]; then
    (umask 077 && printf 'POSTGRES_PASSWORD=%s\n' "$(openssl rand -hex 32)" > .env)
fi
docker compose up --build -d
curl -i --fail --retry 12 --retry-all-errors --retry-delay 1 http://127.0.0.1:5080/health/ready
```

Compose startet PostgreSQL 17, wartet auf dessen Healthcheck und startet die API. Die API wendet offene EF-Core-Migrationen vor dem ersten HTTP-Request an. Der API-Port ist an Loopback gebunden. PostgreSQL ist über das Compose-Netz erreichbar. Die erste Migration legt die technische Tabelle `application_metadata` mit einem eindeutigen Textschlüssel und einem Textwert an. Der Abnahmetest verwendet sie für einen synthetischen Datensatz.

`docker compose down` beendet die Entwicklungsumgebung und erhält das benannte Volume samt Passwort des initialisierten Datenbankbenutzers. Beim nächsten Start dasselbe Passwort verwenden.

### Automatischer Persistenztest

Vom Repository-Root aus `backend/scripts/test-persistence.sh` ausführen. Der Test benötigt Docker Compose, Bash, curl und OpenSSL. Er startet zwei isolierte Compose-Projekte mit zufälligem Datenbankpasswort und dynamischen API-Ports. Ein .NET-SDK-Container führt den EF-Integrationstest gegen die Testdatenbank aus. HTTP-Integrationstests und Test des Upgrades von bestehenden Vorlagen erhalten jeweils eine eigene Datenbank im selben PostgreSQL-Container. Das Skript prüft Readiness (503) und Liveness (200) während des Datenbankstopps sowie die Wiederherstellung des synthetischen Datensatzes, des Testkontos und zweier Bibliotheksvorlagen. Die Vorlagen werden nach Neuerstellung des DB-Containers und nach Restore in ein frisches Volume samt Besitzer, Kampfwerten, Archivstatus und Version geprüft. Die Testprojekte samt Volumes und der temporäre Dump werden beim Beenden entfernt. [Backup- und Restore-Runbook](BACKUP_RESTORE.md)

Die EF-Migration `AddLibraryTemplates` legt die Tabellen für PC- und Monstervorlagen mit Besitzer-Fremdschlüssel an. `AddLibraryTemplateLifecycle` ergänzt Archivstatus und Version. `AddMonsterAttackSequences` ergänzt die Angriffssequenzen. Bestehende Monstervorlagen erhalten eine leere Sequenzliste. `AddLibraryImportReceipts` ergänzt die kontobezogenen Importbelege. [Bibliotheksmodell](../docs/DOMAIN_MODEL.md#bibliotheksvorlagen-in-m2)

## HTTPS mit Caddy auf dem Linux-Host

Die Caddy-Vorlage setzt voraus, dass Caddy und Docker Compose auf demselben Linux-Host laufen und Caddy den Host-Loopback erreicht. Die Vorlage leitet `/health/live`, `/api/auth/*`, Bibliotheks-, Encounter- und Kampfrouten weiter. Readiness bleibt für lokale Betriebsprüfungen am API-Port erreichbar. [Caddy-Vorlage](../deploy/caddy/pathfinder.caddy)

1. Die Vorlage als Site-Block in die vorhandene Caddy-Konfiguration übernehmen. `pathfinder.example.com` durch den vorgesehenen DNS-Namen ersetzen. Bei abweichendem `API_PORT` auch den Upstream-Port im Site-Block anpassen.
2. Die DNS-Einträge auf den Server zeigen lassen. Caddy braucht für das hier vorgesehene automatische HTTPS erreichbare TCP-Ports 80 und 443 sowie ein persistentes, beschreibbares Datenverzeichnis für Zertifikate. [Caddy-Dokumentation zu HTTPS](https://caddyserver.com/docs/automatic-https)
3. Den Compose-Stack starten, die vollständige Caddy-Konfiguration mit `caddy validate --config /etc/caddy/Caddyfile` prüfen und Caddy über den vorhandenen Dienst neu laden. Bei einer systemd-Standardinstallation lautet der Reload-Befehl `sudo systemctl reload caddy`.
4. Von einem Client aus prüfen. HTTP soll auf HTTPS umleiten, HTTPS soll mit gültigem Zertifikat HTTP 200 liefern und der öffentliche Readiness-Pfad HTTP 404 zurückgeben.

```sh
curl -i http://pathfinder.example.com/health/live
curl -i https://pathfinder.example.com/health/live
curl -i https://pathfinder.example.com/health/ready
```

Für die Anmeldung braucht die API das HTTPS-Schema von Caddy. Setze `AUTH_TRUSTED_PROXY` in `.env` auf die einzelne Quell-IP, unter der die API Caddys Verbindung sieht. Bei einem nativen Linux-Host mit der Compose-Bridge und dem Loopback-Upstream ist das das Gateway der Bridge. Die folgende Abfrage zeigt die Adresse des laufenden Stacks.

```sh
docker inspect --format '{{range .NetworkSettings.Networks}}{{.Gateway}}{{end}}' "$(docker compose ps -q api)"
```

Nach einer Änderung von `.env` übernimmt `docker compose up -d api` den Wert. Nach einer Neuerstellung des Compose-Netzes die Gateway-Adresse erneut prüfen. Die tatsächliche Domain und der Caddy-Betriebsort sind in [OQ-15](../docs/OPEN_QUESTIONS.md) offen.

## Konto einrichten und Passwort zurücksetzen

Nach dem Start des API-Containers und der Migration die folgenden Befehle im Repository-Root in Bash ausführen. Identity verlangt mindestens zwölf Zeichen, darunter Groß- und Kleinbuchstaben, eine Ziffer und ein Sonderzeichen. `read -s` liest das Passwort ohne Anzeige, die CLI erhält es über stdin.

```bash
read -rsp 'Passwort für das neue Konto: ' pathfinder_password
printf '\n'
printf '%s\n' "$pathfinder_password" | docker compose exec -T api dotnet PathfinderElements.Api.dll account create spielleitung
unset pathfinder_password
```

Für einen Reset denselben Ablauf mit `account reset-password` anstelle von `account create spielleitung` ausführen. Der Reset widerruft die bestehenden Sitzungen und hebt eine etwaige Kontosperre auf. Das benannte Volume `auth_keys` enthält die Schlüssel, mit denen Identity die Sitzungs-Cookies schützt. Erhalte das Volume über Container-Neuerstellungen hinweg.

### HTTP-Vertrag der Anmeldung

Alle Pfade liegen unter `/api/auth` und benötigen HTTPS. Cookies werden durch den Browser für dieselbe Origin mitgeführt.

| Methode und Pfad | Verhalten |
| --- | --- |
| `GET /csrf` | Gibt `{ "token": "…" }` zurück und setzt das CSRF-Cookie. |
| `POST /login` | Nimmt JSON mit `username` und `password` sowie den Token im Header `X-CSRF-TOKEN` entgegen. Antwortet bei Erfolg mit 204 und setzt das Sitzungs-Cookie. Abgelehnte Zugangsdaten ergeben 401. |
| `GET /session` | Liefert `userId` und `username` für die aktive Sitzung, andernfalls 401. |
| `POST /logout` | Löscht das Sitzungs-Cookie und antwortet mit 204. Vorher mit aktiver Sitzung einen neuen CSRF-Token abrufen und im Header mitsenden. |

Ein fehlender oder ungültiger CSRF-Token ergibt bei den POST-Endpunkten HTTP 400. Fünf falsche Passworteingaben sperren das Konto für 15 Minuten. Die API begrenzt zusätzlich Login- und Token-Anfragen und liefert bei Überschreitung HTTP 429. Die Angular-Bibliothek nutzt diese Anmeldung über denselben HTTPS-Origin. [Bibliothek lokal starten](../README.md#bibliothek-mit-anmeldung)

## HTTP-Vertrag der Bibliothek

Die Basisrouten sind `/api/characters` für PC-Vorlagen und `/api/monsters` für Monstervorlagen. Alle Aufrufe benötigen HTTPS und das Cookie einer gültigen Sitzung. Nach dem Login liefert `GET /api/auth/csrf` den sitzungsgebundenen Token für den Header `X-CSRF-TOKEN` bei `POST`, `PUT` und `DELETE`.

| Methode und Pfad relativ zur Basisroute | Ergebnis bei Erfolg |
| --- | --- |
| `GET` | 200 mit aktiven Vorlagen des Kontos. `?includeArchived=true` nimmt archivierte Vorlagen hinzu. Die Liste ist nach Name und ID sortiert. |
| `GET /{id}` | 200 mit der eigenen Vorlage und ihrer aktuellen Version im `ETag`-Header, auch im Archiv. |
| `POST` | 201 mit aktiver Vorlage, `Location` der Detailroute und `ETag`. |
| `PUT /{id}` | 200 mit aktualisiertem Namen, Kampfwerten und neuem `ETag`. |
| `PUT /{id}/archive` | 200 mit Vorlage und neuem `ETag`. Der Body `{"isArchived":true}` archiviert, `false` stellt die Vorlage wieder her. |
| `DELETE /{id}` | 204 nach endgültigem Löschen einer eigenen Vorlage ohne vorbereitete Encounter-Verweise. |

`POST` und `PUT /{id}` verwenden diese Form. Antworten ergänzen `id` und `isArchived`. Die ID und der Besitzer stammen bei der Anlage vom Server. Schreib-Requests mit zusätzlichen Feldern wie `ownerUserId` ergeben 400.

```json
{
  "name": "Testfigur",
  "statistics": {
    "maxHitPoints": 24,
    "initiativeModifier": -1,
    "armorClass": 17,
    "touchArmorClass": 9,
    "flatFootedArmorClass": 18,
    "fortitudeSave": 4,
    "reflexSave": -2,
    "willSave": 0
  }
}
```

Der Name muss mindestens ein Zeichen außer Leerraum enthalten, darf höchstens 256 Zeichen lang sein und kein Nullzeichen enthalten. Alle acht Kampfwerte sind als Ganzzahlen Pflicht, und Max-HP muss positiv sein. Inhaltliche Validierungsfehler liefern HTTP 400 mit Feldpfaden und Fehlercodes in `errors`. Fehlende oder falsch typisierte Pflichtfelder im Statistikobjekt ergeben HTTP 400 beim Lesen der Anfrage.

Für `PUT` und `DELETE` sendet der Client den aktuellen `ETag` einschließlich Anführungszeichen als einzelnen `If-Match`-Wert. Ein fehlender Wert ergibt 428. Ein abweichender Wert oder ein konkurrierender Schreibzugriff ergibt 412. Eine fehlende Sitzung ergibt 401. Eine fremde oder fehlende ID ergibt 404. Eine von einem vorbereiteten Encounter referenzierte Vorlage ergibt beim Löschen 409 mit `code: templateReferenced`. [HTTP-Semantik von If-Match](https://www.rfc-editor.org/rfc/rfc9110.html#name-if-match) · [Archivierungsregel](../docs/DECISIONS.md#d-028--archivieren-und-löschen-von-bibliotheksvorlagen--25112026--f)

### Angriffssequenzen

Monstervorlagen unterstützen das zusätzliche Feld `attackSequences` im Body von `POST` und `PUT /{id}`. Beim Ändern erhält eine ausgelassene Angabe oder `null` die gespeicherten Sequenzen. Ein Array ersetzt sie vollständig. Mit `[]` lassen sich alle Sequenzen entfernen. Die Detailantwort der Monstervorlage liefert das Feld einschließlich der Reihenfolge.

```json
{
  "attackSequences": [
    {
      "name": "Einzelangriff",
      "attacks": [
        {
          "name": "Biss",
          "mode": "melee",
          "isNatural": true,
          "attackBonus": 7,
          "targetsTouchArmorClass": false,
          "criticalThreatMinimum": 19,
          "criticalMultiplier": 2,
          "damage": [
            { "diceCount": 1, "dieSides": 6, "modifier": 4, "damageType": "piercing", "multipliesOnCritical": true, "isWeaponDamage": true },
            { "diceCount": 1, "dieSides": 4, "modifier": 0, "damageType": "fire", "multipliesOnCritical": false, "isWeaponDamage": false }
          ],
          "notes": "Gift separat abwickeln."
        }
      ]
    }
  ]
}
```

Eine Vorlage erlaubt bis zu 32 Sequenzen, jede Sequenz 1 bis 32 Angriffe. `mode` ist `melee` oder `ranged`. Kritgrenze und Multiplikator liegen in den Bereichen 2 bis 20 und 2 bis 10. `damage` ist eine Liste mit bis zu 16 Anteilen. Für einen festen Schadensanteil setzt der Client `diceCount` und `dieSides` auf 0 und gibt den Wert als `modifier` an. Für Würfel gelten 1 bis 100 Würfel mit jeweils 2 bis 100 Seiten. `notes` ist optional und erlaubt bis zu 1024 Zeichen.

`isWeaponDamage` kennzeichnet je Angriff höchstens einen Anteil mit `true` als Waffenschaden. `false` kennzeichnet anderen Schaden. Ein fehlender oder auf `null` gesetzter Wert steht für eine unbestimmte Schadensquelle. In diesem Fall fehlt das Feld in der Antwort und in der kanonischen Importdarstellung. Vorhandene Bibliotheksimporte der Version 1 behalten dadurch ihren Fingerabdruck. Der Kampfstart übernimmt die Kennzeichnung in den Snapshot.

### Versionierter JSON-Import

`POST /api/library/import` akzeptiert ein UTF-8-JSON-Dokument mit `Content-Type: application/json`. Der Aufruf braucht HTTPS, das Sitzungscookie und den nach der Anmeldung geholten Header `X-CSRF-TOKEN`. Ein Dokument der Version 1 enthält insgesamt eine bis 250 Vorlagen und darf bis zu 1 MiB groß sein.

```json
{
  "schemaVersion": 1,
  "characters": [
    {
      "name": "Testfigur",
      "statistics": {
        "maxHitPoints": 24, "initiativeModifier": -1,
        "armorClass": 17, "touchArmorClass": 9, "flatFootedArmorClass": 18,
        "fortitudeSave": 4, "reflexSave": -2, "willSave": 0
      }
    }
  ],
  "monsters": [
    {
      "name": "Testmonster",
      "statistics": {
        "maxHitPoints": 12, "initiativeModifier": 2,
        "armorClass": 15, "touchArmorClass": 12, "flatFootedArmorClass": 13,
        "fortitudeSave": 3, "reflexSave": 2, "willSave": -1
      },
      "attackSequences": []
    }
  ]
}
```

Beide Listen sind optional. Die Felder eines Eintrags entsprechen den jeweiligen Schreib-Anfragen der Bibliothek. Feldnamen sind in der Schreibweise des Beispiels anzugeben. Unbekannte oder doppelte JSON-Felder ergeben einen Validierungsfehler. Beim Erfolg liefert HTTP 201 die Felder `schemaVersion`, `characterIds` und `monsterIds`. Die IDs stehen in der Reihenfolge der jeweiligen Eingabeliste. Der Server vergibt neue IDs und ordnet die Vorlagen dem angemeldeten Konto zu.

Der Import verwendet einen Fingerabdruck der normalisierten Daten. Leerraum und die Reihenfolge von JSON-Feldern spielen dabei keine Rolle. Optionale Listen gelten bei Auslassung, `null` und `[]` als leer. Die Reihenfolge der Einträge innerhalb der Arrays ist Teil des Dokuments. Ein erfolgreicher Import bleibt für dieses Konto vermerkt, auch wenn einzelne importierte Vorlagen später geändert oder gelöscht werden. Gleiche Namen sind erlaubt. [Entscheidung zum Bibliotheksimport](../docs/DECISIONS.md#d-030--versionierter-bibliotheksimport--25112026--f)

| Status | Bedeutung |
| --- | --- |
| 400 | Ungültiges oder nicht unterstütztes Dokument. Die Antwort enthält Feldpfade und Fehlercodes unter `errors`, etwa `schemaVersion → unsupportedVersion` oder `monsters[0].name → required`. Ein fehlender oder ungültiger CSRF-Token ergibt ebenfalls 400. |
| 401 | Keine gültige Sitzung. |
| 409 | Dasselbe Dokument wurde für dieses Konto bereits importiert. Die Antwort enthält `code: importAlreadyProcessed`. |
| 413 | Die Anfrage überschreitet 1 MiB. |
| 415 | Der Medientyp ist kein JSON. |

Die Vorlagen und der Importbeleg werden erst nach erfolgreicher Validierung gemeinsam gespeichert. Bei 400 oder 409 entstehen keine zusätzlichen Vorlagen aus dem Dokument.

## HTTP-Vertrag der Encounter-Vorbereitung

Die Basisroute `/api/encounters` benötigt HTTPS und die Sitzung des Besitzers. Schreibzugriffe verlangen den Header `X-CSRF-TOKEN`. Die Migration `AddPreparedEncounters` legt `prepared_encounters` und `encounter_participants` samt restriktiven Fremdschlüsseln zu den Bibliotheksvorlagen an.

| Methode und Pfad relativ zur Basisroute | Ergebnis bei Erfolg |
| --- | --- |
| `GET` | 200 mit `id`, `name` und `participantCount` je Encounter des Kontos. |
| `GET /{id}` | 200 mit `id`, `name` und `participants` sowie dem aktuellen `ETag`. |
| `POST` | 201 mit leerem Encounter, `ETag` und `Location`. Der Body enthält `name`. |
| `POST /{id}/copy` | 201 mit eigenständiger Kopie, `ETag` und `Location`. Der Body enthält den Namen der Kopie als `name`. `If-Match` bezieht sich auf den Quell-Encounter. |
| `PUT /{id}` | 200 mit umbenanntem Encounter und neuem `ETag`. Der Body enthält `name`. |
| `POST /{id}/participants` | 200 mit erweitertem Encounter und neuem `ETag`. Der Body enthält `kind`, `templateId` und optional `quantity`. |
| `PUT /{id}/participants/{participantId}/color` | 200 mit aktualisiertem Encounter und neuem `ETag`. Der Body enthält `color` im Format `#RRGGBB`. |
| `PUT /{id}/participants/{participantId}/overrides` | 200 mit aktualisiertem Encounter und neuem `ETag`. Der Body enthält `name` und `maxHitPoints`. Beide Eigenschaften sind erforderlich und akzeptieren `null` für Vererbung. |
| `DELETE /{id}/participants/{participantId}` | 200 mit aktualisiertem Encounter und neuem `ETag`. |

Encounter-Namen werden getrimmt und unterstützen bis zu 256 Zeichen. Für `kind` gilt `characters` oder `monsters`. PC-Vorlagen werden je Aufruf einmal hinzugefügt. Monster akzeptieren eine ganzzahlige Menge zwischen 1 und 100 mit Standardwert 1. Jeder Teilnehmer erhält eine eigene ID. Detailantworten enthalten je Teilnehmer `id`, `number`, `color`, `kind`, `templateId`, `name`, `maxHitPoints`, `isArchived`, `nameOverride` und `maxHitPointsOverride` und sind aufsteigend nach `number` sortiert.

`name` und `maxHitPoints` enthalten die wirksamen Werte einschließlich lokaler Änderungen. Ein lokaler Name wird getrimmt und muss 1 bis 256 Zeichen lang sein. Lokale maximale TP müssen eine ganze Zahl ab 1 sein. `nameOverride` und `maxHitPointsOverride` sind bei Vererbung `null`. Andernfalls enthalten sie `templateValue` mit dem aktuellen Bibliothekswert und `templateChanged` als Hinweis auf eine Abweichung vom Bibliothekswert zum Zeitpunkt der letzten lokalen Änderung dieses Felds. Das erneute Speichern desselben lokalen Werts erhält seinen Ausgangswert. Der Archivstatus kommt direkt aus der Bibliothek. Die Migration `AddEncounterParticipantOverrides` ergänzt die Felder und setzt sie für bestehende Teilnehmer auf Vererbung. [D-032](../docs/DECISIONS.md#d-032--lokale-teilnehmerwerte-in-vorbereiteten-encountern--02122026--f)

Kopien übernehmen Teilnehmernummern und die nächste freie Nummer der Quelle, Farben, Bibliotheksverweise und lokale Werte samt Ausgangswerten. Verweise auf archivierte Vorlagen bleiben dabei erhalten. Encounter-Version und IDs des Encounters und seiner Teilnehmer werden neu vergeben. Die API speichert die Kopie samt Teilnehmern atomar und lässt die Quelle unverändert.

Die Standardfarben sind Rot `#C8192F`, Blau `#0057D9`, Gelb `#FFC400`, Grün `#007A3D`, Violett `#7231B8`, Orange `#E86000`, Türkis `#008EA1` und Magenta `#C20876`. Die Reihenfolge wiederholt sich ab Teilnehmer 9. Die API normalisiert sechsstellige RGB-Hexwerte in Großbuchstaben. `AddEncounterParticipantMarkers` ergänzt die Kennzeichnung für vorhandene Teilnehmer. Da für Bestandsdaten keine Hinzufügereihenfolge gespeichert war, nummeriert die Migration sie nach Typ, Vorlagenname und ID.

Schreibzugriffe an einem gespeicherten Encounter verlangen den aktuellen `ETag` einschließlich Anführungszeichen als einzelnen `If-Match`-Wert. Ein fehlender Wert ergibt 428. Ein abweichender Wert oder eine konkurrierende Änderung ergibt 412. Änderungen an sichtbaren Bibliotheksdaten können den `ETag` beim nächsten Lesen ändern. Ungültige Eingaben ergeben 400. Bei einer fremden oder fehlenden Encounter- oder Teilnehmer-ID gilt 404. Eine fehlende, fremde oder archivierte Vorlage ergibt beim Hinzufügen 404 mit dem Fehlercode `templateUnavailable`.

## HTTP-Vertrag des Kampfstarts

Alle Routen verlangen HTTPS und die Cookie-Sitzung des Besitzers. `POST` und `PUT` verlangen `X-CSRF-TOKEN`.

| Methode und Pfad | Verhalten |
| --- | --- |
| `GET /api/encounters/{id}/combats` | 200 mit `id`, `name`, `status`, `startedAt` und `closedAt` je Kampf des Encounters, neueste Starts zuerst. |
| `POST /api/encounters/{id}/combats` | 201 mit Kampf, `ETag` und `Location`. Sendet `requestId` als UUID und optional `participants`. `If-Match` bezieht sich auf den vorbereiteten Encounter. |
| `GET /api/combats/{id}` | 200 mit dem gespeicherten Kampf und einem `ETag`. Die Antwort ergänzt die Zusammenfassung um `sourceEncounterId` und `participants`. |
| `PUT /api/combats/{id}/status` | 200 mit aktualisiertem Kampf und neuem `ETag`. Sendet `status` als `completed` oder `aborted`. `If-Match` bezieht sich auf den offenen Kampf, der aktiv oder pausiert sein kann. |

Ein Eintrag in `participants` beim Start enthält `participantId` sowie optional `currentHitPoints` und `temporaryHitPoints`. Fehlende oder auf `null` gesetzte Felder verwenden die wirksamen Maximal-TP beziehungsweise 0 temporäre TP. Start-TP akzeptieren Ganzzahlen bis zu den wirksamen Maximal-TP, einschließlich 0 und negativer Werte. Temporäre TP müssen ganzzahlig und mindestens 0 sein. Ungültige Eingaben, doppelte oder unbekannte Teilnehmer-IDs und leere Encounters ergeben 400.

Der Server prüft die Version der Vorbereitung in derselben Transaktion, in der er den Kampf speichert. Eine neue Anfrage für einen Encounter ohne offenen Kampf ergibt bei fehlendem `If-Match` 428 und bei einer veralteten Version 412. Eine bereits verarbeitete `requestId` gibt denselben Kampf auch nach dessen Ende mit 200 zurück. Wenn ein aktiver oder pausierter Kampf mit einer anderen Start-ID vorhanden ist, meldet der Server 409 mit `code: combatAlreadyStarted` und seiner `combatId`. Der Client öffnet diesen Kampf. Bei Änderungen des Kampfstatus ergibt ein veralteter `ETag` 412 und ein anderer Endstatus für einen schon beendeten Kampf 409. Ein bereits gesetzter Endstatus bleibt bei einer Wiederholung mit aktuellem `ETag` erhalten. Fehlende Sitzung ergibt 401. Fehlende oder fremde IDs ergeben 404.

Der Snapshot enthält pro Teilnehmer `id`, `sourceParticipantId`, `sourceTemplateId`, `kind`, `number`, `color`, `name`, `statistics`, `currentHitPoints`, `temporaryHitPoints` und `attackSequences`. PostgreSQL speichert Snapshot und Metadaten des Kampfs in einer Zeile. Die Migration heißt `AddCombats`. [Datenmodell](../docs/DOMAIN_MODEL.md#gespeicherter-kampfstart-in-m3)

### Initiative bestätigen

`PUT /api/combats/{id}/initiative` nimmt `requestId` als UUID und `characters` als Liste entgegen. Für jeden SC muss genau ein Eintrag mit seiner `combatantId` und dem gemeldeten ganzzahligen Gesamtergebnis `result` übergeben werden. Für Kämpfe ohne SCs ist die Liste leer. Das Ergebnis muss als JavaScript-Ganzzahl exakt darstellbar sein. Ungültige, doppelte, fehlende oder nicht zum SC-Bestand gehörende Angaben ergeben 400. Optional enthält `awareCombatantIds` die teilnahmeberechtigten Figuren der Überraschungsrunde. Doppelte und fremde IDs ergeben 400. Wenn alle oder keine gewählt sind, beginnt Runde 1.

Die Bestätigung verlangt den aktuellen Kampf-`ETag` als `If-Match` sowie Sitzung und CSRF-Token. Sie speichert die Startreihenfolge atomar und gibt den Kampf mit einem neuen `ETag` zurück. Dieselbe bestätigte Request-ID gibt das gespeicherte Ergebnis zurück. Ein veralteter Stand ergibt 412, ein fehlender `If-Match` 428. Eine neue Bestätigung für einen pausierten oder beendeten Kampf oder eine bereits bestätigte Initiative ergibt 409.

Das Detailfeld `initiative` enthält ab dem Start `npcRolls` sowie `confirmedAt` und `order` nach der Bestätigung. Bei Kämpfen aus älteren Versionen kann es zunächst `null` sein. Jeder Initiativeeintrag enthält `combatantId`, `result`, `modifier`, `dieRoll` und `decidingRolls`. `dieRoll` ist bei einem SC `null`. `order` enthält die Einträge in der gespeicherten Startreihenfolge. Ein späterer neuer Kampf erhält eigene NSC-Würfe. [D-034](../docs/DECISIONS.md#d-034--nsc-initiative-beim-kampfstart--02122026--f) · [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#initiative)

### Zugbefehle

Nach bestätigter Initiative enthält die Kampfdetailantwort das Feld `turn` mit `round`, `activeCombatantId`, `order`, `eligibleCombatantIds` und `canGoBack`. Runde 0 steht für die Überraschungsrunde. `order` enthält sämtliche Kampfteilnehmer in der aktuellen Zugfolge. `eligibleCombatantIds` nennt die in der aktuellen Runde teilnahmeberechtigten Figuren. Bei laufenden Kämpfen mit zuvor bestätigter Initiative setzt die Migration `AddCombatTurns` die Zugfolge aus der gespeicherten Startreihenfolge und beginnt in Runde 1. Für frühere beendete Kämpfe bleibt `turn` leer.

`POST /api/combats/{id}/turn-commands` verlangt eine `requestId`, den aktuellen `ETag` als `If-Match`, Sitzung und CSRF-Token. `action` akzeptiert folgende Werte.

| Aktion | Zusatzfeld | Wirkung |
| --- | --- | --- |
| `next` | | Wählt die nächste teilnahmeberechtigte Figur. Nach der letzten beginnt die nächste Runde. |
| `previous` | | Wählt die vorherige Figur. Bei der ersten Figur kehrt der Befehl zur jeweils vorherigen Runde zurück, soweit diese existiert. |
| `jump` | `combatantId` | Wählt einen teilnahmeberechtigten Teilnehmer in derselben Runde. |
| `reorder` | `order` | Speichert eine neue Reihenfolge aus allen Kampfteilnehmer-IDs. Runde und aktive Figur bleiben erhalten. |
| `delay` | | Markiert den aktiven Teilnehmer als abwartend und wählt den nächsten Zug. |
| `ready` | `actionDescription`, `trigger` | Speichert die Beschreibungen der bereitgehaltenen Aktion und des Auslösers und wählt den nächsten Zug. Beide Felder sind Pflicht und auf je 256 Zeichen begrenzt. |
| `resumeDelay` | `combatantId` | Beendet den aktuellen Zug. Die abwartende Figur handelt jetzt und übernimmt den aktuellen Initiativewert. |
| `hitPoints` | `combatantId`, `operation`, `amount` | Ändert die TP einer einzelnen Figur. [Manuelle Trefferpunkte](#manuelle-trefferpunkte) |
| `playerDamage` | `combatantId`, `amount` | Verbucht den vom aktiven SC gemeldeten Schaden für die gewählte Figur. [SC-Schaden](#sc-schaden) |
| `playerAction` | `combatantId`, `condition`, optional `amount` | Fügt einen Zustand hinzu und verbucht optional den gemeldeten Schaden in derselben Aktion. [SC-Aktion mit Zustand](#sc-aktion-mit-zustand) |
| `npcAttack` | `confirmationToken` | Verbucht den vom GM geprüften TP-Schaden eines NSC-Angriffs. [NSC-Angriff bestätigen](#nsc-angriff-bestätigen) |
| `undo` | `undoSequence` | Stellt den gespeicherten Stand vor dem jüngsten Kampfbefehl wieder her. [Jüngsten Kampfbefehl rückgängig machen](#jüngsten-kampfbefehl-rückgängig-machen) |
| `removeCondition` | `combatantId`, `condition` | Entfernt einen gespeicherten Zustand. [Gespeicherten Kampfzustand entfernen](#gespeicherten-kampfzustand-entfernen) |
| `triggerReady` | `combatantId` | Unterbricht den aktuellen Zug. Die bereitgehaltene Aktion wird vor diesem Zug ausgeführt. Der nächste `next`-Befehl setzt den unterbrochenen Zug fort. |

`turn.waiting` und `turn.changedInitiative` sind nach Kampfteilnehmer-ID indiziert. `turn.isInterrupting` zeigt eine laufende Unterbrechung an. Zum Zugwechsel während der Unterbrechung stehen `next` und gegebenenfalls weitere `triggerReady`-Befehle zur Verfügung. Beim regulären Zugbeginn verfällt ausstehendes Abwarten oder Bereithalten der eintretenden Figur.

Erfolg gibt den aktuellen Kampf mit 200 zurück. Die API schreibt den Zustandswechsel und seinen Protokolleintrag atomar. Eine bereits verarbeitete Request-ID liefert den aktuellen Kampf zurück. Eine neue Anfrage mit veraltetem `ETag` ergibt 412, bei fehlendem `If-Match` 428. Unzulässige Übergänge sowie Spielbefehle vor der bestätigten Initiative, während einer Pause oder nach Kampfende ergeben 409. [D-035](../docs/DECISIONS.md#d-035--manuelle-zugfolge--02122026--f) · [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#surprise)

### Verletzungsstatus bestätigen

`POST /api/combats/{id}/turn-commands` akzeptiert nach Initiativebestätigung im aktiven Kampf beispielsweise:

```json
{"action":"injury","requestId":"ed3011d1-ee13-4fff-8a7f-38fa20acb58c","combatantId":"7200575d-a9a8-459e-a03d-dd4b688521aa","injury":{"constitution":10,"status":"stable"}}
```

`constitution` ist ein nichtnegativer 32-Bit-Ganzzahlwert oder `null` für unbekannt. Für `status` sind `none`, `disabled`, `dying`, `stable` und `dead` zulässig. Der Befehl nutzt Sitzung, CSRF, ETag und Request-ID wie der TP-Editor. Die Antwort enthält die bestätigte Beurteilung unter `participants[].injury`. Der Protokolleintrag enthält das Ziel und `injury.before` und `injury.after`. Undo vertauscht diese Werte.

### Kampf pausieren und fortsetzen

`POST /api/combats/{id}/turn-commands` akzeptiert auch vor der Initiativebestätigung `action: pause` oder `action: resume` mit `requestId`. `pause` wechselt von `active` zu `paused`, `resume` von `paused` zu `active`. Ein neuer Befehl mit unzulässigem Übergang ergibt 409 mit `code: invalidPauseChange`. Der Kampf behält seine ID und den gespeicherten Spielstand. Die Version wechselt mit jedem Übergang. Der gemeinsame Befehlspfad prüft Besitz, CSRF, `If-Match` und Wiederholung und speichert Status sowie Protokolleintrag atomar.

Die Migration `AddCombatPause` erweitert die Datenbankbedingung für offene Kämpfe. Der eindeutige Index für `closed_at IS NULL` schließt weiterhin aktive und pausierte Kämpfe ein. Sobald Pause oder Fortsetzen protokolliert wurden, schlägt ein direktes Downgrade fehl. Die ältere API kann diese Einträge nicht lesen.

### Manuelle Trefferpunkte

Nach der Initiativebestätigung akzeptiert `POST /api/combats/{id}/turn-commands` die Aktion `hitPoints` mit `requestId`, `combatantId`, `operation` und ganzzahligem `amount`. Es gelten dieselben Regeln für Besitzer, CSRF, If-Match und Wiederholung wie bei Zugwechseln. `damage` verbraucht zuerst temporäre TP. `heal` füllt aktuelle TP bis zum Maximum auf. `addTemporary` und `removeTemporary` korrigieren den temporären Vorrat um einen positiven Betrag, mindestens auf 0. `setCurrent` setzt die aktuellen TP auf einen absoluten Wert bis zum Maximum, auch unter 0. Werte außerhalb des Int32-Bereichs werden abgelehnt. Die Zuordnung temporärer TP zu Effektquellen übernimmt der GM.

Die Antwort enthält den aktualisierten Kampf samt ETag. Im paginierten Kampfprotokoll nennt `target` die Kampfteilnehmer-ID. `hitPoints` enthält `operation`, `amount`, `beforeCurrent`, `afterCurrent`, `beforeTemporary` und `afterTemporary`. Befehle und TP werden gemeinsam gespeichert.

### SC-Schaden

`POST /api/combats/{id}/turn-commands` verarbeitet `playerDamage` mit `requestId`, der Ziel-ID als `combatantId` und einer positiven Int32-Zahl als `amount`. Der Server entnimmt den handelnden SC dem aktuellen Zug. Der Befehl setzt einen laufenden Kampf mit bestätigter Initiative, einen SC am Zug und eine andere Figur aus demselben Kampf als Ziel voraus. Der Server verwendet dieselbe Berechnung wie für `damage` in `hitPoints`. Runde und aktive Figur bleiben erhalten. Es gelten dieselben Regeln für Besitzer, CSRF, If-Match und Wiederholung wie bei Zugwechseln.

Der Protokolleintrag hat die Aktion `playerDamage`, den handelnden SC als `beforeCombatantId`, das Ziel als `target` und die TP-Daten unter `hitPoints`. Der Befehl nutzt das bestehende Protokollschema und benötigt keine Migration.

### SC-Aktion mit Zustand

`POST /api/combats/{id}/turn-commands` verarbeitet `playerAction` mit `requestId`, `combatantId` und `condition` (eine Kennung aus `conditionKinds`). Ein optionales `amount` ist der gemeldete Schaden als positive Int32-Zahl. Ein ausgelassenes oder auf `null` gesetztes `amount` erfasst nur den Zustand. Der Server verlangt einen aktiven SC und eine andere Figur aus demselben Kampf als Ziel. Eine unbekannte oder bereits aktive Zustandskennung ergibt 400. Kampfantworten stellen die auswählbaren Kennungen in `conditionKinds` bereit.

`conditionDuration` ist optional und besteht aus `rounds` als positiver Ganzzahl, `combatantId` der Bezugsfigur im selben Kampf und `boundary` (`turnStart` oder `turnEnd`). Die Summe aus aktueller Runde und `rounds` muss in Int32 passen. Eine ungültige Dauer ergibt 400. Der Zustand wirkt sofort. Er endet ab der berechneten Runde an der ersten passenden Zuggrenze. Ein befristeter Zustand enthält in der Antwort `expiry` mit `earliestRound`, `combatantId` und `boundary`. Bei einem manuell geführten Zustand kann der GM ihn wie bisher entfernen.

Der bestätigte Befehl und beide Änderungen werden atomar und mit demselben Versions- und Wiederholungsschutz wie Zugbefehle gespeichert. Der private Logeintrag enthält `condition` mit `kind` und `isApplied` sowie bei Schaden die `hitPoints`. Undo stellt beide vorherigen Zustände wieder her. JSONB-Felder am Kampf und Log nehmen diese Angaben auf.

### NSC-Angriffsvorschau

`POST /api/combats/{id}/attack-preview` erwartet `sequenceIndex` in der ab 0 gezählten Sequenzliste des aktiven NSC. `targetCombatantIds` enthält genau eine gültige Kampfteilnehmer-ID je Schritt in der Reihenfolge der Sequenz. Eine ID darf in mehreren Schritten vorkommen. Für ein gemeinsames Ziel kann der Client alternativ das bisherige Feld `targetCombatantId` verwenden. Der Angreifer kann sich nicht selbst auswählen. Der Endpunkt verlangt Cookie-Sitzung, CSRF-Token und `If-Match` mit dem geöffneten ETag. Fehlender ETag ergibt 428, eine abweichende Version 412, eine fehlende oder fremde Kampf-ID 404. Ein Kampf ohne aktiven Zug ergibt 409. Eine ungültige Auswahl ergibt 400.

Die Antwort enthält `attackerId`, `sequenceName`, `previewToken` und `attacks` in der gespeicherten Reihenfolge. Jeder Schritt enthält seine `targetId`, die verwendete RK, den Angriffswurf, gegebenenfalls den Bestätigungswurf, das Ergebnis (`miss`, `hit` oder `critical`) und die Schadenswürfe je Anteil. Die bisherige `targetId` auf oberster Ebene enthält die ID bei einem gemeinsamen Ziel und ist bei mehreren Zielen `null`. `damageTotal` gibt die auf mindestens 0 begrenzte Summe an. `nonlethalMinimum` kennzeichnet einen Treffer mit 1 Punkt nichttödlichem Mindestschaden. Die Vorschau liest den Kampf-Snapshot. Version, Trefferpunkte, Zugfolge und Protokoll bleiben erhalten. Ein neuer Aufruf ohne `previewToken` würfelt erneut.

`conditionAttackPenalty` nennt den Zustandsmalus für Angriff und Kritbestätigung. `attackBonus` je Schritt enthält den wirksamen Gesamtbonus einschließlich einer eventuellen GM-Korrektur. Bei Kränkelnd zieht der Server am gekennzeichneten Waffenschadensanteil 2 vom Modifikator ab. `weaponDamagePenalty` am Schadensanteil macht den Abzug sichtbar. Bei einem multiplizierten Anteil gilt der wirksame Modifikator für jede Wiederholung des Wurfs. Fehlt bei einem Schritt die Waffenschaden-Kennzeichnung und hat der Schritt unbestimmte Anteile, meldet dessen `manualWeaponDamagePenalty` den vom GM zu prüfenden Betrag. Für die Kompatibilität enthält auch die gesamte Vorschau diesen Betrag, sobald ein Schritt eine manuelle Prüfung benötigt.

Für eine Neuberechnung sendet der Client dieselbe Sequenz und geordnete Zielzuordnung mit `previewToken` und `adjustments`. Jeder Eintrag enthält einen eindeutigen `attackIndex` ab 0 und optional `attackDie`, `confirmationDie` (jeweils 1 bis 20) oder `attackBonus` (Int32). Ein manuell gesetzter Bonus ersetzt den berechneten Gesamtbonus. Weggelassene oder auf `null` gesetzte Werte verwenden die ursprünglichen Würfe und den berechneten Bonus. Der Server behält die übrigen Würfe bei. Bei neu entstandenen Treffern und Krits zeigt er die zusätzlich benötigten Würfe an. Eine ungültige Zuordnung oder ein ungültiger Wert ergibt 400.

### NSC-Angriff bestätigen

`POST /api/combats/{id}/attack-review` erwartet `previewToken` und `damageByTarget`. Die Liste enthält je verschiedener Ziel-ID genau einen Eintrag mit `targetId` und endgültigem TP-Schaden als `amount` (Int32 ab 0). Der Client fasst die Schritte desselben Ziels zuvor zusammen. Bei einer einzigen Ziel-ID kann er alternativ wie bisher einen einzelnen `amount` auf oberster Ebene senden. Die Antwort liefert unter `targets` je Ziel-ID die zugeordneten `attackIndices` ab 0 und die voraussichtlichen TP-Stände als `hitPoints`. Bei einem Ziel steht die Änderung zusätzlich wie bisher in `hitPoints` auf oberster Ebene. Das `confirmationToken` ist serverseitig geschützt und an die geprüften Beträge, Sequenz, Zielzuordnung und Kampfversion gebunden. Die Prüfung arbeitet lesend. Bei einem ungültigen Token, fehlerhaften Zielbeträgen oder TP außerhalb des Int32-Bereichs gilt 400.

`POST /api/combats/{id}/turn-commands` bestätigt mit `action: npcAttack`, `requestId` und `confirmationToken`. Der Befehl speichert die TP aller Ziele und den privaten Protokolleintrag atomar. Auch eine bestätigte Aktion mit 0 TP-Schaden erhält einen Eintrag. Im Log stehen die Sequenz unter `attackSequenceName`, der angreifende NSC als `beforeCombatantId` und die bestätigten Ergebnisse unter `attackTargets` im Format der Prüfung. Bei einem Ziel stehen wie bisher auch `target` und `hitPoints` zur Verfügung. Ursprüngliche Würfe und Änderungen vor der Bestätigung sind temporär. Die Zielliste nutzt das vorhandene JSONB-Feld. Prüfung und Bestätigung verlangen dieselben Besitz-, CSRF- und Versionsprüfungen wie Zugbefehle. Eine wiederholte Request-ID wendet den Schaden nur einmal an. Eine neue Request-ID benötigt nach einem bestätigten Befehl eine neue Vorschau und Prüfung für die aktuelle Version.

### Jüngsten Kampfbefehl rückgängig machen

`POST /api/combats/{id}/turn-commands` verarbeitet `action: undo`, `requestId` und `undoSequence`. Die Sequenz ist der positive Dezimalstring aus dem Kampfprotokoll. Bei aktivem Kampf steht `canUndo: true` am jüngsten Spielbefehl, sofern er rücknehmbar ist. Pause und Fortsetzen zählen für diese Auswahl nicht. Die aktuelle Version und die jüngste relevante Sequenz werden beim Speichern unter der Kampfsperre erneut geprüft. Bei fehlendem `If-Match` gilt 428, bei veralteter Kampfversion 412. Eine ältere Sequenz, ein nicht rücknehmbarer Eintrag oder eine abgeschlossene Rücknahme ergeben 409. Wiederholungen derselben Request-ID erhalten den aktuellen Stand. Sitzung, Besitzprüfung und CSRF gelten wie für andere Zugbefehle.

Eine erfolgreiche Rücknahme schreibt den wiederhergestellten Stand und den Logeintrag `undo` gemeinsam. `undoneSequence` referenziert den ursprünglichen Eintrag als Dezimalstring. Bei TP-Änderungen enthält `hitPoints` die Werte vor und nach der Rücknahme. Bei einer NSC-Sequenz mit Zielliste stehen diese Werte je Ziel in `attackTargets`. Neue Zugbefehle speichern den vorherigen Zugstand im vorhandenen JSONB-Feld. Hat der Zugbefehl Zustände beendet, stellt Undo auch diese samt Ablaufdaten wieder her. Beim auslösenden Befehl und bei Undo nennt `expiredConditions` je Ziel-ID die betroffenen Zustände. Die TP-Werte vorhandener TP-Befehle sind mit Undo kompatibel. Zugbefehle ohne vollständigen Vorzustand bleiben unverändert im Log.

### Zustand an einer beliebigen Kampffigur setzen

`POST /api/combats/{id}/turn-commands` akzeptiert `action: applyCondition`, `requestId`, `combatantId`, `condition` und optional dieselbe `conditionDuration` wie im SC-Dialog. Jeder Teilnehmer im aktiven Kampf mit bestätigter Initiative ist als Ziel zulässig. Der Befehl nutzt den vorhandenen Versions-, Wiederholungs- und Undo-Schutz. Unbekannte oder bereits aktive Zustände werden abgelehnt. Die vier Verletzungsstatus laufen über `injury`.

`effectiveArmorClass` enthält je Teilnehmer die drei angepassten RK-Werte `armorClass`, `touchArmorClass` und `flatFootedArmorClass`. Die Angriffsvorschau berücksichtigt zusätzlich Angriffsart und Ziel pro Schritt. Grenzen der Berechnung stehen im [Domänenmodell](../docs/DOMAIN_MODEL.md#zustandskatalog-des-grundregelwerks).

### Gespeicherten Kampfzustand entfernen

`POST /api/combats/{id}/turn-commands` verarbeitet `action: removeCondition`, `requestId`, `combatantId` und `condition` als gespeicherte `kind`-Kennung. Der Zielteilnehmer muss zum laufenden Kampf gehören und den Zustand führen. Ist der Zustand nicht vorhanden, antwortet der Server mit 409. Kampfantworten führen vorhandene Zustände je Teilnehmer unter `conditions`. Im Protokoll enthält `condition` die `kind`-Kennung und `isApplied` nach der Änderung. Undo stellt den vorherigen Zustandssatz wieder her. Version, CSRF, Besitzprüfung und Wiederholung verwenden den gemeinsamen Zugbefehlspfad.

### Wirksame Rettungswurf-Modifikatoren

Kampfantworten liefern zusätzlich `effectiveSavingThrows` als Objekt mit Kampfteilnehmer-IDs als Schlüsseln. Je Figur enthält es `fortitudeSave`, `reflexSave`, `willSave` und den eingerechneten `conditionPenalty`. Die `statistics` am Teilnehmer enthalten die gespeicherten Basiswerte. Der Server leitet die wirksamen Werte beim Antworten aus dem Zustandssatz ab. Entfernen und Undo wirken sich damit direkt auf die nächste Kampfantwort aus. Die Berechnung verwendet das vorhandene Schema. [D-041](../docs/DECISIONS.md#d-041--angriffs--und-rettungswurf-mali-aus-zuständen--08122026--f)

### Laufende Kämpfe und Kampfprotokoll

`GET /api/combats/active` liefert die aktiven und pausierten Kämpfe des angemeldeten Besitzers, neueste Starts zuerst. Die Zusammenfassung enthält `id`, `name`, `status`, `startedAt` und `closedAt`. Zum Wiederöffnen lädt der Client den Kampf über `GET /api/combats/{id}`.

`GET /api/combats/{id}/log` liefert dem Besitzer bis zu 30 bestätigte Befehle in absteigender Ausführungsreihenfolge. Die Antwort enthält `entries` und `nextBefore`. Für die nächste Seite übergibt der Client den zurückgegebenen Cursor als `before`. Jede `sequence` und der Cursor sind Dezimalstrings. Einträge enthalten die Aktion, Zeit, Runde und aktive Figur vorher und nachher sowie ggf. Beschreibung, Auslöser, geänderte Reihenfolge und Initiative. Bei Pause und Fortsetzen vor der Initiativebestätigung sind Runde und Figuren-ID jeweils `null`. Die Oberfläche ergänzt die gespeicherten Zeitpunkte für Start, Initiativebestätigung und Abschluss oder Abbruch. Beide Routen verlangen HTTPS und Sitzung. Für fremde oder fehlende Protokolle gilt 404.

## Lokal bauen und testen

Im Verzeichnis `backend/` mit dem .NET-10-SDK ausführen:

```sh
dotnet build PathfinderElements.slnx --configuration Release
dotnet test PathfinderElements.slnx --configuration Release --no-build
```

Die Integrationstests starten den Einstiegspunkt mit `WebApplicationFactory`. Der Standardlauf prüft Healthchecks, Anmeldung, Sitzungsablauf, Passwort-Reset, Validierung und den Abgleich des PostgreSQL-Modells mit dem Migrations-Snapshot. Der isolierte Compose-Test führt zusätzlich EF-Schreib-/Lesezugriffe und die authentifizierten Abläufe für Bibliothek, Encounter und Kampfstart mit PostgreSQL aus.

## API starten

```sh
dotnet run --project src/PathfinderElements.Api -- --urls http://127.0.0.1:5080
```

Aus einem zweiten Terminal zeigt `curl -i http://127.0.0.1:5080/health/live` den Statuscode.
