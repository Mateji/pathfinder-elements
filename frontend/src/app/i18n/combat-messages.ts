const englishConditionNames: Readonly<Partial<Record<string, string>>> = { shaken: 'Shaken', sickened: 'Sickened' };

const english = {
    startTitle: 'Prepare combat start',
    start: 'Start combat',
    confirmStart: 'Confirm start',
    startHelp: 'Leave the fields empty to start at full HP and 0 temporary HP.',
    startUnavailable: 'Add a participant to start a combat.',
    currentHitPoints: 'Starting HP',
    temporaryHitPoints: 'Temporary HP',
    invalidCurrent: (maximum: number) => `Enter a whole number up to ${maximum}.`,
    invalidTemporary: 'Enter a whole number between 0 and 2,147,483,647.',
    openActive: 'Open active combat',
    openPaused: 'Open paused combat',
    history: 'Combat history',
    status: { active: 'Active', paused: 'Paused', completed: 'Completed', aborted: 'Aborted' },
    started: 'Started',
    closed: 'Ended',
    hitPoints: (current: number, maximum: number) => `${current} / ${maximum} HP`,
    temporaryHitPointsValue: (value: number) => `${value} temporary HP`,
    details: 'Details',
    detailsFor: (name: string, number: number) => `Details for #${number} ${name}`,
    defense: {
        modifier: (value: number) => `${value >= 0 ? '+' : ''}${value}`,
        conditionPenalty: (value: number) => `Condition penalty on saving throws ${value}`
    },
    hp: {
        checkStatus: 'HP at or below zero · check condition', edit: 'Edit HP', operation: 'Operation', amount: 'Amount / value', apply: 'Apply', current: 'Current HP',
        operations: { damage: 'Damage', heal: 'Healing', addTemporary: 'Add temporary HP',
            removeTemporary: 'Remove temporary HP', setCurrent: 'Set current HP' }
    },
    playerDamage: {
        title: 'Record PC action', target: 'Target', chooseTarget: 'Choose a target',
        amount: 'Damage reported by the player', confirm: 'Confirm action'
    },
    conditions: {
        title: 'Conditions', select: 'Condition', none: 'No condition', names: englishConditionNames,
        manualHelp: 'Leave damage blank for a condition-only action. The GM handles duration and any additional effects.',
        remove: (condition: string, number: number, name: string) => `Remove ${condition} from #${number} ${name}`,
        applied: (condition: string) => `${condition} applied`, removed: (condition: string) => `${condition} removed`
    },
    npcAttack: {
        title: 'NPC attack', sequence: 'Attack sequence', chooseSequence: 'Choose an attack sequence',
        roll: 'Roll attack', close: 'Cancel attack', result: 'Attack results',
        finalDamage: 'Final HP damage', review: 'Review HP change', confirm: 'Confirm attack',
        adjustStep: 'Adjust attack rolls', attackDie: 'Attack d20', confirmationDie: 'Confirmation d20', attackBonus: 'Total attack bonus',
        adjustHelp: 'Leave a field empty to use its original value.',
        recalculate: 'Recalculate attack', recalculateHelp: 'Recalculating also updates the total damage from the rolls.',
        invalidAdjustments: 'Enter whole d20 values from 1 to 20 and a whole attack bonus within the allowed range.',
        armorClass: 'AC', touchArmorClass: 'Touch AC', confirmation: 'Critical confirmation',
        attackRoll: (die: number, bonus: number, total: number) => `d20 ${die} ${bonus < 0 ? '−' : '+'} ${Math.abs(bonus)} = ${total}`,
        outcome: { miss: 'Miss', hit: 'Hit', critical: 'Critical hit' },
        damageTotal: (value: number) => `${value} damage`, nonlethalMinimum: '1 nonlethal damage (minimum)',
        conditionAttackPenalty: (value: number) => `Condition penalty on attack rolls ${value}`,
        manualWeaponDamagePenalty: (value: number) => `Apply the ${value} weapon damage penalty from Sickened manually when relevant.`
    },
    back: 'Back to encounter preparation',
    finish: 'Complete combat',
    abort: 'Abort combat',
    confirmFinish: 'Complete this combat? It will stay in the combat history.',
    confirmAbort: 'Abort this combat? It will stay in the combat history.',
    loading: 'Loading combat…',
    missing: 'This combat is unavailable.',
    loadFailed: 'Could not load the combat. Try refreshing.',
    saveFailed: 'Could not update the combat.',
    saveUnconfirmed: 'The server did not confirm the change. Retry or load the current combat.',
    initiativeSaveFailed: 'Could not save initiative. Check the results and try again.',
    turnSaveFailed: 'Could not save the turn change. Try again.',
    attackPreviewFailed: 'Could not calculate the attack preview. Try again.',
    attackReviewFailed: 'Could not calculate the HP change. Check the damage or roll the attack again.',
    undoFailed: 'Could not undo the action. Try again.',
    openCombats: 'Open combats',
    pause: 'Pause combat',
    resume: 'Resume combat',
    loadCurrent: 'Load current combat',
    log: {
        title: 'Combat log', loading: 'Loading combat log…', failed: 'Could not load the combat log.',
        older: 'Load older entries', confirmed: 'Initiative confirmed',
        undo: 'Undo latest action', confirmUndo: 'Restore the state before this action?',
        undoneSequence: (sequence: string) => `Restored the state before action #${sequence}.`,
        actions: {
            hitPoints: 'HP changed', playerDamage: 'PC attack', playerAction: 'PC action', npcAttack: 'NPC attack confirmed', undo: 'Action undone',
            removeCondition: 'Condition removed',
            pause: 'Combat paused', resume: 'Combat resumed',
            next: 'Next turn', previous: 'Previous turn', jump: 'Jumped to turn', reorder: 'Turn order changed',
            delay: 'Delayed', ready: 'Action readied', resumeDelay: 'Delay ended', triggerReady: 'Readied action triggered'
        }
    },
    waiting: {
        delay: 'Delay', ready: 'Ready an action', delayed: 'Delaying', readied: 'Readied',
        action: 'Readied action', trigger: 'Trigger',
        resume: 'Act after this turn', activate: 'Execute before this turn',
        currentInitiative: (value: number) => `Current initiative ${value}`
    },
    turn: {
        round: (value: number) => `Round ${value}`,
        surprise: 'Surprise round',
        surpriseHelp: 'Select the combatants who can act before round 1. Selecting all or none starts in round 1.',
        surprised: 'Surprised',
        active: 'Active turn',
        lastActive: 'Last active turn',
        jump: 'Jump to turn',
        jumpTo: (name: string, number: number) => `Jump to ${name} #${number}`,
        edit: 'Edit turn order',
        save: 'Save turn order',
        manual: 'Manual turn order',
        order: 'Turn order',
        up: 'Up',
        down: 'Down',
        moveUp: (name: string, number: number) => `Move ${name} #${number} up`,
        moveDown: (name: string, number: number) => `Move ${name} #${number} down`
    },
    initiative: {
        order: 'Initiative order',
        playerHelp: 'Enter the total initiative result reported by each player.',
        legacyHelp: 'NPC initiative for this combat will be rolled when you confirm.',
        confirm: 'Confirm initiative',
        result: (value: number) => `Initiative ${value}`,
        input: 'Total initiative',
        inputName: (name: string, number: number) => `Total initiative for ${name} #${number}`,
        invalid: 'Enter a whole number.',
        modifier: (value: number) => `Modifier ${value >= 0 ? '+' : ''}${value}`,
        die: (value: number) => `d20 ${value}`,
        decidingRolls: (values: string) => `Tie-break rolls ${values}`
    },
    stale: 'The combat changed. Refresh to see the current status.'
};

export const combatMessages: { en: typeof english; de: typeof english } = {
    en: english,
    de: {
        startTitle: 'Kampfstart vorbereiten',
        start: 'Kampf starten',
        confirmStart: 'Start bestätigen',
        startHelp: 'Leere Felder verwenden die maximalen TP und 0 temporäre TP.',
        startUnavailable: 'Füge einen Teilnehmer hinzu, um einen Kampf zu starten.',
        currentHitPoints: 'Start-TP',
        temporaryHitPoints: 'Temporäre TP',
        invalidCurrent: (maximum) => `Gib eine ganze Zahl bis ${maximum} ein.`,
        invalidTemporary: 'Gib eine ganze Zahl zwischen 0 und 2.147.483.647 ein.',
        openActive: 'Laufenden Kampf öffnen',
        openPaused: 'Pausierten Kampf öffnen',
        history: 'Kampfhistorie',
        status: { active: 'Läuft', paused: 'Pausiert', completed: 'Abgeschlossen', aborted: 'Abgebrochen' },
        started: 'Begonnen',
        closed: 'Beendet',
        hitPoints: (current, maximum) => `${current} / ${maximum} TP`,
        temporaryHitPointsValue: (value) => `${value} temporäre TP`,
        details: 'Details',
        detailsFor: (name, number) => `Details für #${number} ${name}`,
        defense: {
            modifier: (value) => `${value >= 0 ? '+' : ''}${value}`,
            conditionPenalty: (value) => `Zustandsmalus auf Rettungswürfe ${value}`
        },
        hp: {
            checkStatus: 'TP bei null oder darunter · Zustand prüfen', edit: 'TP bearbeiten', operation: 'Änderung', amount: 'Betrag / Wert', apply: 'Anwenden', current: 'Aktuelle TP',
            operations: { damage: 'Schaden', heal: 'Heilung', addTemporary: 'Temporäre TP hinzufügen',
                removeTemporary: 'Temporäre TP abziehen', setCurrent: 'Aktuelle TP setzen' }
        },
        playerDamage: {
            title: 'SC-Aktion erfassen', target: 'Ziel', chooseTarget: 'Ziel auswählen',
            amount: 'Vom Spieler gemeldeter Schaden', confirm: 'Aktion bestätigen'
        },
        conditions: {
            title: 'Zustände', select: 'Zustand', none: 'Kein Zustand', names: { shaken: 'Erschüttert', sickened: 'Kränkelnd' },
            manualHelp: 'Für einen Zustand ohne Schaden bleibt das Schadensfeld leer. Der GM verwaltet Dauer und weitere Wirkungen.',
            remove: (condition, number, name) => `${condition} bei #${number} ${name} entfernen`,
            applied: (condition) => `${condition} hinzugefügt`, removed: (condition) => `${condition} entfernt`
        },
        npcAttack: {
            title: 'NSC-Angriff', sequence: 'Angriffssequenz', chooseSequence: 'Angriffssequenz auswählen',
            roll: 'Angriff würfeln', close: 'Angriff abbrechen', result: 'Angriffsergebnisse',
            finalDamage: 'Endgültiger TP-Schaden', review: 'TP-Änderung prüfen', confirm: 'Angriff bestätigen',
            adjustStep: 'Würfe und Bonus korrigieren', attackDie: 'Angriffs-W20', confirmationDie: 'Bestätigungs-W20', attackBonus: 'Gesamt-Angriffsbonus',
            adjustHelp: 'Leere Felder verwenden den ursprünglichen Wert.',
            recalculate: 'Angriff neu berechnen', recalculateHelp: 'Die Neuberechnung übernimmt auch den Gesamtschaden aus den Würfen.',
            invalidAdjustments: 'Gib ganze W20-Werte von 1 bis 20 und einen ganzzahligen Angriffsbonus im zulässigen Bereich ein.',
            armorClass: 'RK', touchArmorClass: 'Berührungs-RK', confirmation: 'Kritbestätigung',
            attackRoll: (die, bonus, total) => `W20 ${die} ${bonus < 0 ? '−' : '+'} ${Math.abs(bonus)} = ${total}`,
            outcome: { miss: 'Verfehlt', hit: 'Treffer', critical: 'Kritischer Treffer' },
            damageTotal: (value) => `${value} Schaden`, nonlethalMinimum: '1 Punkt nichttödlicher Schaden (Minimum)',
            conditionAttackPenalty: (value) => `Zustandsmalus auf Angriffswürfe ${value}`,
            manualWeaponDamagePenalty: (value) => `Berücksichtige den Malus von ${value} auf Waffenschaden durch Kränkelnd bei Bedarf manuell.`
        },
        back: 'Zur Encounter-Vorbereitung',
        finish: 'Kampf abschließen',
        abort: 'Kampf abbrechen',
        confirmFinish: 'Diesen Kampf abschließen? Er bleibt in der Kampfhistorie.',
        confirmAbort: 'Diesen Kampf abbrechen? Er bleibt in der Kampfhistorie.',
        loading: 'Kampf wird geladen…',
        missing: 'Dieser Kampf ist nicht verfügbar.',
        loadFailed: 'Der Kampf konnte nicht geladen werden. Versuche es erneut.',
        saveFailed: 'Der Kampf konnte nicht aktualisiert werden.',
        saveUnconfirmed: 'Der Server hat die Änderung nicht bestätigt. Versuche es erneut oder lade den aktuellen Kampfstand.',
        initiativeSaveFailed: 'Die Initiative konnte nicht gespeichert werden. Prüfe die Ergebnisse und versuche es erneut.',
        turnSaveFailed: 'Der Zugwechsel konnte nicht gespeichert werden. Versuche es erneut.',
        attackPreviewFailed: 'Die Angriffsvorschau konnte nicht berechnet werden. Versuche es erneut.',
        attackReviewFailed: 'Die TP-Änderung konnte nicht berechnet werden. Prüfe den Schaden oder würfle den Angriff erneut.',
        undoFailed: 'Die Aktion konnte nicht rückgängig gemacht werden. Versuche es erneut.',
        openCombats: 'Offene Kämpfe',
        pause: 'Kampf pausieren',
        resume: 'Kampf fortsetzen',
        loadCurrent: 'Aktuellen Kampfstand laden',
        log: {
            title: 'Kampfprotokoll', loading: 'Kampfprotokoll wird geladen…', failed: 'Das Kampfprotokoll konnte nicht geladen werden.',
            older: 'Ältere Einträge laden', confirmed: 'Initiative bestätigt',
            undo: 'Letzte Aktion rückgängig machen', confirmUndo: 'Den Stand vor dieser Aktion wiederherstellen?',
            undoneSequence: (sequence) => `Stand vor Aktion #${sequence} wiederhergestellt.`,
            actions: {
                hitPoints: 'TP geändert', playerDamage: 'SC-Angriff', playerAction: 'SC-Aktion', npcAttack: 'NSC-Angriff bestätigt', undo: 'Aktion rückgängig gemacht',
                removeCondition: 'Zustand entfernt',
                pause: 'Kampf pausiert', resume: 'Kampf fortgesetzt',
                next: 'Nächster Zug', previous: 'Vorheriger Zug', jump: 'Figur angesprungen', reorder: 'Zugfolge geändert',
                delay: 'Abgewartet', ready: 'Aktion bereitgehalten', resumeDelay: 'Abwarten beendet', triggerReady: 'Bereitgehaltene Aktion ausgelöst'
            }
        },
        waiting: {
            delay: 'Abwarten', ready: 'Aktion bereithalten', delayed: 'Wartet ab', readied: 'Hält Aktion bereit',
            action: 'Bereitgehaltene Aktion', trigger: 'Auslöser',
            resume: 'Nach diesem Zug handeln', activate: 'Vor diesem Zug ausführen',
            currentInitiative: (value) => `Aktuelle Initiative ${value}`
        },
        turn: {
            round: (value) => `Runde ${value}`,
            surprise: 'Überraschungsrunde',
            surpriseHelp: 'Wähle die Figuren, die vor Runde 1 handeln dürfen. Sind alle oder keine gewählt, beginnt Runde 1.',
            surprised: 'Überrascht',
            active: 'Am Zug',
            lastActive: 'Zuletzt am Zug',
            jump: 'Anspringen',
            jumpTo: (name, number) => `Zu ${name} #${number} springen`,
            edit: 'Zugfolge ändern',
            save: 'Zugfolge speichern',
            manual: 'Manuelle Zugfolge',
            order: 'Zugfolge',
            up: 'Nach oben',
            down: 'Nach unten',
            moveUp: (name, number) => `${name} #${number} nach oben verschieben`,
            moveDown: (name, number) => `${name} #${number} nach unten verschieben`
        },
        initiative: {
            order: 'Initiativreihenfolge',
            playerHelp: 'Trage für jeden SC das Gesamtergebnis ein, das der Spieler nennt.',
            legacyHelp: 'Für diesen Kampf wird die NSC-Initiative beim Bestätigen gewürfelt.',
            confirm: 'Initiative bestätigen',
            result: (value) => `Initiative ${value}`,
            input: 'Initiative gesamt',
            inputName: (name, number) => `Initiative gesamt für ${name} #${number}`,
            invalid: 'Gib eine ganze Zahl ein.',
            modifier: (value) => `Modifikator ${value >= 0 ? '+' : ''}${value}`,
            die: (value) => `W20 ${value}`,
            decidingRolls: (values) => `Entscheidungswürfe ${values}`
        },
        stale: 'Der Kampf wurde geändert. Aktualisiere die Ansicht.'
    }
};
