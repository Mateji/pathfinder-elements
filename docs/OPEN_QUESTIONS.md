# OPEN QUESTIONS — Vor fachlicher Umsetzung zu klären

**Stand:** 10.12.2026. Fragen werden vor dem jeweils betroffenen Umsetzungsschritt geklärt.

| ID | Priorität | Frage / Entscheidung | Betroffener Meilenstein |
| --- | --- | --- | --- |
| OQ-01 | entschieden | Name und maximale TP können je Teilnehmer lokal gesetzt werden. Feldweise Vererbung und Anzeige späterer Änderungen am betroffenen Feld. [D-032](DECISIONS.md#d-032--lokale-teilnehmerwerte-in-vorbereiteten-encountern--02122026--f) | M2/M3 |
| OQ-02 | entschieden | Archivierte Vorlagen bleiben in vorbereiteten Encountern nutzbar. Endgültiges Löschen setzt voraus, dass keine Verweise aus vorbereiteten Encountern bestehen. [D-028](DECISIONS.md#d-028--archivieren-und-löschen-von-bibliotheksvorlagen--25112026--f) | M2/M3 |
| OQ-03 | teilweise entschieden | Ein Ziel je Angriffsschritt mit gemeinsamer Prüfung aller TP-Änderungen und Bestätigung der Sequenz ist umgesetzt. Der Automatisierungsumfang von Gelegenheitsangriffen, Tarnung, Schadensreduktion und Resistenzen bleibt offen. [D-042](DECISIONS.md#d-042--ein-ziel-je-nsc-angriffsschritt--09122026--f) | M5 |
| OQ-04 | teilweise entschieden | Erschüttert und Kränkelnd wirken bei Bestätigung sofort und können anhand von Rundenzahl und Zugbezug automatisch auslaufen. Der Ablauf folgt der Bezugsfigur und prüft beim Anspringen die tatsächlich erreichten Grenzen. Der Katalog umfasst seit 10.12.2026 alle Grundregelwerkszustände. Die Grenzen der automatischen Berechnung stehen im [Domänenmodell](DOMAIN_MODEL.md#zustandskatalog-des-grundregelwerks). [D-043](DECISIONS.md#d-043--zustandsdauer-mit-zugbezug--09122026--f) · [D-046](DECISIONS.md#d-046--erreichte-zuggrenzen-für-den-zustandsablauf--09122026--f) | M5/M6 |
| OQ-05 | teilweise entschieden | Der Malus bei Kränkelnd kann anhand des separat gekennzeichneten Waffenschadensanteils berechnet werden. Für weitere Automatik bleiben aufgeschlüsselte Attributs-, RK- und Ausrüstungswerte offen. [D-044](DECISIONS.md#d-044--waffenschaden-bei-kränkelnd--09122026--f) | M6 |
| OQ-06 | entschieden | Der jüngste Kampfbefehl lässt sich einmal rückgängig machen. Eine weitere Rücknahme ist nach einem neuen Kampfbefehl möglich. [D-039](DECISIONS.md#d-039--jüngsten-kampfbefehl-rückgängig-machen--08122026--f) | M5 |
| OQ-07 | entschieden | Der GM löst Abwarten und Bereithalten manuell aus. Bereithalten hält Aktion und Auslöser als Freitext fest. [D-036](DECISIONS.md#d-036--abwarten-und-bereithalten-auslösen--02122026--f) | M4 |
| OQ-08 | mittel | Was ist eine „Position“: Freitext, Raum/Zonen oder nur farbliche Battlemap-Markerzuordnung? | M3/M7 |
| OQ-09 | entschieden | Der GM kann alle Figuren frei umsortieren. Die abweichende Zugfolge ist gekennzeichnet und die Würfe bleiben sichtbar. [D-035](DECISIONS.md#d-035--manuelle-zugfolge--02122026--f) | M4 |
| OQ-10 | entschieden | Jeder neue Kampf erhält frische NSC-Würfe. Beim Wiederöffnen bleiben die gespeicherten Würfe erhalten. [D-034](DECISIONS.md#d-034--nsc-initiative-beim-kampfstart--02122026--f) | M4 |
| OQ-11 | entschieden | Je Vorbereitung höchstens ein laufender Kampf. Abschluss und Abbruch bleiben gespeichert. Ein späterer Start erzeugt einen neuen Kampf. [D-033](DECISIONS.md#d-033--kampfstart-und-erneutes-vorbereiten--02122026--f) | M3/M4 |
| OQ-12 | entschieden | Fortlaufende, feste Teilnehmernummer je Encounter. Die Standardfarben folgen einer kräftigen Palette und können einzeln geändert werden. [D-031](DECISIONS.md#d-031--nummern-und-farben-für-encounter-teilnehmer--25112026--f) | M3/M7 |
| OQ-13 | entschieden | ASP.NET Core Identity, zwölf Stunden absolute Sitzungsdauer, Kontoanlage und Passwort-Reset per Server-CLI. [D-026](DECISIONS.md#d-026--login-und-wiederherstellung-für-release-1--24112026--f) | M1 |
| OQ-14 | mittel | Die Bibliotheksoberfläche übersetzt Feldnamen, Status- und Validierungstexte. Namen, Schadensarten als Freitext und andere eingegebene Inhalte bleiben im Original. Wie werden kuratierte Inhalte und künftige PF1E-Regelbegriffe lokalisiert? [D-027](DECISIONS.md#d-027--ui-sprache-zur-laufzeit--25112026--v) | Bei kuratierten Inhalten und weiteren Regelfunktionen |
| OQ-15 | mittel | API-Betrieb: Caddy bereits auf Host? Welche Domain/Netzwerke/Containergrenzen/Backup-Retention? | M1 |
| OQ-16 | entschieden | Veraltete Befehle werden abgelehnt. Der GM lädt den aktuellen Stand ausdrücklich. Dieselbe bestätigte Request-ID wird nur einmal angewendet. [D-037](DECISIONS.md#d-037--versionskonflikte-im-kampf--02122026--f) | M1/M4 |
| OQ-17 | entschieden | Versionierter, atomarer JSON-Import. Identische Importdaten werden pro Konto einmal angelegt. Der JSON-Export folgt später. [D-030](DECISIONS.md#d-030--versionierter-bibliotheksimport--25112026--f) | M2 |
| OQ-18 | entschieden | Der SC-Dialog erfasst Schaden und/oder einen Zustand gegen ein Ziel. Heilung bleibt im TP-Editor. [D-040](DECISIONS.md#d-040--sc-aktion-mit-manuell-verwalteten-zuständen--08122026--f) | M5 |
| OQ-19 | entschieden | Das private Kampfprotokoll hält das bestätigte Ergebnis und die TP-Änderung fest. Ursprüngliche Würfe und verworfene Änderungen werden nur für den Dialog verwendet. [D-038](DECISIONS.md#d-038--nsc-angriff-bestätigen-und-protokollieren--08122026--f) | M5 |
| OQ-20 | entschieden | Statusvorschläge anhand erfasster Werte einschließlich Konstitution. Der GM bestätigt oder korrigiert den Vorschlag. [D-045](DECISIONS.md#d-045--statusvorschläge-auf-basis-der-konstitution--09122026--f) | M5/M6 |

## Vorgehensweise

Wenn eine Frage ein Feature blockiert: 2–3 Optionen mit Konsequenzen formulieren, Entscheidung vom Auftraggeber einholen, in `DECISIONS.md` dokumentieren und erst dann umsetzen. Andere unabhängige Aufgaben können parallel weitergehen.
