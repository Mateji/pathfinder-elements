import { HttpHeaders, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { CombatDetail } from './combat-api';
import { CombatStore } from './combat-store';

describe('CombatStore', () => {
    it('clears loaded combat data when an older log page rejects the session', async () => {
        TestBed.configureTestingModule({ providers: [CombatStore, provideHttpClient(), provideHttpClientTesting()] });
        const store = TestBed.inject(CombatStore);
        const http = TestBed.inject(HttpTestingController);
        const combat: CombatDetail = {
            id: 'combat-id', sourceEncounterId: 'preparation', name: 'At the gate', status: 'active',
            startedAt: '2026-12-02T10:00:00Z', closedAt: null, participants: [], initiative: null, turn: null
        };
        const opened = store.open(combat.id);
        http.expectOne('/api/combats/combat-id').flush(combat, { headers: new HttpHeaders().set('ETag', '"first"') });
        await opened;

        const log = store.loadLog(combat.id, '31');
        http.expectOne('/api/combats/combat-id/log?before=31').flush(null, { status: 401, statusText: 'Unauthorized' });

        await expect(log).rejects.toMatchObject({ status: 401 });
        expect(store.status()).toBe('sessionExpired');
        expect(store.combat()).toBeNull();
        await store.checkSession();
        http.verify();
    });

    it('saves pause and resume before initiative and blocks gameplay while paused', async () => {
        TestBed.configureTestingModule({ providers: [CombatStore, provideHttpClient(), provideHttpClientTesting()] });
        const store = TestBed.inject(CombatStore);
        const http = TestBed.inject(HttpTestingController);
        const combat: CombatDetail = {
            id: 'combat-id', sourceEncounterId: 'preparation', name: 'At the gate', status: 'active',
            startedAt: '2026-12-02T10:00:00Z', closedAt: null, participants: [], initiative: null, turn: null
        };
        const opened = store.open(combat.id);
        http.expectOne('/api/combats/combat-id').flush(combat, { headers: new HttpHeaders().set('ETag', '"first"') });
        await opened;

        const pausing = store.changeTurn({ action: 'pause' });
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const pause = http.expectOne({ method: 'POST', url: '/api/combats/combat-id/turn-commands' });
        expect(pause.request.headers.get('If-Match')).toBe('"first"');
        expect(pause.request.body).toEqual({ requestId: expect.any(String), action: 'pause' });
        expect(store.combat()?.status).toBe('active');
        pause.flush({ ...combat, status: 'paused' }, { headers: new HttpHeaders().set('ETag', '"paused"') });
        expect(await pausing).toBe(true);
        expect(store.combat()?.status).toBe('paused');
        expect(await store.changeTurn({ action: 'next' })).toBe(false);
        expect(await store.confirmInitiative({ requestId: 'initiative', characters: [] })).toBe(false);

        const resuming = store.changeTurn({ action: 'resume' });
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const resume = http.expectOne({ method: 'POST', url: '/api/combats/combat-id/turn-commands' });
        expect(resume.request.headers.get('If-Match')).toBe('"paused"');
        expect(resume.request.body).toEqual({ requestId: expect.any(String), action: 'resume' });
        resume.flush(combat, { headers: new HttpHeaders().set('ETag', '"resumed"') });
        expect(await resuming).toBe(true);
        expect(store.combat()).toEqual(combat);
        http.verify();
    });

    it('sends an initiative command with the current version and keeps the loaded rolls on conflict', async () => {
        TestBed.configureTestingModule({ providers: [CombatStore, provideHttpClient(), provideHttpClientTesting()] });
        const store = TestBed.inject(CombatStore);
        const http = TestBed.inject(HttpTestingController);
        const npcRolls = [{ combatantId: 'goblin', result: 8, modifier: -1, dieRoll: 9, decidingRolls: [] }];
        const combat: CombatDetail = {
            id: 'combat-id', sourceEncounterId: 'preparation', name: 'At the gate', status: 'active',
            startedAt: '2026-12-02T10:00:00Z', closedAt: null, participants: [],
            turn: null,
            initiative: {
                npcRolls,
                order: null, confirmedAt: null
            }
        };
        const opened = store.open(combat.id);
        http.expectOne({ method: 'GET', url: '/api/combats/combat-id' })
            .flush(combat, { headers: new HttpHeaders().set('ETag', '"draft-version"') });
        await opened;

        const command = { requestId: 'request-id', characters: [{ combatantId: 'scout', result: -3 }] };
        const rejected = store.confirmInitiative(command);
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const request = http.expectOne({ method: 'PUT', url: '/api/combats/combat-id/initiative' });
        expect(request.request.headers.get('If-Match')).toBe('"draft-version"');
        expect(request.request.headers.get('X-CSRF-TOKEN')).toBe('csrf-token');
        expect(request.request.body).toEqual(command);
        request.flush(null, { status: 412, statusText: 'Precondition Failed' });
        expect(await rejected).toBe(false);
        expect(store.feedback()).toBe('stale');
        expect(store.combat()?.initiative).toEqual(combat.initiative);

        const confirmedAt = '2026-12-02T10:02:00Z';
        const order = [
            ...npcRolls,
            { combatantId: 'scout', result: -3, modifier: 2, dieRoll: null, decidingRolls: [] }
        ];
        const confirmed = store.confirmInitiative(command);
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const savedRequest = http.expectOne({ method: 'PUT', url: '/api/combats/combat-id/initiative' });
        savedRequest.flush({ ...combat, initiative: { ...combat.initiative, confirmedAt, order } },
            { headers: new HttpHeaders().set('ETag', '"confirmed-version"') });
        expect(await confirmed).toBe(true);
        expect(store.combat()?.initiative?.order).toEqual(order);
        expect(await store.confirmInitiative(command)).toBe(false);
        http.verify();
    });

    it('reuses the command ID when a turn retry still uses the same combat version', async () => {
        TestBed.configureTestingModule({ providers: [CombatStore, provideHttpClient(), provideHttpClientTesting()] });
        const store = TestBed.inject(CombatStore);
        const http = TestBed.inject(HttpTestingController);
        const combat: CombatDetail = {
            id: 'combat-id', sourceEncounterId: 'preparation', name: 'At the gate', status: 'active',
            startedAt: '2026-12-02T10:00:00Z', closedAt: null, participants: [], initiative: null,
            turn: { round: 1, activeCombatantId: 'first', order: ['first', 'second'], eligibleCombatantIds: ['first', 'second'], canGoBack: false }
        };
        const opened = store.open(combat.id);
        http.expectOne('/api/combats/combat-id').flush(combat, { headers: new HttpHeaders().set('ETag', '"first"') });
        await opened;

        const first = store.changeTurn({ action: 'next' });
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const command = http.expectOne({ method: 'POST', url: '/api/combats/combat-id/turn-commands' });
        expect(command.request.headers.get('If-Match')).toBe('"first"');
        expect(command.request.headers.get('X-CSRF-TOKEN')).toBe('csrf-token');
        expect(command.request.body).toEqual({ requestId: expect.any(String), action: 'next' });
        command.flush(null, { status: 503, statusText: 'Service Unavailable' });
        expect(await first).toBe(false);
        expect(store.feedback()).toBe('saveUnconfirmed');
        expect(store.combat()?.turn?.activeCombatantId).toBe('first');

        const retried = store.changeTurn({ action: 'next' });
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const replay = http.expectOne({ method: 'POST', url: '/api/combats/combat-id/turn-commands' });
        expect(replay.request.body).toEqual(command.request.body);
        const updated = {
            ...combat,
            turn: { round: 1, activeCombatantId: 'second', order: ['first', 'second'], eligibleCombatantIds: ['first', 'second'], canGoBack: true }
        };
        replay.flush(updated, { headers: new HttpHeaders().set('ETag', '"second"') });
        expect(await retried).toBe(true);
        expect(store.combat()?.turn).toEqual(updated.turn);
        http.verify();
    });
});
