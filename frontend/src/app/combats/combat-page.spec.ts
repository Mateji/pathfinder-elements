import { HttpHeaders, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { I18nService } from '../i18n/i18n.service';
import type { CombatantSnapshot, CombatDetail } from './combat-api';
import { CombatPage } from './combat-page';

describe('CombatPage roster', () => {
    afterEach(() => {
        localStorage.removeItem('pathfinder-elements.language');
    });

    it('keeps duplicate names identifiable and retains open details across languages', async () => {
        TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
        const fixture = TestBed.createComponent(CombatPage);
        const http = TestBed.inject(HttpTestingController);
        const i18n = TestBed.inject(I18nService);
        i18n.setLanguage('en');
        const first: CombatantSnapshot = {
            id: 'goblin-one', sourceParticipantId: 'original-one', sourceTemplateId: 'goblin',
            kind: 'monsters', number: 1, color: '#FFFFFF', name: 'Goblin',
            statistics: {
                maxHitPoints: 12, initiativeModifier: 1, armorClass: 14, touchArmorClass: 12, flatFootedArmorClass: 11,
                fortitudeSave: 2, reflexSave: 1, willSave: 0
            },
            currentHitPoints: 12, temporaryHitPoints: 0, attackSequences: []
        };
        const second: CombatantSnapshot = {
            ...first, id: 'goblin-two', sourceParticipantId: 'original-two', number: 2,
            currentHitPoints: 4, temporaryHitPoints: 3
        };
        const combat: CombatDetail = {
            id: 'combat-id', sourceEncounterId: 'encounter-id', name: 'At the gate', status: 'active',
            startedAt: '2026-12-09T10:00:00Z', closedAt: null, participants: [first, second],
            initiative: {
                confirmedAt: '2026-12-09T10:00:10Z', npcRolls: [],
                order: [
                    { combatantId: first.id, result: 13, modifier: 1, dieRoll: 12, decidingRolls: [19] },
                    { combatantId: second.id, result: 13, modifier: 1, dieRoll: 12, decidingRolls: [9] }
                ]
            },
            turn: {
                round: 1, activeCombatantId: first.id, order: [first.id, second.id], eligibleCombatantIds: [first.id, second.id],
                canGoBack: false, changedInitiative: { [second.id]: 8 }
            }
        };
        const opened = fixture.componentInstance.store.open(combat.id);
        http.expectOne('/api/combats/combat-id').flush(combat, { headers: new HttpHeaders().set('ETag', '"combat"') });
        await opened;
        fixture.detectChanges();

        const page: HTMLElement = fixture.nativeElement;
        const [activeRow, otherRow] = page.querySelectorAll('.combat-roster > li');
        expect(activeRow.getAttribute('aria-current')).toBe('true');
        expect(activeRow.querySelector('.participant-marker')?.textContent?.trim()).toBe('#1');
        expect(otherRow.querySelector('.participant-marker')?.textContent?.trim()).toBe('#2');
        expect(activeRow.querySelector('.combatant-summary')?.textContent).toContain('AC 14');
        expect(activeRow.querySelector('.combatant-summary')?.textContent).not.toContain('temporary HP');
        expect(otherRow.querySelector('.combatant-summary')?.textContent).toContain('3 temporary HP');
        expect(otherRow.querySelector('.initiative-total')?.textContent).toContain('Current initiative 8');

        const details = otherRow.querySelector<HTMLDetailsElement>('details.combat-defense');
        if (!details) {
            throw new Error('Expected the second combatant to have a details section');
        }
        expect(details.open).toBe(false);
        expect(details.querySelector('summary')?.getAttribute('aria-label')).toBe('Details for #2 Goblin');
        details.open = true;
        i18n.setLanguage('de');
        fixture.detectChanges();
        expect(otherRow.querySelector<HTMLDetailsElement>('details.combat-defense')).toBe(details);
        expect(details.open).toBe(true);
        expect(details.querySelector('summary')?.getAttribute('aria-label')).toBe('Details für #2 Goblin');
        expect(details.textContent).toContain('Berührungs-RK');
        expect(details.textContent).toContain('Initiative 13');
        expect(details.textContent).toContain('Entscheidungswürfe 9');
        http.verify();
    });
});
