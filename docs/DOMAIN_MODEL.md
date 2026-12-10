# DOMAIN MODEL — Fachmodell (konzeptioneller Entwurf)

**Version:** 0.2 · **Status:** Architekturvorschlag mit festgelegten fachlichen Invarianten; keine fertige Datenbankschema-Definition.

## Begriffstrennung

| Objekt | Verantwortlichkeit | Quelle/Status |
| --- | --- | --- |
| `User` | Eigentümer der privaten Daten; zunächst ein Konto, später mehrere | FESTGELEGT |
| `CharacterTemplate` (PC) | Wiederverwendbare PC-Kampfdaten, ohne komplettes Character Sheet | FESTGELEGT |
| `MonsterTemplate` | Wiederverwendbarer NPC/Monster-Statblock und Angriffe | FESTGELEGT |
| `EncounterTemplate` | Planung eines Kampfes; referenziert Bibliothekseinträge | FESTGELEGT |
| `EncounterEntry` | Ein geplanter Teilnehmer, ggf. einer von mehreren identischen Monstern | FESTGELEGT |
| `Combat` | Gespeicherter Kampf mit stabilem Snapshot | FESTGELEGT |
| `Combatant` | Individuelle Instanz innerhalb eines Combat mit eigenen HP/Initiative/Zuständen | FESTGELEGT |
| `AttackDefinition` | Werte/Typen/Sequenzen eines Angriffs; ggf. Natur-/Fern-/Nahkampf | FESTGELEGT |
| `ConditionDefinition` | PF1E-Regeln für einen Zustand inkl. Bonusarten und Duration-Semantik | VORSCHLAG |
| `AppliedCondition` | Konkreter Zustand und Ablaufzeitpunkt auf einem Combatant | FESTGELEGT |
| `CombatAction` | Bestätigter Befehl mit Ergebnis, Zeitpunkt und ausführender Figur | FESTGELEGT |
| `CombatEvent` | Unveränderbarer Protokolleintrag einer bestätigten Zustandsänderung | VORSCHLAG |
| `InitiativeEntry` | Rolle innerhalb der aktuellen Initiativefolge, nicht nur statischer Index | VORSCHLAG |

### Wichtig: Vorlage vs. Instanz vs. Snapshot

- **Bibliotheksvorlage:** kanonische kampfrelevante Daten. Anpassungen sind in noch nicht gestarteten Encountern sichtbar.
- **EncounterEntry:** referenziert Bibliotheksvorlage über stabile ID, ist einzeln identifizierbar (auch bei mehrfachen gleichen Monstern) und speichert nur geplante Abweichungen; Anzahl im Editor standardmäßig 1.
- **Combatant:** bei Kampfstart aus Vorlage/EncounterEntry erzeugter Snapshot, damit laufende und abgeschlossene Kämpfe durch spätere Bibliotheksänderungen nicht nachträglich mutieren.
- **Overrides:** Ein Teilnehmer kann Name und maximale TP lokal festlegen. Alle übrigen Werte erbt er aus der Bibliotheksvorlage. [D-032](DECISIONS.md#d-032--lokale-teilnehmerwerte-in-vorbereiteten-encountern--02122026--f)

## Bibliotheksvorlagen in M2

`CharacterTemplate` und `MonsterTemplate` sind eigenständige Bibliothekseinträge mit stabiler UUID, verpflichtendem `OwnerUserId` und einem Namen. Gleichlautende Namen sind möglich, weil die UUID den Eintrag identifiziert. Die Vorlage speichert den eingegebenen Namen. Die Lokalisierung kuratierter Inhalte bleibt in OQ-14 offen.

Das Backend speichert die Vorlagen in `character_templates` und `monster_templates`. Beide Tabellen referenzieren ein vorhandenes Konto und indizieren den Besitzer für spätere Abfragen. Der Fremdschlüssel blockiert das Löschen eines Kontos mit vorhandenen Vorlagen.

Jede Vorlage speichert den Archivstatus und eine Version für konkurrierende Schreibzugriffe. Archivierte Vorlagen bleiben über ihre UUID abrufbar und fehlen in der Standardauswahl. Vorbereitete Encounter behalten ihre Referenz. Restriktive Fremdschlüssel verhindern das Löschen verwendeter Vorlagen. [D-028](DECISIONS.md#d-028--archivieren-und-löschen-von-bibliotheksvorlagen--25112026--f)

| Pflichtfelder des gemeinsamen `CombatStatistics`-Werts | Bedeutung |
| --- | --- |
| `MaxHitPoints` | Maximale TP/HP der Vorlage, mindestens 1 |
| `InitiativeModifier` | Gesamter Initiative-Modifikator für den späteren NPC-Wurf und den Gleichstand bei PCs und NPCs |
| `ArmorClass`, `TouchArmorClass`, `FlatFootedArmorClass` | Normale RK, Berührungs-RK und RK auf dem falschen Fuß als eigenständige Werte |
| `FortitudeSave`, `ReflexSave`, `WillSave` | Gesamtmodifikatoren für Zähigkeit, Reflex und Wille |

Initiative und Rettungswürfe können auch negative Modifikatoren haben. Die drei RK-Werte werden einzeln aus dem Charakterbogen oder Statblock übernommen. [PF1E-Bestiary zur Struktur von Statblocks](https://legacy.aonprd.com/bestiary/introduction.html)

Ausgewürfelte Initiative, aktuelle und temporäre HP, Zustände und Zugfolge gehören zur Kampf-Instanz. Die Daten der Angular-Demo zeigen den Tracker mit bereits ausgewürfelter Initiative. Für die Angriffs- und Rettungswurf-Mali aus Erschüttert und Kränkelnd genügen die gespeicherten Gesamtwerte. Weitere Attributswerte, Bonustypen und situative Modifikatoren bleiben in OQ-05 offen. [D-041](DECISIONS.md#d-041--angriffs--und-rettungswurf-mali-aus-zuständen--08122026--f)

### Angriffssequenzen von Monstervorlagen

Eine `AttackSequence` benennt eine Auswahl aus einem oder mehreren geordneten `AttackDefinition`-Schritten. Ein Einzelangriff hat einen Schritt, ein voller Angriff kann mehrere Schritte mit unterschiedlichen Boni enthalten. Jeder Schritt speichert Nah- oder Fernkampf, das Merkmal natürlicher Angriff, den Gesamt-Angriffsbonus, die Ziel-RK (normal oder Berührung), die untere Grenze des Kritbereichs und den Kritmultiplikator.

Jeder Schadensanteil speichert Würfelanzahl, Seitenzahl, festen Modifikator, die Schadensart als eingegebenen Text und die Angabe, ob der Anteil bei einem Krit multipliziert wird. Die optionale Kennzeichnung `isWeaponDamage` unterscheidet den Waffenschaden, anderen Schaden und eine unbestimmte Quelle. Pro Schritt kann der GM einen Waffenschadensanteil kennzeichnen. Vorhandene Bibliotheksdaten und Kampf-Snapshots beginnen mit unbestimmter Quelle. Hinweise des GM können Sonderfälle festhalten. Bei der M5-Angriffsberechnung kann jeder Schritt einer gespeicherten Sequenz ein eigenes Ziel haben. Weitere Sonderfälle bleiben in OQ-03 offen. [NSC-Angriffsvorschau](#nsc-angriffsvorschau-in-m5) · [PF1E-Regeln zu Angriff und kritischem Schaden](https://legacy.aonprd.com/coreRulebook/combat.html#damage)

Die Sequenzen gehören zum Aggregat der Monstervorlage. PostgreSQL speichert sie geordnet in `monster_templates.attack_sequences`. Eine Änderung der Sequenzen ändert die Vorlagenversion. Beim Kampfstart gehören die Angriffsdefinitionen zum Snapshot der Kampf-Instanz.

### Bibliotheksimport

Ein gültiges Importdokument legt eigene PC- und Monstervorlagen an. Die API ermittelt den Besitzer aus der Sitzung und vergibt für jeden Eintrag eine neue UUID. Der Importbeleg in `library_import_receipts` ist pro Besitzer und Fingerabdruck des versionierten Dokuments eindeutig. Er wird zusammen mit den Vorlagen gespeichert und bleibt beim späteren Bearbeiten oder Löschen einzelner Vorlagen erhalten. [D-030](DECISIONS.md#d-030--versionierter-bibliotheksimport--25112026--f)

## Vorbereitete Encounter in M3

`PreparedEncounter` entspricht dem konzeptionellen `EncounterTemplate`. Er hat eine UUID, einen Besitzer, einen Namen und eine Version. `EncounterParticipant` entspricht `EncounterEntry`. Jeder Teilnehmer hat seine eigene UUID und genau einen Fremdschlüssel zu einer PC- oder Monstervorlage. Die API prüft beim Hinzufügen aus der Bibliothek unter einer Datenbanksperre, dass die Vorlage aktiv ist und demselben Konto gehört. Beim Öffnen liest sie den Archivstatus aus der aktuellen Vorlage und ermittelt den wirksamen Namen und die maximalen TP feldweise. Aktuelle und temporäre TP gehören zum gespeicherten Kampf. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

Jeder Teilnehmer speichert eine feste `Number` und eine änderbare `Color` als RGB-Hexwert. Die Teilnehmernummer ergänzt die UUID als sichtbares Kurzlabel. Sie ist innerhalb eines Encounters eindeutig. `NextParticipantNumber` wird beim Hinzufügen unter derselben Versionsprüfung und in derselben Transaktion wie die Teilnehmer fortgeschrieben. [D-031](DECISIONS.md#d-031--nummern-und-farben-für-encounter-teilnehmer--25112026--f)

Für `NameOverride` und `MaxHitPointsOverride` speichert der Teilnehmer je einen optionalen lokalen Wert und den zugehörigen Vorlagenwert bei der letzten lokalen Änderung. Der Vergleich mit diesem Ausgangswert steuert den Hinweis. Ein leeres Wertepaar steht für Vererbung. Bestandsdaten erhalten durch `AddEncounterParticipantOverrides` leere Wertepaare. [D-032](DECISIONS.md#d-032--lokale-teilnehmerwerte-in-vorbereiteten-encountern--02122026--f)

Eine Encounter-Kopie erhält eine neue UUID und Version für denselben Besitzer. Ihre Teilnehmer erhalten neue UUIDs und behalten Nummern, Farben, Bibliotheksverweise und lokale Werte samt Ausgangswerten. `NextParticipantNumber` wird übernommen. Die restriktiven Fremdschlüssel schützen auch die Verweise der Kopie.

## Gespeicherter Kampfstart in M3

`Combat` speichert Besitzer, UUID, Quell-Encounter-ID, den übernommenen Namen, Startzeit, Status, gegebenenfalls Endzeit und eine Version. Die Start-Request-ID ist je Quell-Encounter eindeutig. Ein partieller Datenbankindex begrenzt offene Kämpfe pro Vorbereitung auf einen. Offene Kämpfe haben den Status `active` oder `paused` und eine leere Endzeit. `completed` und `aborted` setzen die Endzeit und sind für diese Kampf-ID endgültig. Die Vorbereitung kann danach einen neuen Kampf starten. [D-033](DECISIONS.md#d-033--kampfstart-und-erneutes-vorbereiten--02122026--f)

Beim Start entsteht je Teilnehmer ein `CombatantSnapshot` mit eigener UUID, Quellteilnehmer- und Vorlagen-ID, Kennzeichnung, Teilnehmerart, wirksamem Namen, wirksamen Maximal-TP und den übrigen Kampfwerten samt Angriffssequenzen. Die Quell-IDs dienen der Zuordnung. Der Kampf speichert diese Werte selbst und liest sie beim Wiederöffnen aus seinem JSONB-Snapshot. Die Start-TP und temporären TP werden pro Teilnehmer erfasst und bleiben im Snapshot getrennt. [HTTP-Vertrag](../backend/README.md#http-vertrag-des-kampfstarts)

Der optionale Eintrag `CombatantSnapshot.Injury` hält die im Kampf erfasste Konstitution und den zuletzt vom GM bestätigten Verletzungsstatus fest. Ein fehlender Eintrag bedeutet, dass es noch keine Entscheidung gibt. Der aus aktuellen TP und Konstitution abgeleitete Vorschlag ist flüchtig. Jede Bestätigung protokolliert die vorherige und neue Entscheidung gemeinsam. Bestehende JSONB-Snapshots und Protokolle bleiben lesbar.

## Combatant-Kerndaten

- `id`, `combatId`, `sourceTemplateId?`, `sourceEncounterEntryId?`, `displayName`, `side` (PC/NPC), `color`, `shortLabel`.
- `maxHitPoints`, `currentHitPoints`, `temporaryHitPoints` getrennt; negative aktuelle HP zulässig.
- Würfe und Modifikatoren in `CombatInitiative`, Runde, aktive Figur, Zugfolge und ausstehende Aktionen in `CombatTurnState`.
- Verteidigung: RK (normal/touch/flat-footed), Saves (Fort/Ref/Will), für Zustandsberechnung notwendige Einzelwerte/Bonusarten.
- Angriffe: eine oder mehrere Definitionen; volle Sequenzen mit individuellen Angriffsschritten, Schadenstypen, Critical Threat/Multiplier.
- Aktive Zustände mit Anfangs-/Ablaufpunkt und ggf. manuelle Overrides.
- `location`/Positionsnotiz optional reservieren, semantische Ausgestaltung **OFFEN**.

## Initiative zu Kampfbeginn in M4

`CombatInitiative` enthält die NSC-Würfe des Kampfs und optional eine Bestätigung mit Zeit, Request-ID und expliziter Startreihenfolge von Kampfteilnehmer-IDs. Die NSC-Würfe entstehen atomar mit dem neuen Kampf. Ein Eintrag speichert Gesamtergebnis, Gesamtmodifikator, den NSC-W20 und gegebenenfalls Entscheidungswürfe. Für einen SC wird das gemeldete Gesamtergebnis gespeichert. Die Kampfversion schützt die Bestätigung vor konkurrierenden Änderungen. Die zusätzliche JSONB-Spalte `initiative` ist für vorhandene Kämpfe zunächst leer. Historische Kämpfe ohne erfasste Initiative behalten ihren gespeicherten Stand. Beim ersten Bestätigen eines vorhandenen laufenden Kampfs werden dessen fehlende NSC-Würfe erzeugt. [D-034](DECISIONS.md#d-034--nsc-initiative-beim-kampfstart--02122026--f) · [HTTP-Vertrag](../backend/README.md#initiative-bestätigen)

### Aktuelle Zugfolge in M4

`CombatTurnState` speichert Runde, aktive Kampfteilnehmer-ID, aktuelle Reihenfolge und die für die Überraschungsrunde ausgewählten IDs. Runde 0 bezeichnet die Überraschungsrunde. Die Initiative-Bestätigung erzeugt die Zugfolge und setzt die erste teilnahmeberechtigte Figur aktiv. Manuelles Umordnen speichert eine Permutation der aktuellen Reihenfolge. Die bestätigte Startreihenfolge und die Würfe stehen weiterhin in `CombatInitiative`.

Jeder bestätigte Zugbefehl schreibt gemeinsam mit dem neuen Kampfstand einen Eintrag in `combat_turn_commands`. Der Eintrag enthält Aktion, Request-ID, Sequenz, Zeitpunkt sowie Runde und aktive Figur vor und nach dem Befehl. Beim Umordnen kommen die bisherigen und neuen Reihenfolgen hinzu. `AddCombatTurns` ergänzt die zugehörigen Tabellen und Felder und setzt für bereits laufende Kämpfe mit bestätigter Initiative Runde 1 aus der gespeicherten Startreihenfolge. [D-035](DECISIONS.md#d-035--manuelle-zugfolge--02122026--f) · [HTTP-Vertrag](../backend/README.md#zugbefehle)

Der Zugstand enthält optional ausstehende Aktionen, geänderte Initiativewerte und unterbrochene Teilnehmer. Beim Auslösen wird die handelnde Figur an ihrem neuen Platz in die bestehende Reihenfolge eingefügt und ihr alter Platz entfernt. Unterbrechungen werden von innen nach außen fortgesetzt. Diese Felder erweitern die bestehenden JSONB-Daten. Alte Datensätze ohne diese Felder werden als leer gelesen. [D-036](DECISIONS.md#d-036--abwarten-und-bereithalten-auslösen--02122026--f)

Die Protokollansicht liest die vorhandenen Zugbefehle in absteigender Sequenz. Start, Initiativebestätigung und Endstatus werden aus den gespeicherten Zeitpunkten am Kampf ergänzt. Damit stehen auch gespeicherte M4-Kämpfe ohne Datenmigration in der Protokollansicht zur Verfügung. [HTTP-Vertrag](../backend/README.md#laufende-kämpfe-und-kampfprotokoll)

Pausieren und Fortsetzen ändern den Kampfstatus und die Version gemeinsam mit einem Eintrag in `combat_turn_commands`. Initiative, Teilnehmer und Zugstand bleiben gespeichert. Vor der Initiativebestätigung haben die Einträge keine Runde und keine aktive Figur. Für Undo zählt der jüngste Spielbefehl. Die Migration `AddCombatPause` erweitert die Statusbedingung in PostgreSQL. [HTTP-Vertrag](../backend/README.md#kampf-pausieren-und-fortsetzen)

## Manuelle Trefferpunkte in M5

Ein manueller TP-Befehl aktualisiert ausschließlich die aktuellen und temporären TP der gewählten Kampfteilnehmer-ID im gespeicherten Kampf. Der Eintrag in `combat_turn_commands` enthält Ziel, Operation, Betrag und beide TP-Stände vor und nach der Änderung. Die zusätzlichen Angaben liegen im vorhandenen JSONB-Feld. Ältere Befehle bleiben lesbar. [HTTP-Vertrag](../backend/README.md#manuelle-trefferpunkte)

### Bestätigter SC-Schaden in M5

`PlayerDamage` speichert den bestätigten Schaden für eine andere Figur im selben Kampf und nutzt dabei dieselbe TP-Berechnung wie der manuelle Editor. Der handelnde SC ist die aktive Figur zum Zeitpunkt der Bestätigung. Ihre ID steht zusammen mit Runde, Ziel-ID und den TP-Ständen im vorhandenen Protokolleintrag. Der Befehl verändert weder die aktive Figur noch die Zugfolge. [HTTP-Vertrag](../backend/README.md#sc-schaden)

## NSC-Angriffsvorschau in M5

`NpcAttackPreview` ist ein berechnetes Ergebnis aus dem Kampf-Snapshot. Der GM wählt eine gespeicherte Sequenz des aktiven NSC. Jeder Schritt verwendet den wirksamen Gesamt-Angriffsbonus und die dafür modellierte normale oder Berührungs-RK seiner Zielfigur. Ein Treffer kann einen weiteren W20 zur Kritbestätigung auslösen. Bei einem bestätigten Krit werden die markierten Schadensanteile so oft unabhängig gewürfelt, wie der Multiplikator angibt. Ein durch Abzüge unter 1 gesunkener Schadenswurf wird als nichttödlicher Mindestschaden ausgewiesen. Die Vorschau arbeitet lesend. Weitere situative Modifikatoren und Sonderfälle bleiben in OQ-03 offen. [Wirksame Werte](#wirksame-angriffswerte-und-rettungswürfe) · [HTTP-Vertrag](../backend/README.md#nsc-angriffsvorschau) · [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#attack)

Für die manuelle Korrektur trägt der GM bei Bedarf einen anderen Angriffs-W20, Bestätigungs-W20 oder Gesamtbonus je Angriffsschritt ein. Der geschützte Nachweis der Vorschau enthält den Zufallsstartwert. Angriffe, Bestätigungswürfe und Schadensanteile verwenden getrennte Folgen. Dadurch bleiben bereits angezeigte Würfe reproduzierbar, auch wenn ein korrigierter Treffer zusätzliche Würfe benötigt. [HTTP-Vertrag](../backend/README.md#nsc-angriffsvorschau)

### Bestätigter NSC-Angriff

Der GM prüft den endgültigen Gesamtbetrag je gewähltem Ziel. Die Projektion und die spätere Bestätigung verwenden dieselbe TP-Berechnung. Ein geschützter Nachweis bindet die Beträge an die Kampfversion und die geordnete Zielauswahl. Die Bestätigung aktualisiert die TP aller Ziele und fügt in derselben Transaktion einen `NpcAttack`-Protokolleintrag hinzu. Er enthält Sequenz, Runde, Angreifer und je Ziel die zugeordneten Schrittindizes sowie die bestätigten TP-Daten. Die Zielliste liegt im bestehenden JSONB-Feld. Ältere Befehle mit einem einzelnen Ziel bleiben lesbar und rücknehmbar. Vorläufige Würfe und Korrekturen gehören zur Vorschau. [D-042](DECISIONS.md#d-042--ein-ziel-je-nsc-angriffsschritt--09122026--f) · [HTTP-Vertrag](../backend/README.md#nsc-angriff-bestätigen)

## Rücknahme des jüngsten Kampfbefehls in M5

Neue Befehle mit Änderung der Zugsteuerung speichern den vollständigen `CombatTurnState` vor der Aktion in `combat_turn_commands.change.beforeTurn`. Damit lassen sich auch ausstehende Aktionen, Initiativeänderungen und der Stapel unterbrochener Züge exakt wiederherstellen. TP-Befehle verwenden die bereits gespeicherten alten Werte beider TP-Vorräte. Das gilt auch für vorhandene TP-Befehle. Ältere Zugbefehle mit unvollständigem Vorzustand bleiben im Log und sind von Undo ausgenommen.

Der Server prüft unter der Kampfsperre, ob die übergebene Sequenz der jüngste Eintrag ist. Eine Rücknahme stellt die gespeicherten Werte wieder her, setzt eine neue Kampfversion und schreibt `Undo` mit `undoneSequence` in derselben Transaktion. Der originale Eintrag bleibt erhalten. Die ergänzten Angaben verwenden das vorhandene JSONB-Feld. [D-039](DECISIONS.md#d-039--jüngsten-kampfbefehl-rückgängig-machen--08122026--f) · [HTTP-Vertrag](../backend/README.md#jüngsten-kampfbefehl-rückgängig-machen)

## Gespeicherte Kampfzustände

`CombatantSnapshot.Conditions` speichert angewandte Zustände anhand ihrer stabilen `kind`-Kennung. Ein fehlendes, leeres oder auf `null` gesetztes Feld entspricht einer Figur ohne gespeicherte Zustände. Die Daten gehören zur Kampf-Instanz und nutzen ihr vorhandenes JSONB-Feld. Beim Entfernen speichert der Befehl den vorherigen und den neuen Zustandssatz. Undo kann den vollständigen vorherigen Zustandssatz wiederherstellen und protokolliert die Umkehrung. [HTTP-Vertrag](../backend/README.md#gespeicherten-kampfzustand-entfernen)

Eine bestätigte SC-Aktion kann den Zustandssatz um einen Eintrag aus `conditionKinds` und zugleich die TP derselben Figur ändern. Der Befehl speichert beide vorherigen und neuen Datenstände gemeinsam. Undo stellt bei diesem Befehl beide Änderungen gemeinsam wieder her. Die manuell verwalteten Einträge halten fest, welche Zustände aktiv sind. [D-040](DECISIONS.md#d-040--sc-aktion-mit-manuell-verwalteten-zuständen--08122026--f)

Ein befristeter Zustand speichert zusätzlich `expiry` mit der frühesten Runde, stabiler ID der Bezugsfigur und Zugbeginn oder Zugende. Die Anwendung berechnet die früheste Runde einmal aus der aktuellen Runde plus Rundenzahl. Die Zugsteuerung meldet die tatsächlich erreichten Grenzen. Ein Zugbefehl, der einen oder mehrere Zustände beendet, speichert je Ziel die vorherigen und neuen Zustandssätze atomar im Protokoll. Undo stellt die Zustandssätze zusammen mit dem vorherigen Zug wieder her. Aus Bestandsdaten ohne `expiry` werden weiterhin manuell verwaltete Zustände. [D-046](DECISIONS.md#d-046--erreichte-zuggrenzen-für-den-zustandsablauf--09122026--f)

### Zustandskatalog des Grundregelwerks

Der GM kann in den Details jedes Teilnehmers einen Zustand hinzufügen. 29 Kennungen betreffen Figuren. `broken` vermerkt beschädigte Ausrüstung bei ihrem Träger. Die vier Verletzungsstatus `disabled`, `dying`, `stable` und `dead` gehören zur bestätigten Einzelentscheidung unter `injury`. Quelle sind die [PF1E-Zustände](https://legacy.aonprd.com/coreRulebook/glossary.html#conditions).

| Einfluss auf gespeicherte Kampfwerte | Umsetzung |
| --- | --- |
| Furcht und Kränkelnd | Erschüttert oder Verängstigt ergibt −2 auf Angriff und Rettungswürfe. In Panik ergibt −2 auf Rettungswürfe. Bei mehreren Furchtmarkierungen gilt die höchste Stufe einmal. Kränkelnd wirkt zusätzlich auf Angriff, Rettungswürfe und gekennzeichneten Waffenschaden. |
| Weitere Angriffsmali | Geblendet −1, Verstrickt −2, Ringend −2 auf die modellierten regulären Angriffe. Im Haltegriff ersetzt Ringend. Liegend ergibt −4 auf Nahkampfangriffe. Der korrigierte Gesamtbonus gilt auch für die Kritbestätigung. |
| Verteidigung | Auf dem falschen Fuß, Blind, Betäubt, Kauernd und Im Haltegriff verwenden als normale RK den gespeicherten Wert auf dem falschen Fuß. Blind, Betäubt und Kauernd ergeben jeweils weitere −2, Im Haltegriff −4 auf die RK-Varianten. Bei einem liegenden Ziel gilt pro Angriffsschritt −4 RK gegen Nahkampf und +4 gegen Fernkampf. |
| Hilflose Ziele | Bei Hilflos, Bewusstlos, Gelähmt, Versteinert oder bestätigt Sterbend/Stabil verwendet die Vorschau die RK auf dem falschen Fuß als Ausgangswert. Der Nahkampfbonus von +4 wird bei einem zugleich liegenden Ziel bereits durch dessen RK-Malus berücksichtigt. Den genauen GE-Ersatzwert prüft der GM. |
| Manuelle Auswirkungen | Aktionsverbote, Bewegung, modifizierte Attribute, negative Stufen, individuelle Blutungsmengen, Sicht und Verfehlchance, Schadensquellen, betroffene Ausrüstung sowie die Berührungs-RK bei entzogenem GE-Bonus erfordern Einzelangaben oder Entscheidungen. Der Tracker kennt drei RK-Gesamtwerte. Bereits gewürfelte Initiative bleibt auch bei späterer Taubheit erhalten. |

### Wirksame Angriffswerte und Rettungswürfe

Der Server leitet die Mali aus dem aktuellen Zustandssatz ab. Die NSC-Vorschau verwendet den wirksamen Gesamt-Angriffsbonus sowohl für den Angriff als auch für die Kritbestätigung. Eine manuelle Eingabe ersetzt den Gesamtbonus. Die Kampfantwort liefert die wirksamen Rettungswurf-Modifikatoren pro Teilnehmer. Der Waffenschadensmalus bei Kränkelnd wird auf den gekennzeichneten Anteil im Kampf-Snapshot angewendet. Bei fehlender Kennzeichnung und unbestimmten Anteilen zeigt die Vorschau den manuellen Hinweis. [D-041](DECISIONS.md#d-041--angriffs--und-rettungswurf-mali-aus-zuständen--08122026--f) · [D-044](DECISIONS.md#d-044--waffenschaden-bei-kränkelnd--09122026--f) · [PF1E-Zustände](https://legacy.aonprd.com/coreRulebook/glossary.html)

## Domain-Invarianten

1. Jede `Combatant.id` ist innerhalb/über Kämpfe eindeutig; gleiche Monster teilen **keinen** Kampfzustand.
2. Ein begonnenes/abgeschlossenes Combat ändert sich nicht durch spätere Bibliotheksänderungen.
3. Max-HP ist Basiswert, Current-HP und Temp-HP sind unabhängig; Temp-HP werden nach Regelreihenfolge verbraucht.
4. Eine geplante/gewürfelte Angriffsaktion ist zunächst **nicht bestätigt**. Solange nicht bestätigt, hat sie keinen dauerhaften HP-/Status-Effekt.
5. Nur eine bestätigte zustandsändernde Aktion darf in Combat-Log/Undo-Historie aufgenommen werden.
6. Schreibaktionen erfolgen transaktional; parallele Updates erkennen Versionskonflikte oder verwenden geeignete Sperr-/Versionsstrategien.
7. Initiative ist **dynamisch**: Ready/Delay können Zugfolge und künftige Runden verändern; Liste nicht allein aus ursprünglichem Wurf rekonstruieren.
8. Modifikatorberechnung muss PF1E-Bonustypen und Stack-Regeln respektieren; fehlende Attribute => kein behaupteter automatischer Effekt.
9. Konditionsabläufe definieren einen präzisen Runden-/Zug-Zeitpunkt und sind testbar.
10. Alle privaten Aggregate gehören einem Benutzer; Besitzprüfung erfolgt serverseitig.

## Rechnen vs. Persistieren

- **Backend-Domäne:** autoritative PF1E-Regeln und Zustandsübergänge, Würfelwürfe, HP-Änderungen, Undo.
- **Frontend:** UI-Signals, Eingabeentwürfe, Anzeige und lokale Validierung; keine zweite konkurrierende PF1E-Regelengine.
- **Backend** speichert bestätigte Änderungen; ein Request sollte eine eindeutige `actionId`/Idempotency-ID tragen.

## Offene fachliche Grenzfälle

Mehrere Ziele bei vollen Angriffen, Angriff auf sich selbst, Gelegenheitsangriffe und freie Aktionen außerhalb regulärer Züge, Zustandsbeginn zum Zeitpunkt der Aktion und Stack-Regeln für gleiche Bonusarten. Diese Themen vor dem jeweiligen Implementierungspaket entscheiden und mit Tests dokumentieren.
