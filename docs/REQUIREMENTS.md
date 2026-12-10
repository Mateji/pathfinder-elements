# REQUIREMENTS — Pathfinder Elements Combat Manager

**Version:** 0.2 · **Stand:** 19.11.2026 · **Priorität:** alle `MUSS` für Release 1, soweit in der Roadmap phasenweise geplant.

**Konventionen:** `FESTGELEGT` = vom Auftraggeber beschlossen; `OFFEN` = in `OPEN_QUESTIONS.md` zu klären. Vor einem Feature müssen die zugehörigen offenen Fragen geklärt oder eine bewusst akzeptierte manuelle Fallback-Lösung vereinbart sein.

## FR-01: Bibliothek von PCs und Monstern

- **FR-01.1 MUSS:** PCs und Monster/NPC-Vorlagen erstellen, lesen, bearbeiten und löschen/archivieren können.
- **FR-01.2 MUSS:** PCs benötigen kampfrelevante Werte, insbesondere RK/Touch-RK/auf-dem-falschen-Fuß-RK, Rettungswürfe, Max-HP und für Initiative nötige Werte. Keine vollständige PC-Charakterverwaltung mit Talenten erforderlich.
- **FR-01.3 MUSS:** Monster-Vorlagen enthalten die für ihre automatisierten Angriffe, Verteidigung, HP, Zustände und Initiative nötigen Daten. Verschiedene Angriffsarten (Nah-/Fernkampf, natürliche Angriffe) sowie Sequenzen sind modellierbar.
- **FR-01.4 MUSS:** Manuelle Dateneingabe und JSON-Import für Bibliotheksobjekte; Formatversion und Validierung dokumentieren.
- **FR-01.5 MUSS:** Änderungen an PC- und Monster-Vorlagen gelten auch für vorbereitete Encounter. Lokal gesetzte Werte bleiben wirksam. Änderungen am Vorlagenwert erscheinen am betroffenen Feld. [D-032](DECISIONS.md#d-032--lokale-teilnehmerwerte-in-vorbereiteten-encountern--02122026--f)
- **FR-01.6 MUSS:** Bereits laufende/abgeschlossene Kampfaufzeichnungen werden durch Bibliotheksänderungen nicht still verändert.

**Akzeptanztests:** Ein Monster ändern; ein vorbereiteter Encounter zeigt aktualisierte Daten. Bereits gespielte Runden behalten alte Werte. Ungültiger JSON-Import erzeugt verständliche Fehlermeldung ohne Teildaten.

**Akzeptanz für das Grundmodell in M2.** Je eine synthetische PC- und Monstervorlage wird mit eigener ID, Besitzer und allen Kampfwerten gespeichert und wieder geladen. Unterschiedliche RK-Werte, negative Modifikatoren und Modifikatoren von null bleiben unverändert. Das Modell lehnt leere Namen, leere Besitzer und maximale HP unter 1 ab. PostgreSQL verlangt einen Verweis auf ein vorhandenes Benutzerkonto. [Felder und Abgrenzung der Vorlagen](DOMAIN_MODEL.md#bibliotheksvorlagen-in-m2)

**Akzeptanz für die Bibliotheks-API in M2.** Der Besitzer kann beide Vorlagentypen anlegen, lesen, ändern und archivieren. Eine archivierte Vorlage fehlt in der Standardliste, bleibt über ihre ID abrufbar und erscheint nach Wiederherstellung wieder in der Standardliste. Eine Vorlage mit einem Verweis aus einem vorbereiteten Encounter kann erst nach Auflösung des Verweises endgültig gelöscht werden. M2 prüft die Löschsperre mit einem PostgreSQL-Testverweis. M3 prüft die Regel zusätzlich mit dem Encounter-Modell. Fremde Konten erhalten weder Listeneinträge noch Lese- oder Schreibzugriff über eine bekannte ID. Schreibzugriffe verlangen CSRF-Schutz, vollständige Vorlagendaten beim Anlegen oder Bearbeiten und die aktuelle Version bei Änderungen an einem bestehenden Eintrag. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-bibliothek)

**Akzeptanz für Angriffsdefinitionen in M2.** Eine Monstervorlage speichert einen Einzelangriff und eine geordnete Sequenz aus mehreren Angriffen. Ihre Angriffsboni, Ziel-RK, Kritwerte und separat multiplizierbaren Schadensanteile bleiben beim Lesen erhalten. Eine Änderung der Grundwerte ohne Sequenzfeld erhält die Angriffe. Ein leeres Array entfernt die Angriffe ausdrücklich. Eine ungültige Sequenz wird abgelehnt, und bestehende Vorlagen erhalten bei der Migration eine leere Sequenzliste. [HTTP-Vertrag der Angriffssequenzen](../backend/README.md#angriffssequenzen)

**Akzeptanz für den JSON-Import in M2.** Ein gültiges Dokument der Version 1 legt PC- und Monstervorlagen samt Kampfwerten und Angriffssequenzen für den angemeldeten Besitzer an. Ein ungültiger Eintrag oder eine unbekannte Version ergibt eine Fehlermeldung und lässt den Datenbestand bestehen. Identische Dokumente ergeben bei Wiederholung oder paralleler Einreichung insgesamt einen Import pro Konto. Ein anderes Konto kann dieselben Daten für sich importieren. Gleichnamige Vorlagen bleiben separate Einträge. [Importvertrag und Fehlercodes](../backend/README.md#versionierter-json-import)

**Akzeptanz für die Bibliotheksoberfläche in M2.** Nach Anmeldung sind PC- und Monsterlisten sowie das Formular mit Kampfwerten und geordneten Angriffssequenzen bei Smartphone-Breite bedienbar. Vorlagen lassen sich anlegen, erneut öffnen, ändern, archivieren, wiederherstellen und nach Bestätigung löschen. Ein Dateiimport meldet die importierten Mengen, ungültige Daten und Wiederholungen. Pflichtfelder und Würfelangaben werden vor dem Speichern geprüft. Sprachwechsel erhalten offene Eingaben, und ein Versionskonflikt lässt den Formularentwurf sichtbar. Nach Abmeldung verschwindet die private Liste.

## FR-02: Encounter-Vorbereitung und Wiederverwendung

- **FR-02.1 MUSS:** Neuen Encounter anlegen, benennen, bearbeiten, speichern und später starten.
- **FR-02.2 MUSS:** PCs und Monster aus Bibliotheken auswählen. Anzahl je ausgewählter Monster-Vorlage einstellbar, **Standard 1**.
- **FR-02.3 MUSS:** Jede Kopie hat eine eindeutige Encounter-Teilnehmer-ID und individuelle spätere Kampfwerte.
- **FR-02.4 MUSS:** Vorbereitete Encounter separat von laufenden Kämpfen speichern; abgeschlossene Encounter als Vorlage kopieren/wiederverwenden.
- **FR-02.5 MUSS:** Beim Kampfstart Start-HP je Teilnehmer unabhängig setzen können, **Default = maximale HP**. Temp-HP separat erfassen.
- **FR-02.6 MUSS:** Verschiedene Instanzen gleicher Monster mit individuellen, konfigurierbaren Farben markieren können. Farben müssen im Kampf sichtbar sein; ausreichend unterscheidbare Zusatzkennzeichnung vorsehen (nicht ausschließlich Farbe).
- **FR-02.7 OFFEN:** Die endgültige Spezifikation für Positionen/Locations (Freitext/Zonen) ist noch nicht entschieden; Platz in Domäne und UI nicht verbauen.

**Akzeptanztests:** Vier Kopien eines Goblins und ein Ork erzeugen fünf unabhängig identifizierbare Instanzen; eine HP-Änderung an Goblin 2 betrifft nicht Goblin 1. Vorlage lässt sich ohne alte Kampf-HP neu starten.

**Akzeptanz für die Zusammenstellung in M3.** Ein angemeldeter GM kann einen Encounter benennen, umbenennen, mit drei PCs, vier Goblins und einem Ork zusammenstellen und später wieder öffnen. Je Auswahl wird ein PC hinzugefügt. Bei Monstern steht die Menge beim Auswählen auf 1 und lässt sich auf eine ganze Zahl von 1 bis 100 ändern. Jede Kopie hat eine eigene ID und lässt sich einzeln entfernen. Änderungen an Namen und Maximal-TP in der Bibliothek erscheinen beim erneuten Öffnen. Archivierte Vorlagen bleiben in vorhandenen Encountern sichtbar und fehlen in der Neuauswahl. Endgültiges Löschen ist erst nach Entfernen aller Referenzen möglich. Fremde Konten haben keinen Zugriff. Zwei Änderungen mit derselben Encounter-Version ergeben höchstens eine erfolgreiche Änderung. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

**Akzeptanz für die Kennzeichnung in M3.** Die ersten acht hinzugefügten Teilnehmer erhalten die Nummern 1 bis 8 und acht verschiedene Standardfarben. Nummer und Farbe erscheinen zusammen in der Liste. Der GM kann die Farbe eines Goblins ändern und beim erneuten Öffnen desselben Encounters wiedersehen. Entfernt er einen anderen Goblin, behalten die übrigen Teilnehmer ihre Nummern und Farben. Der nächste Teilnehmer erhält Nummer 9 und die erste Farbe der Palette. Bestehende Encounters erhalten beim Upgrade automatisch Nummern und Farben. [D-031](DECISIONS.md#d-031--nummern-und-farben-für-encounter-teilnehmer--25112026--f)

**Akzeptanz für lokale Werte in M3.** Zwei Teilnehmer referenzieren denselben Goblin. Einer hat lokal 12 maximale TP. Ändert sich die Vorlage auf 8 TP und einen neuen Namen, übernehmen beide den Namen, während der Teilnehmer mit Override bei 12 TP bleibt und den Hinweis auf 8 TP zeigt. Ein lokal gesetzter Name funktioniert nach derselben Feldregel. Leeren eines Felds stellt die Vererbung für dieses Feld wieder her. Maximal-TP unter 1 werden abgewiesen. Teilnehmer aus Bestandsdaten erben beim Upgrade weiterhin ihre Vorlagenwerte. [D-032](DECISIONS.md#d-032--lokale-teilnehmerwerte-in-vorbereiteten-encountern--02122026--f)

**Akzeptanz für Kopien in M3.** Ein angemeldeter GM kopiert einen vorbereiteten Encounter unter einem eingegebenen Namen und öffnet die Kopie sofort. Die Kopie hat neue Encounter- und Teilnehmer-IDs. Teilnehmernummern samt Lücken, Farben, lokale Werte und offene Hinweise werden übernommen. Bibliotheksverweise bleiben auch bei archivierten Vorlagen erhalten. Änderungen an der Kopie wirken sich nur auf diese aus. Fremde, ungültige oder veraltete Anfragen legen keine Kopie an. [HTTP-Vertrag](../backend/README.md#http-vertrag-der-encounter-vorbereitung)

**Akzeptanz für Kampfstart und erneutes Vorbereiten in M3.** Der GM startet einen Encounter mit drei SCs, vier Goblins und einem Ork. Ein Goblin startet bei −2 TP und 4 temporären TP, ein anderer bei 0 TP. Leere Felder verwenden die wirksamen Maximal-TP, einschließlich lokaler Werte, und 0 temporäre TP. Start-TP über dem Maximum und negative temporäre TP werden abgewiesen. Die Vorbereitung bleibt verfügbar. Ein Neuladen zeigt dieselben Teilnehmer und TP. Änderungen an Vorlagen und Vorbereitung wirken erst auf neue Kämpfe. Solange ein Kampf läuft, kann er geöffnet werden. Abschluss und Abbruch bleiben abrufbar, und der nächste Start verwendet frische Werte. Parallele Starts erzeugen höchstens einen laufenden Kampf. [D-033](DECISIONS.md#d-033--kampfstart-und-erneutes-vorbereiten--02122026--f)

## FR-03: Initiative, Runden und Zugfolge

- **FR-03.1 MUSS:** Beim Start NPC-Initiative automatisiert aus d20 + jeweiligem Gesamt-Initiativemodifikator würfeln; PC-Initiativergebnisse manuell erfassen.
- **FR-03.2 MUSS:** Bei gleichen Initiativergebnissen entscheidet zunächst der **gesamte Initiative-Modifikator**. Bei erneutem Gleichstand ein entsprechender Entscheidungswurf. Der GM kann im Ausnahmefall die Reihenfolge manuell ändern.
- **FR-03.3 MUSS:** Einen aktiven Teilnehmer hervorheben; Rundenzähler führen; Nächster/Vorheriger, gezielt Teilnehmer anwählen.
- **FR-03.4 MUSS:** `Delay`/Abwarten und `Ready`/Bereithalten nach PF1E unterstützen. Diese Aktionen verändern die langfristige Reihenfolge; Auslösen bereiter Aktionen unterbricht ggf. andere Züge.
- **FR-03.5 MUSS:** Überraschungsrunde mit teilnahmeberechtigten Figuren und anschließendem Übergang in normale Runde 1 unterstützen.
- **FR-03.6 MUSS:** Reihenfolge nicht bloß als `activeIndex` in einer jederzeit neu sortierten Liste abbilden. Stabile Teilnehmer-IDs und explizites Modell der aktuellen Zugfolge sind erforderlich.
- **FR-03.7 MUSS:** Kampfunfähige Teilnehmer bleiben sichtbar und markiert; Option zum Ausblenden, ohne sie aus dem Kampf zu löschen.
- **FR-03.8 MUSS:** Manuelle Overrides werden protokolliert; normale Züge funktionieren ohne manuelle Reihenfolgenpflege.

**Akzeptanztests:** Gleiche Würfe mit unterschiedlichen Initiative-Modifikatoren sortieren korrekt. Bei gleich hohen Modifikatoren gibt es einen eindeutigen Tiebreak. Ready/Delay führen nicht zu doppelten regulären Zügen. Runde steigt beim Wechsel gemäß tatsächlicher Sequenz korrekt. Überraschungsrunde erlaubt nur berechtigte Teilnehmer.

**Akzeptanz für die Initiative in M4.** Der GM erfasst je SC das vom Spieler genannte Gesamtergebnis, einschließlich 0 oder negativer Werte. Die NSC-Initiative besteht aus einem individuellen W20 und dem Initiative-Modifikator aus dem Kampf-Snapshot. Die Startreihenfolge sortiert nach Gesamtergebnis und bei Gleichstand nach höherem Gesamtmodifikator. Bei weiterem Gleichstand würfeln die betroffenen Teilnehmer jeweils einen W20. Erneut Gleichstehende würfeln weiter. Diese Würfe bestimmen nur die Reihenfolge innerhalb der jeweiligen Gruppe. Die ursprünglichen Ergebnisse bleiben sichtbar. Wiederöffnen erhält Würfe und Reihenfolge. Eine wiederholte oder konkurrierende Bestätigung kann die gespeicherte Initiative nicht ersetzen. [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#initiative)

**Akzeptanz für die Zugsteuerung in M4.** Nach der Bestätigung sind Runde und aktive Figur sichtbar. Der nächste Zug nach dem letzten Teilnehmer startet die nächste Runde. Zurück wählt die vorherige Figur und überschreitet eine Rundengrenze bis zum Kampfbeginn. Anspringen wechselt zur gewählten Figur in derselben Runde. Für eine Überraschungsrunde wählt der GM die Figuren, die vor Runde 1 handeln dürfen. Wählt er alle oder keine aus, startet der Kampf in Runde 1. In der Überraschungsrunde können nur die ausgewählten Figuren aktiv werden. Nach der letzten folgt Runde 1 mit allen Teilnehmern. Eine manuelle Reihenfolge ist gekennzeichnet und lässt Runde, aktive Figur und Würfe stehen. Zugwechsel und Umordnen sind nach dem Neuladen sichtbar. Ein identischer Request hat höchstens einmal eine Wirkung. [D-035](DECISIONS.md#d-035--manuelle-zugfolge--02122026--f) · [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#surprise)

**Regelreferenz:** https://pathfinder.d20srd.org/coreRulebook/combat.html (Abschnitte Initiative, Surprise, Special Initiative Actions).

**Akzeptanz für Abwarten und Bereithalten in M4.** Die aktive Figur kann abwarten oder eine Aktion samt Auslöser bereithalten. Abwarten endet auf Bestätigung nach dem aktuellen Zug. Bereithalten wird auf Bestätigung vor dem aktuellen Zug ausgeführt. Danach folgt der unterbrochene Zug. Der alte Platz der handelnden Figur entfällt beim Auslösen. Dies gilt auch in der Folgerunde vor ihrem regulären Zug. Eine ausstehende Aktion verfällt, wenn der nächste reguläre Zug der Figur beginnt. Ausstehende Aktionen, Unterbrechungen und die geänderte Zugfolge bleiben beim Neuladen erhalten. [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#special-initiative-actions)

## FR-04: HP, Heilung und Kampfunfähigkeit

- **FR-04.1 MUSS:** Aktuelle und maximale HP, temporäre HP und negative HP von PCs und NPCs führen.
- **FR-04.2 MUSS:** Per Klick auf HP Schaden, Heilung und temporäre HP manuell hinzufügen/abziehen können.
- **FR-04.3 MUSS:** Schadensanwendung berücksichtigt vorhandene temporäre HP nach PF1E-Regeln. HP-Berechnung ist deterministisch testbar.
- **FR-04.4 MUSS:** Bei kritischen HP-Schwellen relevante Zustände/Hinweise anzeigen (Disabled/Dying/Dead, soweit die notwendigen Daten vorhanden sind).
- **FR-04.5 MUSS:** Keine eigenmächtige Entscheidung über Stabilisierung, sterbende Figuren oder endgültigen Tod; GM bestimmt und kann Werte korrigieren.
- **FR-04.6 MUSS:** HP bei Kampfstart unabhängig von früheren Encountern konfigurieren, Standard Max-HP.

**Akzeptanztests:** Temp-HP werden bei Schaden zuerst verbraucht; Heilung verändert aktuelle HP nach festgelegtem Regelsatz; HP dürfen negativ werden; die UI zeigt problematische Schwellen, ohne automatisch einen PC zu löschen.

**Akzeptanz für den manuellen TP-Editor.** Bei 2 aktuellen und 3 temporären TP führen 8 Schaden auf −3 aktuelle und 0 temporäre TP. Heilung endet bei den maximalen TP. Manuelles Abziehen temporärer TP endet bei 0. Direkte Korrekturen dürfen negative aktuelle TP setzen. Abbrechen verwirft die Eingabe. Zwei zeitgleiche Bestätigungen mit derselben Request-ID ergeben einen Protokolleintrag. Nach dem Wiederöffnen sind Ziel und beide TP-Stände nachvollziehbar. Bei 0 oder weniger aktuellen TP fordert die Anzeige den GM zur Zustandsprüfung auf. [PF1E-Regeln zu Verletzung und Heilung](https://legacy.aonprd.com/coreRulebook/combat.html#injury-and-death)

## FR-05: Angriff / Schaden / Würfelengine

- **FR-05.1 MUSS (PC):** PC-Angriffsaktion starten (Icon), Ziel auswählen, Schaden und/oder Zustand über Dialog erfassen. Der Spieler würfelt selbst; GM erfasst das mitgeteilte Ergebnis.
- **FR-05.2 MUSS (NPC):** Angriff oder Angriffssequenz auswählen, je Schritt ein Ziel bestimmen und den Angriffswurf anhand gespeicherter Werte und der relevanten RK des jeweiligen Ziels automatisch berechnen.
- **FR-05.3 MUSS:** Natürliche 1/20, kritische Bedrohung/Bestätigung, kritischer Multiplikator und mehrere Angriffe/volle Angriffssequenzen für modellierte Angriffe nach PF1E korrekt behandeln.
- **FR-05.4 MUSS:** Bei Treffer Schaden entsprechend dem Angriff automatisch würfeln. Vor **jeder** endgültigen Anwendung Ergebnisse und Auswirkungen im **GM-Bestätigungsdialog** anzeigen. GM kann Würfe/Schaden/Modifier überschreiben oder abbrechen.
- **FR-05.5 MUSS:** Eine bestätigte NPC-Angriffssequenz speichert die HP-Änderungen aller gewählten Ziele gemeinsam. Ein abgebrochener Angriff lässt den dauerhaften Kampfstand unverändert.
- **FR-05.6 MUSS:** Manuelle HP-Änderungen bleiben möglich, auch wenn der Effekt nicht durch einen modellierten Angriff abbildbar ist (Zauber, Sonderfälle etc.).
- **FR-05.7 MUSS:** Alle automatischen Ergebnisse müssen im GM-Interface sichtbar sein, bevor sie bestätigt werden. Vertrauliche GM-Overrides dürfen nicht in einen ungeschützten Spieler-Ausgabekanal gelangen.
- **FR-05.8 OFFEN:** Vollständiger Funktionskatalog für Sonderangriffe, Zauber, Flächeneffekte, RK-Bonusarten, Schadensreduktion und Resistenz ist noch abzugrenzen. Bis dahin manuell übersteuerbare Fallbacks statt falscher Automatik.

**Akzeptanztests:** Verfehlt gegen RK -> kein Schaden. Natürliche 1 trifft nicht, natürliche 20 trifft; kritischer Treffer benötigt passende Bestätigung. Ein abgebrochener Angriff verändert HP nicht. Bei mehreren identischen NPCs wird der richtige Angreifer und das richtige Ziel verbucht.

**Akzeptanz für bestätigten SC-Schaden in M5.** Im Zug eines SC öffnet der GM den Dialog über das Angriffssymbol, wählt eine andere Figur anhand von Name und Teilnehmernummer und trägt den vom Spieler gemeldeten Schaden als positive ganze Zahl ein. Schließen oder Abbrechen verwirft den Entwurf. Nach Bestätigung verbrauchen 8 Schaden bei 2 aktuellen und 3 temporären TP den temporären Vorrat und senken die aktuellen TP des Ziels auf −3. Eine gleichnamige Figur behält ihre TP. Runde und aktive Figur bleiben erhalten. Protokoll und TP überstehen ein erneutes Öffnen. Parallele Aufrufe mit derselben Request-ID erzeugen einen Protokolleintrag. Ein veralteter Befehl wird abgelehnt. Zielwahl, Eingabe, Bestätigung und Protokoll sind auf Deutsch und Englisch bedienbar. [HTTP-Vertrag](../backend/README.md#sc-schaden)

**Akzeptanz für den SC-Dialog mit Zuständen.** Der GM wählt Erschüttert oder Kränkelnd für dasselbe Ziel. Das Schadensfeld darf bei einer reinen Zustandsaktion leer bleiben. Bei einer Bestätigung mit Schaden und Zustand speichert der Server einen Befehl mit beiden Änderungen. Ein ungültiger oder bereits vermerkter Zustand führt zur Ablehnung des Befehls. Eine wiederholte Request-ID wendet beide Änderungen einmal an. Nach Wiederöffnen erscheint der Zustand an der Figur mit dem Namen der gewählten UI-Sprache. Ein Undo der kombinierten Aktion stellt den vorherigen Zustandssatz und beide TP-Vorräte wieder her. Der GM kann den Zustand auch separat entfernen. [HTTP-Vertrag](../backend/README.md#sc-aktion-mit-zustand) · [D-040](DECISIONS.md#d-040--sc-aktion-mit-manuell-verwalteten-zuständen--08122026--f)

**Akzeptanz für die NSC-Angriffsvorschau in M5.** Im Zug eines NSC wählt der GM eine gespeicherte Sequenz und eine andere Figur als Ziel. Die Vorschau zeigt je Schritt Würfelwurf, verwendete RK und Ergebnis in der gespeicherten Reihenfolge, auf Deutsch und Englisch. Eine natürliche 1 verfehlt auch bei hohem Bonus. Eine natürliche 20 trifft auch unter der Ziel-RK. Eine gewürfelte 19 im Kritbereich löst nur bei einem Treffer einen Bestätigungswurf aus. Eine gescheiterte Bestätigung lässt den normalen Treffer stehen. Ein bestätigter Krit würfelt die dafür markierten Anteile mehrfach und übrige Anteile einmal. Bei einer Vorschau oder ihrem Abbruch bleiben Trefferpunkte, aktiver Zug, ETag und Protokoll auf dem gespeicherten Stand. [HTTP-Vertrag](../backend/README.md#nsc-angriffsvorschau) · [PF1E-Regelreferenz](https://legacy.aonprd.com/coreRulebook/combat.html#attack)

**Akzeptanz für die NSC-Bestätigung in M5.** Der GM kann den TP-Schaden der gewürfelten Sequenz für das ausgewählte Ziel ändern und die voraussichtlichen aktuellen und temporären TP prüfen. Eine Änderung nach der Prüfung erfordert eine neue Prüfung. Abbrechen nach beiden Schritten lässt Kampf und Protokoll unverändert. Ein bestätigter Betrag von 8 ändert 2 aktuelle und 3 temporäre TP auf −3 aktuelle und 0 temporäre TP. Die parallele Wiederholung mit derselben Request-ID erzeugt einen Eintrag. Ein Prüfbeleg aus einer früheren Kampfversion wird abgelehnt. Das private Protokoll zeigt Angreifer, Ziel, Sequenz und die endgültige TP-Änderung. [HTTP-Vertrag](../backend/README.md#nsc-angriff-bestätigen)

**Akzeptanz für NSC-Wurfkorrekturen in M5.** Der GM kann je Angriff den Angriffs-W20, den Bestätigungs-W20 und den Gesamt-Angriffsbonus vor der TP-Prüfung korrigieren. Eine manuelle natürliche 1 verfehlt auch bei hohem Bonus. Wird ein normaler Treffer zum bestätigten Krit, behält die Vorschau den Grundwurf und die nicht multiplizierten Anteile bei und ergänzt die zusätzlichen Schadenswürfe. Andere Schritte derselben Sequenz behalten ihre Würfe. Leere Korrekturfelder verwenden die ursprünglichen Werte. Der Dialog übernimmt bei der Neuberechnung den neuen Gesamtschaden. Danach kann der GM ihn prüfen oder manuell korrigieren. [HTTP-Vertrag](../backend/README.md#nsc-angriffsvorschau)

**Akzeptanz für ein Ziel je Angriffsschritt.** Der GM kann zunächst dasselbe Ziel für alle Schritte setzen und einzelne Zuweisungen ändern. Bei der Verteilung A, B, A verwendet jeder Schritt seine Ziel-RK. Der Dialog addiert die Vorschau für A und bietet getrennte Korrekturen und TP-Vorschauen für A und B an. Beim Wechsel eines Ziels muss der GM erneut würfeln und die neuen Ergebnisse prüfen. Jede Prüfung zeigt aktuelle und temporäre TP vor und nach dem Schaden. Abbrechen lässt den Kampfstand und das Protokoll unverändert. Bestätigung speichert die überprüften Änderungen gemeinsam, eine wiederholte Request-ID erzeugt einen Eintrag, und Undo stellt beide TP-Vorräte für alle Ziele wieder her. Gleichnamige Figuren bleiben über ihre Teilnehmernummern unterscheidbar. [D-042](DECISIONS.md#d-042--ein-ziel-je-nsc-angriffsschritt--09122026--f)

## FR-06: Zustände und zeitliche Effekte

- **FR-06.1 MUSS:** Gängige PF1E-Zustände anwenden, entfernen und anzeigen. Startkatalog muss vor Implementierung konkret festgelegt werden.
- **FR-06.2 MUSS:** Für modellierte Zustände korrekte, automatische Auswirkungen auf relevante Werte (z. B. RK, Angriffe, Rettungswürfe) berechnen, **sofern dafür die notwendigen Basiswerte/Bonusarten verfügbar sind**.
- **FR-06.3 MUSS:** Effektdauer als Runden/Zugbezug verwalten und bei richtigem Zeitpunkt automatisch auslaufen lassen.
- **FR-06.4 MUSS:** GM kann Zustände und relevante Einzelwerte manuell übersteuern. Manuelle Abweichungen werden sichtbar dokumentiert.
- **FR-06.5 MUSS:** Nicht jede denkbare PF1E-Fähigkeit vollständig automatisieren; nicht unterstützte Effekte über explizite manuelle Modifikatoren behandeln.

**Akzeptanztests:** Zustand mit Dauer 2 Runden läuft zum definierten Zeitpunkt aus; daraus abgeleitete Werte aktualisieren sich. Überschneidende Boni werden nicht blind addiert; unzureichende Daten führen zu sichtbarem manuellem Modus.

**Akzeptanz für vorhandene Kampfzustände.** Die Kampfansicht zeigt gespeicherte Zustände an der jeweiligen Figur. Der GM kann im laufenden Kampf einen vorhandenen Zustand entfernen. Der Protokolleintrag nennt Ziel und Zustand. Eine unmittelbare Rücknahme stellt den Zustand wieder her und erhält beide TP-Vorräte. Alte Snapshots ohne Zustandsfeld bleiben lesbar. [HTTP-Vertrag](../backend/README.md#gespeicherten-kampfzustand-entfernen)

**Akzeptanz für Zustandsdauer mit Zugbezug.** Der GM erfasst einen Zustand mit Rundenzahl, Bezugsfigur und Zugbeginn oder Zugende. Der Zustand wirkt nach Bestätigung sofort. Zwei Runden ab Runde 3 enden ab Runde 5 an der gewählten, tatsächlich erreichten Grenze. Die Anzeige nennt die früheste Runde und die Bezugsfigur. Anspringen prüft die Grenzen der verlassenen und der gewählten Figur. Abwarten und Bereithalten berücksichtigen die neue Initiativeposition. Beim Fortsetzen eines unterbrochenen Zugs wird dessen Beginn nicht erneut geprüft. Bei Ablauf aktualisiert die Antwort die abgeleiteten Werte. Der auslösende Zugbefehl und die entfernten Zustände werden gemeinsam gespeichert und einmalig protokolliert. Undo stellt den vorherigen Zug und die entfernten Zustände samt Ablaufdaten wieder her. Eine leere Dauer erlaubt die bisherige manuelle Verwaltung. [D-043](DECISIONS.md#d-043--zustandsdauer-mit-zugbezug--09122026--f) · [D-046](DECISIONS.md#d-046--erreichte-zuggrenzen-für-den-zustandsablauf--09122026--f)

**Akzeptanz für die ersten Zustandsmali in M6.** Erschüttert oder Kränkelnd senkt Angriffs- und Rettungswurfwerte um 2. Beide aktiven Zustände zusammen ergeben −4. Der Malus wirkt auch auf die Kritbestätigung. Ein manuell eingegebener Gesamt-Angriffsbonus ersetzt den berechneten Wert. Das Entfernen oder Rückgängigmachen eines Zustands aktualisiert die abgeleiteten Werte aus dem Snapshot. Im aufgeklappten Verteidigungsbereich sind RK-Varianten und wirksame Rettungswurf-Modifikatoren auf Deutsch und Englisch ablesbar. Bei Kränkelnd weist die Vorschau auf den manuell abzuwickelnden Waffenschaden hin. [D-041](DECISIONS.md#d-041--angriffs--und-rettungswurf-mali-aus-zuständen--08122026--f)

**Akzeptanz für den Waffenschadensmalus.** Der GM kennzeichnet in der Monstervorlage einen Waffenschadensanteil pro Angriff. Bei Kränkelnd reduziert die Vorschau dessen Schadenswurf um 2 und zeigt den eingerechneten Malus an. Bei einem Krit wird ein multiplizierter Waffenschadensanteil mit seinem wirksamen Modifikator wiederholt, während der Zusatzschaden seine gespeicherten Werte verwendet. Ist die Schadensquelle unbestimmt, bleibt der manuelle Hinweis verfügbar. Laufende Kämpfe verwenden die Kennzeichnung aus ihrem Snapshot. Die gemeinsame TP-Prüfung und GM-Bestätigung gelten weiterhin für alle Ziele. [D-044](DECISIONS.md#d-044--waffenschaden-bei-kränkelnd--09122026--f) · [PF1E-Kritregeln](https://legacy.aonprd.com/coreRulebook/combat.html#damage)

**Akzeptanz für den vollständigen Zustandskatalog.** Der GM erreicht alle 34 Grundregelwerkseinträge über die Figurenansicht, einschließlich Ausrüstungsmarker und Verletzungsstatus. Er kann einen NSC auch im eigenen Zug als Ziel markieren. Bei Erschüttert und Verängstigt zählt der Furchtmalus einmal. Ein liegendes Ziel hat gegen Nah- und Fernkampfschritte unterschiedliche RK. Ein Ausrüstungsmarker allein verändert keine Würfe. Nach Entfernen, Ablauf und Undo werden wirksame Werte aus dem aktuellen Zustandssatz abgeleitet. [Regeln und manuelle Sonderfälle](DOMAIN_MODEL.md#zustandskatalog-des-grundregelwerks)

**Akzeptanz für den Verletzungsstatus (D-045).** Bei KO 10 erscheint für 0 aktuelle TP „Kampfunfähig“, für −1 bis −9 „Sterbend“ und ab −10 abwärts „Tot“. Temporäre TP bleiben separat. Bei positiven TP lautet der Vorschlag „Kein Verletzungsstatus“. Eine ausdrücklich erfasste KO von 0 schlägt unabhängig von den TP „Tot“ vor. Bei negativen TP und unbekannter KO bleibt die Wahl beim GM. Der GM kann jeden Vorschlag korrigieren, einschließlich „Stabil“. Erst Bestätigen speichert Konstitution und Entscheidung. Ein späterer TP-Wechsel aktualisiert den Vorschlag. Die gespeicherte Entscheidung bleibt bis zur Korrektur oder Rücknahme erhalten. Wiederholen desselben Befehls erzeugt einen Eintrag. Undo stellt beide vorherigen Werte der gewählten Figur wieder her. [PF1E-Regeln zu Verletzung und Tod](https://legacy.aonprd.com/coreRulebook/combat.html#injury-and-death)

## FR-07: Kampf speichern, Protokoll, Undo

- **FR-07.1 MUSS:** Kampf vor dem Start speichern, pausieren, fortsetzen und abschließen; abgeschlossene Kämpfe historisch anzeigen und als neue Vorlage kopieren.
- **FR-07.2 MUSS:** Jede bestätigte Kampfaktion unmittelbar und **atomar** im Backend speichern: HP, Initiative, Zustände, Runde, Sequenz, bestätigte Angriffe.
- **FR-07.3 MUSS:** Nach Refresh, versehentlichem Wegnavigieren oder mobilem Tab-Neustart letzten bestätigten Zustand zuverlässig wieder laden.
- **FR-07.4 MUSS:** Chronologisches Kampfprotokoll mit Runde, handelnder Figur, Aktion und relevanten Ergebnissen.
- **FR-07.5 MUSS:** Undo für bestätigte, zustandsändernde Aktionen; Folgewirkungen (HP, Zustände, Initiative) konsistent zurückrollen. Umfang/Grenzen von Undo sind in `OPEN_QUESTIONS.md` zu klären.
- **FR-07.6 MUSS:** Duplizierte Netzwerk-Requests dürfen nicht doppelt Schaden oder andere Aktionen ausführen; Mehrfachklicks und konkurrierende Tabs müssen sicher behandelt werden.

**Akzeptanztests:** Schaden bestätigen -> Backend schreibt Aktion/HP/Protokoll zusammen; Browser neu laden -> gleicher Stand; denselben Request wiederholen -> Schaden nur einmal; Undo -> exakt wiederhergestellter Zustand samt nachvollziehbarem Log-Eintrag.

**Akzeptanz für Undo in M5.** Im Protokoll des laufenden Kampfs bietet der jüngste rücknehmbare Eintrag eine Bestätigung auf Deutsch und Englisch an. Die Rücknahme von 8 Schaden stellt die vorherigen 2 aktuellen und 3 temporären TP wieder her. Die Rücknahme eines ausgelösten Bereithaltens stellt die vorherige Zugfolge, aktive Figur, Initiative, ausstehende Aktion und Unterbrechungen wieder her. Ein Abbruch der Bestätigung verwirft die Auswahl. Eine ältere oder veraltete Auswahl wird abgelehnt. Zwei zeitgleiche Requests mit derselben ID erzeugen eine Rücknahme. Nach dem Wiederöffnen sind der wiederhergestellte Stand und die Referenz auf den ursprünglichen Befehl sichtbar. Erst ein neuer Befehl ermöglicht eine weitere Rücknahme. [D-039](DECISIONS.md#d-039--jüngsten-kampfbefehl-rückgängig-machen--08122026--f)

**Akzeptanz für Wiederaufnahme und Protokoll in M4.** Nach dem Schließen des Kampf-Tabs kann der GM einen laufenden Kampf direkt aus der Encounter-Übersicht öffnen und sieht die letzte bestätigte Runde, aktive Figur und ausstehende Aktionen. Das Kampfprotokoll zeigt bestätigte Zugbefehle mit Zeit, Runde und Figur sowie die gespeicherten Zeitpunkte für Kampfstart, Initiativebestätigung und Kampfende. Ältere Befehle lassen sich nachladen. Eine Wiederholung derselben Request-ID erzeugt keinen weiteren Eintrag. Ein veralteter Befehl erzeugt einen Hinweis mit einem Knopf zum Laden des aktuellen Stands. [D-037](DECISIONS.md#d-037--versionskonflikte-im-kampf--02122026--f)

**Akzeptanz für Pausieren und Fortsetzen.** Der GM kann vor oder nach der Initiativebestätigung pausieren. Die Encounter-Übersicht verlinkt den pausierten Kampf und bietet für dieselbe Vorbereitung erst nach Abschluss oder Abbruch einen weiteren Start an. Der GM kann Figuren und Protokoll ansehen. Neue Initiativbestätigungen, Zugbefehle und Angriffsvorschauen sind während der Pause gesperrt. Fortsetzen lädt dieselbe Kampf-ID mit den gespeicherten Würfen, TP, Zuständen, der Runde, aktiven Figur und etwaigen Zugunterbrechungen. Der jüngste Kampfbefehl kann nach dem Fortsetzen weiterhin nach D-039 rückgängig gemacht werden. Pausieren und Fortsetzen erscheinen genau einmal je bestätigter Request-ID im Protokoll. Anfragen mit veralteter Version und neuer ID werden abgelehnt. Anzeige und Bedienung sind auf Deutsch und Englisch verfügbar. [HTTP-Vertrag](../backend/README.md#kampf-pausieren-und-fortsetzen)

## FR-08: UI / Bedienung / Mehrsprachigkeit

- **FR-08.1 MUSS:** Tablet als primäres Zielgerät; Smartphone voll bedienbar, kompaktes Listenlayout mit aufklappbaren Details; Laptop unterstützt.
- **FR-08.2 MUSS:** Initiative, aktive Figur, Identifikation gleicher Gegner, RK und relevante Defensivwerte schnell erkennbar. NPC-Angriffe im aktiven Kontext verfügbar.
- **FR-08.3 MUSS:** Zwei Sprachen **Deutsch und Englisch**. Sichtbare UI-Texte, Formularvalidierungen und Statusanzeigen müssen übersetzbar sein; Sprachwahl ohne Datenverlust.
- **FR-08.4 MUSS:** Farbe allein darf kein Identifizierungsmerkmal sein (Kurzlabel/Nummer ergänzen); Touch-Ziele ausreichend groß.
- **FR-08.5 MUSS:** Fehler beim Speichern/Laden deutlich anzeigen; bei nicht bestätigter Serverpersistenz keinen falschen Erfolg vorspiegeln.
- **FR-08.6 FESTGELEGT:** Keine garantierte Offline-Funktionalität für Release 1.

**Akzeptanztests:** Kernablauf auf einem Smartphone ohne horizontales Pflichtscrollen bedienbar. Der Benutzer kann UI-Texte in DE/EN sehen; Einträge behalten beim Sprachwechsel ihre Daten. Temporärer Serverfehler wird klar kommuniziert.

**Akzeptanz für die kompakte Figurenliste in M7.** Zwei gleichnamige Gegner mit identischer Farbe haben in Vorbereitung, Startformular und Kampf gut lesbare eigene Teilnehmernummern. Auch weiße und schwarze Marker bleiben erkennbar. Die geschlossene Kampfzeile zeigt die wirksame Initiative, aktuelle und maximale TP, vorhandene temporäre TP, normale RK sowie Zustände und die Markierung der aktiven Figur. Nach dem Aufklappen erscheinen Berührungs-RK, RK auf dem falschen Fuß, wirksame Rettungswürfe und die gespeicherten Initiativwürfe. Der TP-Editor und die Zugaktionen sind direkt erreichbar. Die Bedienelemente für Details, TP und Zugaktionen haben mindestens 44 CSS-Pixel Höhe. Aufklappen, Sprachwechsel und die Wahl einer Figur funktionieren bei 320, 768 und 1280 CSS-Pixeln ohne horizontales Pflichtscrollen. [D-031](DECISIONS.md#d-031--nummern-und-farben-für-encounter-teilnehmer--25112026--f)

**Akzeptanz für Sitzung und Fehlerfeedback in M7.** Beim erneuten Anzeigen eines Tabs prüft der Client die Sitzung. Eine abgewiesene Sitzung blendet die geladenen privaten Inhalte aus und zeigt auf Deutsch und Englisch den Link zur Anmeldung. Nach erfolgreicher Anmeldung wird ein zuvor geöffneter Kampf oder Encounter am bestätigten Stand wieder geöffnet. Dasselbe gilt, wenn die API den Abruf des Kampfprotokolls wegen fehlender Sitzung abweist. Bei einer unterbrochenen Speicherantwort zeigt der Kampf die fehlende Bestätigung an. Eine Wiederholung desselben Kampfbefehls verwendet dieselbe Request-ID. Bei einem Versionskonflikt lädt der GM den aktuellen Stand ausdrücklich. [D-026](DECISIONS.md#d-026--login-und-wiederherstellung-für-release-1--24112026--f) · [D-037](DECISIONS.md#d-037--versionskonflikte-im-kampf--02122026--f)

## FR-09: Login und spätere Mandantenfähigkeit

- **FR-09.1 MUSS:** Das System ist öffentlich über HTTPS erreichbar, private Inhalte ausschließlich nach erfolgreicher Anmeldung.
- **FR-09.2 MUSS:** Release 1 enthält genau ein administrativ eingerichtetes Konto; keine offene Selbstregistrierung.
- **FR-09.3 MUSS:** Daten von PCs, Monstern, Encountern und Kämpfen sind einem Besitzer/Konto zugeordnet; API setzt Autorisierung serverseitig durch.
- **FR-09.4 MUSS:** Struktur darf spätere Mehrbenutzerfähigkeit/SaaS nicht durch globale ungeschützte Datensätze verhindern.
- **FR-09.5 MUSS:** Standard-Schutzmaßnahmen: HTTPS, sichere Cookie-/Session-Einstellungen, CSRF-Schutz für zustandsändernde Anfragen, sichere Passworthashes, Eingabevalidierung, Rate-Limiting/Login-Schutz und keine Secrets im Repo.

**Akzeptanztests:** Nicht angemeldete Anfrage erhält keine privaten Daten. Benutzer kann fremde Ressourcen selbst mit erratener ID nicht lesen/bearbeiten (für späteren Mehrbenutzertest). Deployment veröffentlicht keinen Datenbankport.

## NFR: Nichtfunktionale Anforderungen

- **NFR-01 Datenintegrität:** Aktionen werden transaktional, idempotent/duplikatsicher und nachvollziehbar persistiert.
- **NFR-02 Testbarkeit:** Die regeltragende Kampf-Domäne ist unabhängig von Angular/HTTP testbar; Unit-/Integrationstests für Turn Order, PF1E-Angriff, HP, Zustände, Undo.
- **NFR-03 Sicherheit:** OWASP-nahe Web-Basics, regelmäßige Updates, Backup/Wiederherstellungstest; sensible GM-Daten nicht öffentlich.
- **NFR-04 Deployment:** Docker Compose auf Linux, persistente Datenbank-Volumes, dokumentierte Migrationen, Healthchecks und verständlicher Start-/Backup-Prozess.
- **NFR-05 Bedienbarkeit:** Wenige Klicks während des Spiels, guter Kontrast, Tastatur-/Touchbedienung; keine unbeabsichtigten Doppelaktionen.
- **NFR-06 Sprache:** DE/EN von Beginn an, keine Übersetzung von regelrelevanten stabilen IDs; UI-Lokalisierung lösungsneutral vor Implementierung konkretisieren.
- **NFR-07 Erweiterbarkeit:** Weitere GM-Tools und SaaS später möglich, aber **keine Microservice-Architektur** und keine spekulativen Module in Release 1.

## Nicht Teil von Release 1

Automatische Encounter-Generierung, digitale Battlemaps und Markertracking auf Maps, allgemeiner Pathfinder-Regelinterpreter, öffentliche Registrierung, Zahlungsabwicklung, garantierte Offline-Nutzung. Einfache Positionsnotizen bleiben als mögliche Erweiterung offen.
